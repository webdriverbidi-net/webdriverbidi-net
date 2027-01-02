// <copyright file="Transport.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Protocol;

using System.Buffers;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading.Channels;
using WebDriverBiDi.Internal;
using WebDriverBiDi.JsonConverters;

/// <summary>
/// The transport object used for serializing and deserializing JSON data used in the WebDriver BiDi protocol.
/// It uses a <see cref="Connection"/> object to communicate with the remote end, and does no further processing
/// of the objects serialized or deserialized. Consumers of this class are expected to handle things like awaiting
/// the response of a WebDriver BiDi command message.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Message Queue Architecture:</strong>
/// This transport uses an unbounded <see cref="System.Threading.Channels.Channel{T}"/> for message processing.
/// Messages received from the connection are queued and processed sequentially by a dedicated reader task.
/// </para>
/// <para>
/// <strong>Memory Considerations:</strong>
/// The unbounded queue means there is no limit on the number of messages that can be buffered if they
/// arrive faster than they can be processed. In typical usage, message processing is fast enough that
/// queue depth remains minimal. However, in high-throughput scenarios (e.g., thousands of rapid events
/// or very slow event handlers), memory consumption could grow significantly.
/// </para>
/// <para>
/// <strong>Performance Characteristics:</strong>
/// A single-writer queue, dequeued in order by one processing loop, provides optimal throughput for the typical case where
/// messages arrive sequentially and are processed quickly. Event handlers that perform slow operations
/// (I/O, CPU-intensive work) should use <see cref="ObservableEventHandlerOptions.RunHandlerAsynchronously"/>
/// to avoid blocking the message processing thread.
/// </para>
/// <para>
/// <strong>Monitoring Queue Behavior:</strong>
/// Use <see cref="IncomingQueueDepth"/> to monitor the number of messages buffered in the queue.
/// A persistently growing value indicates that event handlers are not keeping up with the incoming
/// message rate. If you suspect message backlog issues, consider:
/// <list type="bullet">
/// <item><description>Using <see cref="ObservableEventHandlerOptions.RunHandlerAsynchronously"/> for all event handlers that perform I/O or take more than a few milliseconds</description></item>
/// <item><description>Reducing the frequency of subscribed events if not all are needed</description></item>
/// <item><description>Implementing throttling or filtering logic in your event handlers</description></item>
/// </list>
/// </para>
/// <para>
/// <strong>Thread Safety:</strong>
/// This class is thread-safe: every member can be called from any thread at any time, including from an observer.
/// A transport serves one session, which has one ending, whatever caused it. Every <see cref="DisconnectAsync"/> and
/// <see cref="DisposeAsync"/> called while the session is ending joins that ending. Commands are refused as soon as it
/// has begun.
/// </para>
/// </remarks>
public class Transport : IAsyncDisposable, ITransportConfiguration, ITransportDiagnostics
{
    /// <summary>
    /// Gets the component name for this class to use in log messages.
    /// </summary>
    public const string LoggerComponentName = "Transport";

    /// <summary>
    /// The maximum depth of JSON nesting that command parameters, command responses, and events may have.
    /// </summary>
    /// <remarks>
    /// The protocol nests values within values to any depth (a <c>script.RemoteValue</c> uses three levels of
    /// JSON for each level of a nested object, map, or DOM tree, and two for each level of a nested array), and
    /// reading or writing such a value recurses once per level. This limit keeps that recursion within a 1 MB
    /// thread stack, the default on Windows and smaller than the default elsewhere, with ample margin: on such
    /// a stack, reading nested arrays, the most stack-intensive shape, exhausts the stack only beyond 900 levels
    /// of JSON, and writing any shape only beyond 2,000. Should a thread's stack prove smaller still, reading a
    /// value fails cleanly rather than overflowing the stack; see
    /// <see cref="JsonConverterUtilities.ReadNestedValue"/>.
    /// </remarks>
    internal const int MaxJsonDepth = 512;

    private const string EventReceivedEventName = "transport.eventReceived";
    private const string UnexpectedErrorReceivedEventName = "transport.unexpectedErrorReceived";
    private const string UnknownMessageReceivedEventName = "transport.unknownMessageReceived";
    private const string EventHandlerErrorOccurredEventName = "transport.eventHandlerErrorOccurred";
    private const string LogMessageEventName = "transport.logMessage";
    private const string DisconnectedEventName = "transport.disconnected";
    private const string ConnectionLostEventName = "transport.connectionLost";

    private const string NormalShutdownReason = "Normal shutdown";

    private readonly ObservableEventSource<EventReceivedEventArgs> eventReceivedEventSource;
    private readonly ObservableEventSource<ErrorReceivedEventArgs> unexpectedErrorReceivedEventSource;
    private readonly ObservableEventSource<UnknownMessageReceivedEventArgs> unknownMessageReceivedEventSource;
    private readonly ObservableEventSource<EventHandlerErrorOccurredEventArgs> eventHandlerErrorOccurredEventSource;
    private readonly ObservableEventSource<LogMessageEventArgs> logMessageEventSource;
    private readonly ObservableEventSource<TransportDisconnectedEventArgs> disconnectedEventSource;
    private readonly ObservableEventSource<ConnectionLostEventArgs> connectionLostEventSource;

    private readonly ConcurrentDictionary<string, EventMessageRegistration> eventMessageTypes = [];
    private readonly EventNamePrefixMap<EventMessageRegistration> eventMessagePrefixTypes = new();
    private readonly ConcurrentDictionary<Type, JsonTypeInfo> responseTypeInfoCache = [];

    // The registered resolvers, in order. Added to only before a session, under the state lock, and read only by a
    // connect attempt that has published Connecting, so the two never overlap.
    private readonly List<IJsonTypeInfoResolver> typeInfoResolvers = [];

    // Guards each change of phase, the decision it depends on, and the fields that say so below. Nothing is awaited, and no
    // user code is called, while it is held.
    private readonly object stateLock = new();

    // The disconnects and disposals waiting for the session to end, in order. Guarded by stateLock.
    private readonly List<EndRequest> endRequests = [];

    // Completes when the transport is Ended.
    private readonly TaskCompletionSource<int> overSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // Completes when the log has been delivered after that, or the time limit for it has passed.
    private readonly TaskCompletionSource<int> endedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly EventObserver<ConnectionDataReceivedEventArgs> connectionDataReceivedObserver;
    private readonly EventObserver<ConnectionErrorEventArgs> connectionErrorObserver;
    private readonly EventObserver<ConnectionDisconnectedEventArgs> connectionRemoteDisconnectObserver;
    private readonly EventObserver<ConnectionDisconnectedEventArgs> connectionStoppingObserver;

    // These are re-derived by ApplyRegisteredTypeInfoResolvers when the transport connects after a type info
    // resolver was registered, so they are not readonly.
    private int appliedTypeInfoResolverCount = 0;
    private JsonTypeInfo<Command> commandJsonTypeInfo;
    private JsonTypeInfo<ErrorResponseMessage> errorResponseJsonTypeInfo;
    private JsonSerializerOptions options = new()
    {
        TypeInfoResolver = AddContractModifiers(CreateTypeInfoResolver()),

        // Only for a rule that applies to every value of a type the library does not own; otherwise use a JsonConverter attribute.
        Converters = { new SurrogatePreservingStringJsonConverter() },
        Encoder = new SurrogatePreservingJavaScriptEncoder(),
        RespectNullableAnnotations = true,
        MaxDepth = MaxJsonDepth,
    };

    // Replaced by each connect attempt, until one of them opens the connection.
    private TransportSession session;

    // The latest attempt to connect. Guarded by stateLock.
    private ConnectAttempt connectAttempt = new();

    // Whether any disconnect or disposal began or joined the ending, including one that was canceled. Guarded by stateLock.
    private bool isEndRequested = false;

    // Whether the errors of the session have been thrown, logged or held, so that one that arises later is only logged.
    // Guarded by stateLock.
    private bool areErrorsReported = false;

    private long nextCommandId = 0;
    private string terminationReason = NormalShutdownReason;

    // Note: Interlocked operations provide necessary memory barriers; volatile keyword not required.
    // Holds a TransportPhase value. Changed only under stateLock, and read without it.
    private int phaseValue = (int)TransportPhase.New;
    private int isDisposedFlag = 0;

    private TimeSpan shutdownTimeout = TimeSpan.FromSeconds(10);
    private uint maxTrackedCanceledCommands = PendingCommandCollection.DefaultMaxTrackedCanceledCommands;

    /// <summary>
    /// Initializes a new instance of the <see cref="Transport"/> class.
    /// </summary>
    public Transport()
        : this(new WebSocketConnection())
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Transport"/> class with a given connection.
    /// </summary>
    /// <param name="connection">The <see cref="Connection"/> used to communicate with the protocol remote end.</param>
    /// <exception cref="ArgumentNullException">Thrown when a null is passed for the connection.</exception>
    /// <exception cref="ArgumentException">Thrown when the provided <see cref="Connection"/> already has an observer for its OnDataReceived event.</exception>
    public Transport(Connection connection)
    {
        if (connection is null)
        {
            throw new ArgumentNullException(nameof(connection), "Connection must not be null");
        }

        if (connection.OnDataReceived.CurrentObserverCount > 0)
        {
            throw new ArgumentException("The provided connection already has a listener for its OnDataReceived event.", nameof(connection));
        }

        this.Connection = connection;
        this.session = new TransportSession(this.maxTrackedCanceledCommands);

        // Cache the JsonTypeInfo for JSON serialized or deserialized classes for perf reasons.
        this.commandJsonTypeInfo = (JsonTypeInfo<Command>)this.options.GetTypeInfo(typeof(Command));
        this.errorResponseJsonTypeInfo = (JsonTypeInfo<ErrorResponseMessage>)this.options.GetTypeInfo(typeof(ErrorResponseMessage));

        this.eventReceivedEventSource = this.CreateEventSource<EventReceivedEventArgs>(EventReceivedEventName);
        this.eventReceivedEventSource.SetLifetime(this.MessageEventsLifetime);
        this.unexpectedErrorReceivedEventSource = this.CreateEventSource<ErrorReceivedEventArgs>(UnexpectedErrorReceivedEventName);
        this.unexpectedErrorReceivedEventSource.SetLifetime(this.MessageEventsLifetime);
        this.unknownMessageReceivedEventSource = this.CreateEventSource<UnknownMessageReceivedEventArgs>(UnknownMessageReceivedEventName);
        this.unknownMessageReceivedEventSource.SetLifetime(this.MessageEventsLifetime);
        this.eventHandlerErrorOccurredEventSource = new ObservableEventSource<EventHandlerErrorOccurredEventArgs>(EventHandlerErrorOccurredEventName);
        this.eventHandlerErrorOccurredEventSource.SetObserverErrorReporter(this.ReportDiagnosticEventObserverErrorAsync);
        this.logMessageEventSource = new ObservableEventSource<LogMessageEventArgs>(LogMessageEventName);
        this.logMessageEventSource.SetObserverErrorReporter(this.ReportDiagnosticEventObserverErrorAsync);
        this.disconnectedEventSource = this.CreateEventSource<TransportDisconnectedEventArgs>(DisconnectedEventName);
        this.disconnectedEventSource.SetLifetime(this.EndEventsLifetime);
        this.connectionLostEventSource = this.CreateEventSource<ConnectionLostEventArgs>(ConnectionLostEventName);
        this.connectionLostEventSource.SetLifetime(this.EndEventsLifetime);

        // Route failures of observers of the connection's own events through this transport's
        // unhandled-error pipeline, so that a fault in a user's asynchronously-run observer of
        // (for example) Connection.OnLogMessage is governed by EventHandlerExceptionBehavior
        // exactly like a fault in an observer of a transport or module event, rather than being
        // observed and then discarded. This applies to observers the connection already carries,
        // because the reporter is read when a fault is reported, not when an observer is added.
        connection.SetObserverErrorReporter(this.ReportEventObserverErrorAsync, this.ReportDiagnosticEventObserverErrorAsync);

        this.connectionDataReceivedObserver = connection.OnDataReceived.AddObserver(this.OnConnectionDataReceivedAsync);
        this.connectionErrorObserver = connection.OnConnectionError.AddObserver(this.OnConnectionErrorAsync);
        this.connectionRemoteDisconnectObserver = connection.OnRemoteDisconnected.AddObserver(this.OnConnectionRemotelyDisconnectedAsync);
        this.connectionStoppingObserver = connection.OnStopping.AddObserver(this.OnConnectionStoppingAsync);
        connection.ForwardLogMessagesTo(this.logMessageEventSource);
    }

    private enum TransportPhase
    {
        New,
        Starting,
        Started,
        Ending,
        Ended,
    }

    /// <summary>
    /// Gets an observable event that notifies when an event is received from the protocol.
    /// </summary>
    public ObservableEvent<EventReceivedEventArgs> OnEventReceived => this.eventReceivedEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies when an error is received from the protocol
    /// that is not the result of a command execution.
    /// </summary>
    public ObservableEvent<ErrorReceivedEventArgs> OnUnexpectedErrorReceived => this.unexpectedErrorReceivedEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies when an unknown message is received from the protocol.
    /// </summary>
    public ObservableEvent<UnknownMessageReceivedEventArgs> OnUnknownMessageReceived => this.unknownMessageReceivedEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies when an error occurs in an observer of an observable event.
    /// </summary>
    public ObservableEvent<EventHandlerErrorOccurredEventArgs> OnEventHandlerErrorOccurred => this.eventHandlerErrorOccurredEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies when a log message is written.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The occurrences of this event and of <see cref="OnEventHandlerErrorOccurred"/> are delivered one at a time and in
    /// order, in the background, so nothing that logs a message waits for an observer. An observer can send
    /// commands and wait for their results.
    /// </para>
    /// <para>
    /// An observer that runs synchronously holds up the delivery of later occurrences, which wait in memory without a
    /// limit on their number. Disconnecting or disposing the transport waits for them for at most
    /// <see cref="ShutdownTimeout"/>.
    /// </para>
    /// </remarks>
    public ObservableEvent<LogMessageEventArgs> OnLogMessage => this.logMessageEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies once when the session is over, however it ended, with the reason.
    /// </summary>
    /// <remarks>
    /// It is raised after the messages already received have been processed, or given up after <see cref="ShutdownTimeout"/>,
    /// once <see cref="State"/> is <see cref="TransportState.Disconnected"/>. Nothing waits for its observers, so one can
    /// disconnect or dispose this transport, or create and start another <see cref="BiDiDriver"/>, and may still be running when
    /// <see cref="DisconnectAsync"/> returns. The failure of one is logged, whatever <see cref="EventHandlerExceptionBehavior"/>
    /// says. The event is not raised for an attempt to connect that did not succeed.
    /// </remarks>
    public ObservableEvent<TransportDisconnectedEventArgs> OnDisconnected => this.disconnectedEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies when an established connection ends without the client stopping
    /// it: the remote end closed it, as when the browser exits, or it failed.
    /// </summary>
    /// <remarks>
    /// It is raised after <see cref="OnDisconnected"/>, and what is said there of its observers is true of these. The event is
    /// not raised when the client stops the transport, nor for a connection lost while it is being established, which fails
    /// the start instead.
    /// </remarks>
    public ObservableEvent<ConnectionLostEventArgs> OnConnectionLost => this.connectionLostEventSource.Event;

    /// <summary>
    /// Gets or sets a value indicating how this <see cref="Transport"/> should behave when an
    /// observer of an observable event throws, or the task it returns faults.
    /// Defaults to <see cref="TransportErrorBehavior.Ignore"/>, in which case the error is neither
    /// collected nor thrown from a later call; it is logged on <see cref="OnLogMessage"/> at
    /// <see cref="WebDriverBiDiLogLevel.Warn"/>. Whatever the behavior, it is raised on <see cref="OnEventHandlerErrorOccurred"/>
    /// and as the <c>EventHandlerError</c> event of <see cref="WebDriverBiDiEventSource"/>.
    /// </summary>
    public TransportErrorBehavior EventHandlerExceptionBehavior { get => this.UnhandledErrors.EventHandlerExceptionBehavior; set => this.UnhandledErrors.EventHandlerExceptionBehavior = value; }

    /// <summary>
    /// Gets or sets a value indicating how this <see cref="Transport"/> should behave when a
    /// protocol error is encountered: a message recognized as an error response or as a registered event
    /// whose payload cannot be deserialized, or an unexpected failure while processing an incoming message.
    /// An error response whose ID matches a pending command is not a protocol error; it fails that command.
    /// A message that cannot be parsed as JSON at all is an unknown message (see <see cref="UnknownMessageBehavior"/>).
    /// Defaults to <see cref="TransportErrorBehavior.Ignore"/>, in which case the error is neither
    /// collected nor thrown from a later call; that it was ignored is logged on <see cref="OnLogMessage"/> at
    /// <see cref="WebDriverBiDiLogLevel.Warn"/>. Whatever the behavior, the error itself is logged at
    /// <see cref="WebDriverBiDiLogLevel.Error"/> and raised as the <c>ProtocolError</c> event of
    /// <see cref="WebDriverBiDiEventSource"/>. No observable event is raised for it.
    /// </summary>
    public TransportErrorBehavior ProtocolErrorBehavior { get => this.UnhandledErrors.ProtocolErrorBehavior; set => this.UnhandledErrors.ProtocolErrorBehavior = value; }

    /// <summary>
    /// Gets or sets a value indicating how this <see cref="Transport"/> should behave when an
    /// unknown message is encountered: a message that cannot be parsed as JSON, or one that is not a
    /// command response, an error response, or an event registered with this transport, such as a
    /// response for a command ID that was never issued or an event whose name is not registered.
    /// Defaults to <see cref="TransportErrorBehavior.Ignore"/>, in which case the error is neither
    /// collected nor thrown from a later call; it is logged on <see cref="OnLogMessage"/> at
    /// <see cref="WebDriverBiDiLogLevel.Warn"/>. Whatever the behavior, it is raised on <see cref="OnUnknownMessageReceived"/>
    /// and as the <c>UnknownMessageReceived</c> event of <see cref="WebDriverBiDiEventSource"/>, and a message
    /// that cannot be parsed is also written to <see cref="OnLogMessage"/> at <see cref="WebDriverBiDiLogLevel.Error"/>.
    /// A response for a command that has timed out or been canceled is
    /// not an unknown message; it is recognized, logged, and discarded (see
    /// <see cref="CancelCommand(Command, CommandCancellationReason)"/>).
    /// </summary>
    public TransportErrorBehavior UnknownMessageBehavior { get => this.UnhandledErrors.UnknownMessageBehavior; set => this.UnhandledErrors.UnknownMessageBehavior = value; }

    /// <summary>
    /// Gets or sets a value indicating how this <see cref="Transport"/> should behave when an
    /// unexpected error is encountered, meaning an error response received with no corresponding
    /// command.
    /// Defaults to <see cref="TransportErrorBehavior.Ignore"/>, in which case the error is neither
    /// collected nor thrown from a later call; it is logged on <see cref="OnLogMessage"/> at
    /// <see cref="WebDriverBiDiLogLevel.Warn"/>. Whatever the behavior, it is raised on <see cref="OnUnexpectedErrorReceived"/>.
    /// An error response for a command that has timed out or been canceled is
    /// not an unexpected error; it is recognized, logged, and discarded (see
    /// <see cref="CancelCommand(Command, CommandCancellationReason)"/>).
    /// </summary>
    public TransportErrorBehavior UnexpectedErrorBehavior { get => this.UnhandledErrors.UnexpectedErrorBehavior; set => this.UnhandledErrors.UnexpectedErrorBehavior = value; }

    /// <summary>
    /// Gets or sets the minimum <see cref="WebDriverBiDiLogLevel"/> at which log messages are raised.
    /// Defaults to <see cref="WebDriverBiDiLogLevel.Info"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is the same setting as <see cref="Protocol.Connection.LogLevel"/> on the connection
    /// this transport wraps, which holds it for the whole pipeline; setting it here sets it for the
    /// connection's messages as well as this transport's own. Raise it to
    /// <see cref="WebDriverBiDiLogLevel.Debug"/> for per-command messages, or to
    /// <see cref="WebDriverBiDiLogLevel.Trace"/> to also see the raw protocol traffic the connection logs.
    /// </para>
    /// </remarks>
    public WebDriverBiDiLogLevel LogLevel { get => this.Connection.LogLevel; set => this.Connection.LogLevel = value; }

    /// <summary>
    /// Gets or sets how long the ending of the session waits for the messages already received to be processed. The default
    /// is 10 seconds.
    /// </summary>
    /// <remarks>
    /// <para>
    /// When this time has passed, the handler that is still running is left to finish, the observers not yet called for its
    /// message are not called, and the messages behind it are discarded. Both are logged at
    /// <see cref="WebDriverBiDiLogLevel.Warn"/>. Nothing is processed once the session is over.
    /// </para>
    /// <para>
    /// Disconnecting and disposal then wait for at most one more such period for the occurrences of
    /// <see cref="OnLogMessage"/> and <see cref="OnEventHandlerErrorOccurred"/> raised so far to be delivered. What is left
    /// then is still delivered in the background.
    /// </para>
    /// <para>
    /// The connection is stopped before these waits, for at most two <see cref="Connection.ShutdownTimeout"/> periods, so the
    /// whole ending takes at most about 40 seconds at the default settings. <see cref="TimeSpan.Zero"/> does not wait, and
    /// <see cref="Timeout.InfiniteTimeSpan"/> waits without a limit.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when the value is negative (other than <see cref="Timeout.InfiniteTimeSpan"/>) or exceeds
    /// the maximum timer duration supported by the runtime.
    /// </exception>
    public TimeSpan ShutdownTimeout
    {
        get
        {
            return this.shutdownTimeout;
        }

        set
        {
            if (!TimeoutUtilities.IsValidTimeout(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value), TimeoutUtilities.GetInvalidTimeoutMessage("Shutdown timeout"));
            }

            this.shutdownTimeout = value;
        }
    }

    /// <summary>
    /// Gets or sets the number of most recent command cancellations within which a canceled command is
    /// remembered, so that a response arriving for it later is recognized and discarded. The default is
    /// <see cref="PendingCommandCollection.DefaultMaxTrackedCanceledCommands"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A command that times out, or is canceled, may still be answered by the remote end. A response for a
    /// command still remembered is discarded quietly; a response for one that has been forgotten, because
    /// this many further commands were canceled after it, is treated as an unknown message or an unexpected
    /// error, as <see cref="UnknownMessageBehavior"/> and <see cref="UnexpectedErrorBehavior"/> direct.
    /// Raise the value if a session cancels many commands whose responses may arrive long afterwards. A value
    /// of zero disables the tracking.
    /// </para>
    /// <para>
    /// The value takes effect when <see cref="ConnectAsync"/> is called, and does not change a session in progress.
    /// </para>
    /// </remarks>
    public uint MaxTrackedCanceledCommands
    {
        get => this.maxTrackedCanceledCommands;
        set => this.maxTrackedCanceledCommands = value;
    }

    /// <summary>
    /// Gets the number of messages currently buffered in the incoming message queue and
    /// waiting to be processed by the reader task.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This property surfaces the depth of the unbounded <see cref="Channel{T}"/>
    /// described in the class-level remarks. It is intended for diagnostics and observability:
    /// a persistently growing value indicates that event handlers are not keeping up with the
    /// incoming message rate, and should prompt investigation of handler duration or the use of
    /// <see cref="ObservableEventHandlerOptions.RunHandlerAsynchronously"/>.
    /// </para>
    /// <para>
    /// Reading this property before
    /// <see cref="ConnectAsync"/> has ever been called, or after
    /// <see cref="DisconnectAsync(CancellationToken)"/>, returns the depth of the remaining
    /// (possibly drained) queue rather than throwing.
    /// </para>
    /// <para>
    /// <strong>Thread Safety:</strong> This property is safe to read concurrently with message
    /// production and consumption. The returned value is a snapshot and may be stale by the time
    /// the caller observes it.
    /// </para>
    /// </remarks>
    public int IncomingQueueDepth => this.session.QueuedMessageCount;

    /// <summary>
    /// Gets the number of commands that have been sent to the remote end and are
    /// awaiting a response.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This property is intended for diagnostics and observability alongside
    /// <see cref="IncomingQueueDepth"/>. A persistently high value suggests that the
    /// remote end is not responding promptly, or that a burst of commands is in flight
    /// without corresponding responses yet.
    /// </para>
    /// <para>
    /// Reading this property before <see cref="ConnectAsync"/> has ever been called, or
    /// after <see cref="DisconnectAsync(CancellationToken)"/>, returns the count of the
    /// pending-command collection in its current state rather than throwing. The
    /// collection is cleared during <see cref="DisconnectAsync(CancellationToken)"/>,
    /// so reads after a disconnect typically return zero.
    /// </para>
    /// <para>
    /// <strong>Thread Safety:</strong> This property is safe to read concurrently with
    /// command send and response processing. The returned value is a snapshot and may
    /// be stale by the time the caller observes it.
    /// </para>
    /// </remarks>
    public int PendingCommandCount => this.PendingCommands.PendingCommandCount;

    /// <summary>
    /// Gets a value indicating the lifecycle state of this transport with respect to its connection
    /// to a remote end. The returned value is a snapshot and may be stale by the time the caller
    /// observes it.
    /// </summary>
    public TransportState State => this.Phase switch
    {
        TransportPhase.Starting => TransportState.Connecting,
        TransportPhase.Started => TransportState.Connected,
        TransportPhase.Ending => TransportState.Disconnecting,
        _ => TransportState.Disconnected,
    };

    /// <summary>
    /// Gets a value indicating whether this transport is disposed.
    /// </summary>
    internal bool IsDisposed => Interlocked.CompareExchange(ref this.isDisposedFlag, 0, 0) == 1;

    /// <summary>
    /// Gets a value indicating whether events and type info resolvers can still be registered: the transport is neither
    /// disposed nor connecting, and has not begun a session. The returned value may be stale by the time the caller observes it.
    /// </summary>
    internal bool CanRegister => !this.IsDisposed && this.Phase == TransportPhase.New;

    /// <summary>
    /// Gets the lifetime of the events that messages raise, which ends once the session is over.
    /// </summary>
    internal EventLifetime MessageEventsLifetime { get; } = new();

    /// <summary>
    /// Gets the lifetime of the events that tell of the end of the session, which ends once they have been raised.
    /// </summary>
    internal EventLifetime EndEventsLifetime { get; } = new();

    /// <summary>
    /// Gets the identifier of the connection, for the diagnostic events raised by this transport.
    /// </summary>
    internal string ConnectionId => this.Connection.Id;

    /// <summary>
    /// Gets the queue that delivers the diagnostic events of this transport, its connection, and its driver.
    /// </summary>
    internal DiagnosticEventQueue DiagnosticEvents => this.Connection.DiagnosticEvents;

    /// <summary>
    /// Gets the identifier of the session, for the diagnostic events raised by this transport. Until the session
    /// begins, it changes with each connect attempt.
    /// </summary>
    internal string CurrentSessionId => this.session.Id;

    /// <summary>
    /// Gets or sets the <see cref="TimeProvider"/> whose clock measures this transport's
    /// timeouts, and the command timeouts of a <see cref="BiDiDriver"/> that uses it. Defaults to
    /// <see cref="TimeProvider.System"/>. A derived type may substitute another, for example to drive the
    /// waits with virtual time in a test. The <see cref="Connection"/> measures its own timeouts with its
    /// own provider.
    /// </summary>
    protected internal TimeProvider TimeProvider { get; set; } = TimeProvider.System;

    /// <summary>
    /// Gets the collection of pending commands of the session: commands that have been sent and
    /// have not yet received a response. This collection is thread-safe.
    /// </summary>
    /// <remarks>
    /// The collection is created by <see cref="ConnectAsync"/> with the capacity set by
    /// <see cref="MaxTrackedCanceledCommands"/>, so the one returned before the transport connects is not the
    /// one the session uses.
    /// </remarks>
    protected PendingCommandCollection PendingCommands => this.session.PendingCommands;

    /// <summary>
    /// Gets the ID of the last command to be added.
    /// </summary>
    /// <remarks>
    /// This method uses <c>Interlocked.Read</c> for downlevel compatibility
    /// with legacy and 32-bit framework implementations.
    /// </remarks>
    protected long LastCommandId => Interlocked.Read(ref this.nextCommandId);

    /// <summary>
    /// Gets the connection used to communicate with the browser.
    /// </summary>
    protected Connection Connection { get; }

    /// <summary>
    /// Gets the collection of unhandled errors captured by this transport. This collection is thread-safe.
    /// Use this collection to inspect unhandled errors that have been captured, and to clear
    /// captured errors if desired.
    /// </summary>
    /// <remarks>
    /// A disconnect removes the collected errors it throws, a disposal removes those it logs, and a connect clears those that
    /// arose before it. An error that arises once the session is over is logged, and not added. To keep a record of every error, override <see cref="CaptureUnhandledError"/>.
    /// </remarks>
    protected UnhandledErrorCollection UnhandledErrors { get; } = new();

    private TransportPhase Phase
    {
        get => (TransportPhase)Interlocked.CompareExchange(ref this.phaseValue, 0, 0);
        set => Interlocked.Exchange(ref this.phaseValue, (int)value);
    }

    private string TerminationReason
    {
        get
        {
            return Interlocked.CompareExchange(ref this.terminationReason, string.Empty, string.Empty);
        }

        set
        {
            Interlocked.Exchange(ref this.terminationReason, value);
        }
    }

    /// <summary>
    /// Asynchronously connects to the remote end web socket.
    /// </summary>
    /// <param name="connectionString">The URI used to connect to the web socket.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled.</param>
    /// <returns>The task object representing the asynchronous operation.</returns>
    /// <exception cref="WebDriverBiDiConnectionException">
    /// Thrown when the transport is already connecting or connected, when its session is ending or has ended, when the
    /// <see cref="Connection"/> refuses to open, or when the connection is lost while the session is being
    /// established. The last case carries the loss the connection reported as its inner exception.
    /// </exception>
    /// <exception cref="WebDriverBiDiTimeoutException">
    /// Propagated from <see cref="Connection.StartAsync"/> when the connection is not established within
    /// its <see cref="Connection.StartupTimeout"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Propagated from <see cref="Connection.StartAsync"/> when <paramref name="connectionString"/> is not
    /// acceptable to the connection, or when the <see cref="WebDriverBiDi.Protocol.Connection"/> is already
    /// connected with a <see cref="Connection.ConnectionString"/> different than <paramref name="connectionString"/>.
    /// <see cref="WebSocketConnection"/> throws this when the value is not a valid absolute URI, or when
    /// its scheme is neither <c>ws</c> nor <c>wss</c>.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// Thrown when <paramref name="cancellationToken"/> is canceled, or when
    /// <see cref="DisconnectAsync(CancellationToken)"/> is called before this attempt completes.
    /// </exception>
    /// <exception cref="ObjectDisposedException">
    /// Thrown when the transport is disposed, including when disposal begins while this attempt is connecting.
    /// </exception>
    /// <remarks>
    /// <para>
    /// A transport serves one session. Once its connection has opened, it cannot be connected again, however the
    /// session ends; create a new <see cref="BiDiDriver"/>, or a new transport and connection, instead. An attempt
    /// that fails or is canceled before the connection opens leaves the transport able to try again.
    /// </para>
    /// <para>
    /// A <see cref="Connection"/> that is already open is adopted rather than opened again, so a caller
    /// who opened the connection themselves before handing it to this transport may start a session over
    /// it. Because nothing is opened in that case, <paramref name="connectionString"/> cannot select a
    /// different remote end, and one that names a different remote end is rejected rather than silently
    /// ignored: pass the value the connection was opened with. The two values are compared exactly, so a
    /// string that names the same remote end in a different form (a different case, or a trailing slash) is
    /// treated as a different one.
    /// </para>
    /// </remarks>
    public virtual async Task ConnectAsync(string connectionString, CancellationToken cancellationToken = default)
    {
        ConnectAttempt attempt = this.BeginConnecting();
        Exception? failure = null;
        using (CancellationTokenSource attemptTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, attempt.EndRequestedTokenSource.Token))
        {
            try
            {
                await this.OpenConnectionAsync(connectionString, attemptTokenSource.Token).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        }

        if (failure is null && this.TryBeginSession(attempt))
        {
            WebDriverBiDiEventSource.RaiseEvent.ConnectionOpened(this.ConnectionId, this.CurrentSessionId, connectionString);
            WebDriverBiDiEventSource.RaiseEvent.TransportStarted(this.ConnectionId, this.CurrentSessionId);
            this.session.SetAnnounced();
            return;
        }

        await this.EndFailedAttemptAsync(attempt, failure, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Asynchronously disconnects from the remote end web socket.
    /// </summary>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled.</param>
    /// <returns>The task object representing the asynchronous operation.</returns>
    /// <remarks>
    /// <para>
    /// The commands that have had no reply end at once. The connection is then stopped, and the messages already received are
    /// processed. If the session is already ending, this method waits for it to end, whatever the cause.
    /// </para>
    /// <para>
    /// A connect attempt still in progress is ended: its <see cref="ConnectAsync"/> fails with an
    /// <see cref="OperationCanceledException"/>, and this method returns once it has. Called before any attempt, this method
    /// closes the connection if it is already open, and the transport can no longer be connected.
    /// </para>
    /// <para>
    /// Called with <paramref name="cancellationToken"/> already canceled, this method changes nothing. Canceling the token
    /// later ends only this caller's wait: the session still ends, within its time limits.
    /// </para>
    /// <para>
    /// An observer that runs synchronously, and waits for this method while it handles one of the messages, waits for itself
    /// until <see cref="ShutdownTimeout"/> has passed. Observers of <see cref="OnDisconnected"/> and
    /// <see cref="OnConnectionLost"/> do not.
    /// </para>
    /// </remarks>
    /// <exception cref="AggregateException">
    /// Thrown when errors whose behavior is <see cref="TransportErrorBehavior.Collect"/> arose during the session. Each one is
    /// thrown once, by the first disconnect that is still waiting when the session is over, or by the first one that follows if
    /// there was no disconnect or disposal until then. Errors that nothing throws are logged at <see cref="WebDriverBiDiLogLevel.Warn"/>.
    /// </exception>
    /// <exception cref="WebDriverBiDiException">Thrown when the only error is one whose behavior is <see cref="TransportErrorBehavior.Terminate"/>, and no command has thrown it.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public virtual async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EndRequest request = new(true);
        this.RequestEnd(TransportDisconnectReason.Stopped, request);
        try
        {
            await TimeoutUtilities.WaitAsync(this.endedSource.Task, this.TimeProvider, Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Errors already given to this request are not given to another, so they are thrown instead.
            if (!this.TryGetErrorOfWithdrawnRequest(request))
            {
                throw;
            }
        }

        if (request.Error is not null)
        {
            throw request.Error;
        }
    }

    /// <summary>
    /// Asynchronously sends a command to the remote end.
    /// </summary>
    /// <param name="commandData">The command settings object containing all data required to execute the command.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled.</param>
    /// <returns>The task object representing the asynchronous operation.</returns>
    /// <exception cref="WebDriverBiDiException">Thrown if the command ID is already in use.</exception>
    /// <exception cref="AggregateException">Thrown when <see cref="WebDriverBiDi.Protocol.TransportErrorBehavior.Terminate"/> is in effect and two or more errors have been recorded during the session; a single recorded error is thrown as a <see cref="WebDriverBiDiException"/> whose <see cref="Exception.InnerException"/> is that error.</exception>
    /// <exception cref="WebDriverBiDiSerializationException">Thrown if the command parameters cannot be serialized to JSON: when an extension-data entry on the command or on any object inside its parameters uses a property name that object already serializes; when an object-typed member holds a value JSON cannot express, such as a non-finite <see langword="double"/>; or when a value's type has no serialization metadata. The failure that caused it is the <see cref="Exception.InnerException"/>.</exception>
    /// <exception cref="WebDriverBiDiConnectionException">Thrown when the transport is not connected to a remote end, or is disconnected before the command is sent.</exception>
    /// <exception cref="WebDriverBiDiTimeoutException">Thrown when another message is still being written after the <see cref="Connection.DataTimeout"/> of the connection.</exception>
    /// <exception cref="ArgumentNullException">Thrown when the command parameters are null.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when the transport is disposed.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled before the command begins to be written to the connection. An error that ends the session is then not lost; a further call throws it.</exception>
    /// <remarks>
    /// The returned task completes once the command has been written to the connection. Writing has no timeout, and
    /// once it has begun only <see cref="DisconnectAsync(CancellationToken)"/> or disposal interrupts it. The
    /// command timeout and cancellation of <see cref="BiDiDriver"/> end the caller's wait without interrupting it.
    /// </remarks>
    public virtual async Task<Command> SendCommandAsync(CommandParameters commandData, CancellationToken cancellationToken = default)
    {
        this.ThrowIfDisposed();
        if (commandData is null)
        {
            throw new ArgumentNullException(nameof(commandData), "Command parameters must not be null");
        }

        // An error that ends the session does so here, and is then thrown by this command and every later one.
        if (this.Phase >= TransportPhase.Started && this.UnhandledErrors.HasUnhandledErrors(TransportErrorBehavior.Terminate))
        {
            this.RequestEnd(TransportDisconnectReason.Terminated);
            await TimeoutUtilities.WaitAsync(this.overSource.Task, this.TimeProvider, Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
        }

        if (this.Phase != TransportPhase.Started)
        {
            throw this.CreateRefusalException();
        }

        // Serialize the command immediately. This happens synchronously, as
        // we are doing it before the first async call in this method. We do
        // this to make the command parameters immutable for this command
        // execution and prevent modification of the parameters while the
        // command is being sent.
        Command command = this.CreateCommand(commandData);
        command.SessionId = this.CurrentSessionId;
        byte[] commandJson;
        try
        {
            commandJson = this.SerializeCommand(command);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or ArgumentException or InvalidOperationException or WebDriverBiDiSerializationException)
        {
            // A JsonException is raised for values JSON cannot represent when the library's own
            // converter writes them (a typed double of NaN, say, through FixedDoubleJsonConverter); an
            // ArgumentException is raised for the same values written through System.Text.Json's own
            // number converter, which is the path a boxed double takes out of an AdditionalData entry,
            // an AdditionalCommandProperties entry, or any other object-typed member; a
            // NotSupportedException is raised when a value's type has no serialization metadata (for
            // example, an unregistered AdditionalData value type under AOT); an InvalidOperationException
            // is raised for a type whose JSON names collide and for an unusable JsonElement, as an
            // ObjectDisposedException when the element's document was disposed; and a
            // WebDriverBiDiSerializationException is raised when an extension-data entry, on the
            // envelope or on any object inside the parameters, would duplicate a property name that
            // object already writes. Surface all of them through the library's own serialization
            // exception type, naming the command, as is done for failures to deserialize a response.
            //
            // ArgumentException covers its derived types, so an ArgumentNullException out of the
            // serializer -- which would mean a library defect rather than bad caller data -- is wrapped
            // as well. The try encloses the single call to SerializeCommand, so nothing else can raise
            // one here, and the wrapper keeps the original as its InnerException.
            throw new WebDriverBiDiSerializationException($"Could not serialize command '{command.CommandName}' (command ID: {command.CommandId}): {ex.Message}", ex);
        }

        // Logged first, so that the log shows a command that is held up by another that is being sent.
        if (this.IsLogLevelEnabled(WebDriverBiDiLogLevel.Debug))
        {
            await this.LogAsync($"Sending command data for command '{command.CommandName}' (command ID: {command.CommandId})", WebDriverBiDiLogLevel.Debug).ConfigureAwait(false);
        }

        // Refused, or known to the ending of the session, in one step.
        PendingCommandCollection pendingCommands = this.PendingCommands;
        bool isRefused;
        lock (this.stateLock)
        {
            isRefused = this.IsDisposed || this.Phase != TransportPhase.Started;
            if (!isRefused)
            {
                pendingCommands.AddPendingCommand(command);
            }
        }

        if (isRefused)
        {
            throw this.CreateRefusalException();
        }

        try
        {
            command.StartTiming();
            WebDriverBiDiEventSource.RaiseEvent.CommandSending(this.ConnectionId, this.CurrentSessionId, command.CommandId, command.CommandName);

            await this.Connection.SendDataAsync(commandJson, cancellationToken).ConfigureAwait(false);

            this.session.IncrementCommandSentCount();
            WebDriverBiDiEventSource.RaiseEvent.PendingCommandCount(this.ConnectionId, this.CurrentSessionId, pendingCommands.PendingCommandCount);
            return command;
        }
        catch (Exception ex)
        {
            // Command failed to send, so roll back adding the command to the pending command
            // collection, and emit the event for the failure.
            if (pendingCommands.RemovePendingCommand(command.CommandId, out _))
            {
                command.StopTiming();
            }

            WebDriverBiDiEventSource.RaiseEvent.CommandSendFailed(this.ConnectionId, this.CurrentSessionId, command.CommandId, command.CommandName, ex.GetType().ToString(), ex.Message, command.ElapsedMilliseconds);
            WebDriverBiDiEventSource.RaiseEvent.PendingCommandCount(this.ConnectionId, this.CurrentSessionId, pendingCommands.PendingCommandCount);
            if (command.SessionEndDescription is string description && ex is not OperationCanceledException)
            {
                throw new WebDriverBiDiConnectionException(description, ex);
            }

            throw;
        }
    }

    /// <summary>
    /// Cancels a pending command and removes it from the pending command collection.
    /// If the command has already completed or been removed, this method is a safe no-op.
    /// </summary>
    /// <param name="command">The command to cancel.</param>
    /// <param name="reason">The reason the command is being canceled.</param>
    /// <returns>
    /// <see langword="true"/> if the cancellation took effect; <see langword="false"/> if the command
    /// had already completed with a result or fault, in which case that outcome stands.
    /// </returns>
    /// <remarks>
    /// The remote end does not know that the local end has stopped waiting, so it may still send a
    /// response for the canceled command. The command is remembered (see
    /// <see cref="PendingCommandCollection.CancelPendingCommand(Command, CommandCancellationReason)"/>)
    /// so that such a response is recognized and discarded rather than being reported as an unknown
    /// message or an unexpected error.
    /// </remarks>
    public virtual bool CancelCommand(Command command, CommandCancellationReason reason = CommandCancellationReason.Canceled)
    {
        return this.PendingCommands.CancelPendingCommand(command, reason);
    }

    /// <summary>
    /// Registers an additional <see cref="IJsonTypeInfoResolver"/> for JSON serialization
    /// and deserialization. This allows custom types, such as those from user-defined modules,
    /// to be serialized in AOT scenarios where reflection-based serialization is unavailable.
    /// This method must be called before the transport connects. Resolvers registered earlier remain in effect.
    /// </summary>
    /// <param name="resolver">The type info resolver to add. Registering the same instance again has no effect.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="resolver"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when the transport has been disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown if the transport is connecting, or its session has begun.
    /// </exception>
    /// <remarks>
    /// The resolver takes effect when the transport connects. The library's own resolver is always consulted
    /// first, so a registered resolver supplies metadata only for types the library does not know.
    /// </remarks>
    public virtual void RegisterTypeInfoResolver(IJsonTypeInfoResolver resolver)
    {
        this.ThrowIfDisposed();
        if (resolver is null)
        {
            throw new ArgumentNullException(nameof(resolver), "The type info resolver must not be null");
        }

        void RegistrationAction()
        {
            // Compared by reference, because an Equals of the caller's must not run under the lock this action holds.
            foreach (IJsonTypeInfoResolver registeredResolver in this.typeInfoResolvers)
            {
                if (ReferenceEquals(registeredResolver, resolver))
                {
                    return;
                }
            }

            this.typeInfoResolvers.Add(resolver);
        }

        if (!this.TryExecuteBeforeSession(RegistrationAction))
        {
            throw new InvalidOperationException("Cannot register a type info resolver after the transport has started connecting");
        }
    }

    /// <summary>
    /// Gets a value indicating whether a message at the given level would be raised on
    /// <see cref="OnLogMessage"/>, so that a caller can avoid building a message that would be discarded.
    /// </summary>
    /// <param name="level">The <see cref="WebDriverBiDiLogLevel"/> of the message the caller would raise.</param>
    /// <returns><see langword="true"/> if such a message would be raised; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// The transport uses this for its per-command <see cref="WebDriverBiDiLogLevel.Debug"/> messages,
    /// each of which composes a string naming the command; a custom transport should use it for the same
    /// purpose.
    /// <see cref="WebDriverBiDiLogLevel.Off"/> is never enabled. It selects "no messages at all" when
    /// assigned to <see cref="LogLevel"/>, and is not a level a message can carry; without the explicit
    /// test it would compare as enabled against every setting, because it is the highest value.
    /// </remarks>
    public bool IsLogLevelEnabled(WebDriverBiDiLogLevel level)
    {
        return level != WebDriverBiDiLogLevel.Off && level >= this.LogLevel && this.logMessageEventSource.HasAnyObservers;
    }

    /// <summary>
    /// Registers an event message to be recognized when received from the connection.
    /// </summary>
    /// <typeparam name="T">The type of data to be returned in the event.</typeparam>
    /// <param name="eventName">The name of the event.</param>
    /// <exception cref="ObjectDisposedException">Thrown when the transport has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown if the transport is connecting, or its session has begun.</exception>
    public virtual void RegisterEventMessage<T>(string eventName)
    {
        EventMessageRegistration registration = CreateEventMessageRegistration<T>();
        this.RegisterEventMessageType(() => this.eventMessageTypes[eventName] = registration);
    }

    /// <summary>
    /// Registers the message of every event whose name begins with a prefix to be recognized when received from
    /// the connection. An event whose exact name is registered is read through that registration instead.
    /// </summary>
    /// <typeparam name="T">The type of data to be returned in the events.</typeparam>
    /// <param name="eventNamePrefix">The prefix of the names of the events, which must end in a period.</param>
    /// <exception cref="ArgumentException">Thrown when the prefix is <see langword="null"/> or does not end in a period, or when it contains, or is contained by, a prefix already registered with this transport.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when the transport has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown if the transport is connecting, or its session has begun.</exception>
    public virtual void RegisterEventMessagePrefix<T>(string eventNamePrefix)
    {
        EventMessageRegistration registration = CreateEventMessageRegistration<T>();
        this.RegisterEventMessageType(() => this.eventMessagePrefixTypes.Add(eventNamePrefix, registration));
    }

    /// <summary>
    /// Asynchronously releases the resources used by this <see cref="Transport"/>.
    /// </summary>
    /// <returns>A task that represents the asynchronous dispose operation.</returns>
    /// <remarks>
    /// Disposal ends the session as <see cref="DisconnectAsync"/> does, except that it logs the errors of the session at
    /// <see cref="WebDriverBiDiLogLevel.Warn"/> instead of throwing them, and cannot be canceled. If the session is already
    /// ending, it waits for it to end.
    /// </remarks>
    public async ValueTask DisposeAsync()
    {
        Interlocked.Exchange(ref this.isDisposedFlag, 1);
        EndRequest request = new(false);
        this.RequestEnd(TransportDisconnectReason.Disposed, request);
        await this.endedSource.Task.ConfigureAwait(false);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Passes every later occurrence of the events of this transport that have a counterpart on the driver on to it, after the
    /// observers of this transport's own event.
    /// </summary>
    /// <param name="logMessageTarget">The source of the counterpart of <see cref="OnLogMessage"/>.</param>
    /// <param name="eventHandlerErrorTarget">The source of the counterpart of <see cref="OnEventHandlerErrorOccurred"/>.</param>
    /// <param name="disconnectedTarget">The source of the counterpart of <see cref="OnDisconnected"/>.</param>
    /// <param name="connectionLostTarget">The source of the counterpart of <see cref="OnConnectionLost"/>.</param>
    internal void ForwardEventsTo(
        ObservableEventSource<LogMessageEventArgs> logMessageTarget,
        ObservableEventSource<EventHandlerErrorOccurredEventArgs> eventHandlerErrorTarget,
        ObservableEventSource<TransportDisconnectedEventArgs> disconnectedTarget,
        ObservableEventSource<ConnectionLostEventArgs> connectionLostTarget)
    {
        this.logMessageEventSource.ForwardTo(logMessageTarget);
        this.eventHandlerErrorOccurredEventSource.ForwardTo(eventHandlerErrorTarget);
        this.disconnectedEventSource.ForwardTo(disconnectedTarget);
        this.connectionLostEventSource.ForwardTo(connectionLostTarget);
    }

    /// <summary>
    /// Reports the failure of an event handler: raises <see cref="OnEventHandlerErrorOccurred"/>, and treats the failure
    /// as <see cref="EventHandlerExceptionBehavior"/> says, logging it if that is <see cref="TransportErrorBehavior.Ignore"/>.
    /// </summary>
    /// <param name="errorInfo">The details of the observer failure.</param>
    /// <returns>A task that represents the asynchronous operation.</returns>
    /// <remarks>
    /// Once the session is over, every failure is logged, whatever <see cref="EventHandlerExceptionBehavior"/> says.
    /// </remarks>
    internal Task ReportEventObserverErrorAsync(EventObserverErrorInfo errorInfo) => this.ReportHandlerFailureAsync(errorInfo, null);

    /// <summary>
    /// Reports the failure of a handler of a diagnostic event as <see cref="ReportEventObserverErrorAsync"/> does, except
    /// that it is neither raised nor logged to that handler, and that a handler that fails when told of it is not reported
    /// to anybody, so that failing handlers cannot set each other off.
    /// </summary>
    /// <param name="errorInfo">The details of the observer failure.</param>
    /// <returns>A task that represents the asynchronous operation.</returns>
    internal Task ReportDiagnosticEventObserverErrorAsync(EventObserverErrorInfo errorInfo) => this.ReportHandlerFailureAsync(errorInfo, this.RecordHandlerFailureAsync);

    /// <summary>
    /// Gets the exception that every command throws once an error has ended the session.
    /// </summary>
    /// <param name="exception">When this method returns <see langword="true"/>, the exception.</param>
    /// <returns><see langword="true"/> if an error has ended the session, or is ending it; otherwise, <see langword="false"/>.</returns>
    /// <remarks>The caller must throw the exception, as the errors it describes are recorded as reported.</remarks>
    internal bool TryGetTerminationException([NotNullWhen(true)] out Exception? exception)
    {
        IList<Exception> errors = this.Phase >= TransportPhase.Ending ? this.UnhandledErrors.ReportTerminateExceptions(true) : [];
        exception = errors.Count == 0 ? null : this.CreateTerminationException(errors);
        return exception is not null;
    }

    /// <summary>
    /// Executes the given action if events and type info resolvers can still be registered.
    /// </summary>
    /// <param name="action">The action to execute.</param>
    /// <returns><see langword="true"/> if the action was executed; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// The state is tested and <paramref name="action"/> is executed under the lock that <see cref="ConnectAsync"/>
    /// takes to publish <see cref="TransportState.Connecting"/>, so a registration either completes before a connect
    /// attempt begins, or is rejected. The action must therefore neither block nor call code that can be overridden.
    /// </remarks>
    internal bool TryExecuteBeforeSession(Action action)
    {
        lock (this.stateLock)
        {
            if (!this.CanRegister)
            {
                return false;
            }

            action();
            return true;
        }
    }

    /// <summary>
    /// Adds an event message type to the map of known event message types. To intercept or rewrite
    /// registrations, override <see cref="RegisterEventMessage{T}"/>, which the driver calls.
    /// </summary>
    /// <param name="eventName">The name of the event.</param>
    /// <param name="eventMessageType">The type of data to be returned in the event.</param>
    /// <remarks>
    /// The type is deserialized through the serializer's metadata for it, because the envelope
    /// converter needs the payload type as a compile-time argument and building it for a runtime
    /// <see cref="Type"/> would need reflection, which native AOT cannot keep. Envelopes registered
    /// this way are therefore read more leniently than those registered through
    /// <see cref="RegisterEventMessage{T}"/>: a missing or null <c>params</c> is
    /// accepted here, and surfaces later as a protocol error rather than as a deserialization
    /// failure. Register through <see cref="RegisterEventMessage{T}"/> wherever the payload type is
    /// known at compile time.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">Thrown when the transport has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown if the transport is connecting, or its session has begun.</exception>
    protected void AddEventMessageType(string eventName, Type eventMessageType)
    {
        this.RegisterEventMessageType(() => this.eventMessageTypes[eventName] = new EventMessageRegistration(eventMessageType, null));
    }

    /// <summary>
    /// Creates a <see cref="Command"/> object from the specified command parameters.
    /// </summary>
    /// <param name="commandData">The <see cref="CommandParameters"/> object containing the command data.</param>
    /// <returns>The created <see cref="Command"/>.</returns>
    /// <remarks>
    /// This method allows a developer to override the creation of a command. This is useful
    /// for cases where additional properties need to be sent in the command envelope as
    /// opposed to the command parameters object.
    /// </remarks>
    protected virtual Command CreateCommand(CommandParameters commandData)
    {
        // The command times out on this transport's clock, so a transport running on virtual time
        // (in a test, say) times its commands out on that same clock.
        long commandId = this.GetNextCommandId();
        Command command = new(commandId, commandData, this.TimeProvider);
        return command;
    }

    /// <summary>
    /// Increments the command ID for the command to be sent.
    /// </summary>
    /// <returns>The command ID for the command to be sent.</returns>
    /// <remarks>
    /// Command IDs are unique for the lifetime of the transport.
    /// </remarks>
    protected long GetNextCommandId()
    {
        return Interlocked.Increment(ref this.nextCommandId);
    }

    /// <summary>
    /// Serializes a command for transmission across the WebSocket connection.
    /// </summary>
    /// <param name="command">The command to serialize.</param>
    /// <returns>The UTF-8 encoded JSON bytes representing the command.</returns>
    protected virtual byte[] SerializeCommand(Command command)
    {
        // Use the JsonSerializer.Serialize() overload that takes a JsonTypeInfo
        // to remove warnings when publishing AOT compiled applications.
        return JsonSerializer.SerializeToUtf8Bytes(command, this.commandJsonTypeInfo);
    }

    /// <summary>
    /// Creates an <see cref="IncomingMessage"/> object for the data received by this <see cref="Transport"/>.
    /// </summary>
    /// <param name="owner">
    /// The <see cref="IMemoryOwner{T}"/> whose buffer contains the incoming message data.
    /// Ownership transfers to the returned <see cref="IncomingMessage"/>, which will dispose it on disposal.
    /// </param>
    /// <param name="length">The length, in bytes, of the incoming message within the owner's buffer.</param>
    /// <returns>The <see cref="IncomingMessage"/> object for the data received.</returns>
    protected virtual IncomingMessage CreateIncomingMessage(IMemoryOwner<byte> owner, int length)
    {
        return new IncomingMessage(owner, length);
    }

    /// <summary>
    /// Asynchronously releases the resources of a derived class. This implementation does nothing.
    /// </summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    /// <remarks>
    /// This method is called once, when the session ends, whatever the cause, or when a transport that never began one is
    /// disconnected or disposed. It is called after the connection has stopped and the messages received have been processed;
    /// if a handler is still running at the end of <see cref="ShutdownTimeout"/>, it is called once that handler has finished.
    /// An exception it throws is logged, and the ending goes on.
    /// </remarks>
    protected virtual ValueTask DisposeAsyncCore()
    {
        return default;
    }

    /// <summary>
    /// Processes a single incoming message read from the connection.
    /// </summary>
    /// <param name="packet">The incoming message to process.</param>
    /// <param name="pendingCommands">
    /// The pending commands against which a response in the message is resolved.
    /// </param>
    /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
    /// <remarks>
    /// This method is <see langword="protected virtual"/> to allow test doubles to observe or delay the
    /// processing of individual messages (for example to create a backlog of pending messages while the
    /// transport disconnects). If an override throws, the message is reported as a protocol error, a command that it
    /// answers fails, and the next message is processed.
    /// </remarks>
    protected virtual async Task ProcessMessageAsync(IncomingMessage packet, PendingCommandCollection pendingCommands)
    {
        bool isProcessed = false;
        using (packet)
        {
            if (this.MessageEventsLifetime.IsDispatchStopped)
            {
                // An override has held the message until now.
                await this.LogAsync(GetDiscardedMessagesText(1), WebDriverBiDiLogLevel.Warn).ConfigureAwait(false);
                return;
            }

            try
            {
                packet.Parse();
            }
            catch (JsonException e)
            {
                // JSON parsing errors are regarded as "unknown message" errors, rather than
                // "protocol errors." Protocol errors are defined as valid JSON messages that
                // resemble protocol data structures, but do not fit the payload definitions
                // of the protocol. Here, we just log the error; the error will be processed
                // to be added to the proper unhandled error collection in the "if (!isProcessed)"
                // block below.
                await this.LogAsync($"Unexpected error parsing JSON message: {e.Message}", WebDriverBiDiLogLevel.Error).ConfigureAwait(false);
            }

            if (packet.MessageKind == IncomingMessageKind.Filtered)
            {
                isProcessed = true;
            }
            else if (packet.MessageKind == IncomingMessageKind.CommandResponse)
            {
                isProcessed = await this.ProcessCommandResponseMessageAsync(packet, pendingCommands).ConfigureAwait(false);
            }
            else if (packet.MessageKind == IncomingMessageKind.ErrorResponse)
            {
                isProcessed = await this.ProcessErrorMessageAsync(packet, pendingCommands).ConfigureAwait(false);
            }
            else if (packet.MessageKind == IncomingMessageKind.Event)
            {
                isProcessed = await this.ProcessEventMessageAsync(packet).ConfigureAwait(false);
            }

            if (!isProcessed)
            {
                string message = packet.MessageText;
                WebDriverBiDiEventSource.RaiseEvent.UnknownMessageReceived(this.ConnectionId, this.CurrentSessionId, packet.MessageKind, packet.MessageLength);
                await this.OnProtocolUnknownMessageReceivedAsync(new UnknownMessageReceivedEventArgs(message)).ConfigureAwait(false);
                this.RecordError(UnhandledErrorKind.UnknownMessage, new WebDriverBiDiException($"Received unknown message from protocol connection: {message}"), "Unknown message from connection");
            }
        }
    }

    /// <summary>
    /// Captures an unhandled error in the protocol.
    /// </summary>
    /// <param name="errorType">The <see cref="UnhandledErrorKind"/> describing the type of error.</param>
    /// <param name="ex">The exception thrown for the error.</param>
    /// <param name="terminalReason">The reason for terminating the session, if the error is a terminal error.</param>
    /// <remarks>
    /// This method is <see langword="protected virtual"/> to allow test doubles to
    /// precisely determine when an unhandled error has been captured and propagated
    /// to the unhandled errors collection. If an override throws, its failure is logged, and the error is captured
    /// all the same. It is not called for the failure of an event handler once the session is over.
    /// </remarks>
    protected virtual void CaptureUnhandledError(UnhandledErrorKind errorType, Exception ex, string terminalReason)
    {
        this.StoreError(errorType, ex, terminalReason);
    }

    /// <summary>
    /// Gets the type info resolver to be used for JSON serialization and deserialization.
    /// By default, this method returns a resolver that uses reflection, but if reflection-
    /// based serialization is not available (e.g., in AOT scenarios), it returns a source-
    /// generated resolver.
    /// </summary>
    /// <returns>The <see cref="IJsonTypeInfoResolver"/> to use.</returns>
    /// <remarks>
    /// This method is excluded from code coverage because the behavior it provides is
    /// environment-specific and cannot be reliably tested in a consistent manner across
    /// different test environments. The method's logic is straightforward and primarily
    /// serves to select the appropriate JSON type info resolver based on the capabilities
    /// of the runtime environment, rather than containing complex logic that would benefit
    /// from unit testing.
    /// </remarks>
    [ExcludeFromCodeCoverage]
    [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Guarded by JsonSerializer.IsReflectionEnabledByDefault feature switch; trimmed away under PublishAot")]
    [UnconditionalSuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Guarded by JsonSerializer.IsReflectionEnabledByDefault feature switch; trimmed away under PublishAot")]
    private static IJsonTypeInfoResolver CreateTypeInfoResolver()
    {
        return JsonSerializer.IsReflectionEnabledByDefault
            ? new DefaultJsonTypeInfoResolver()
            : WebDriverBiDiJsonSerializerContext.Default;
    }

    /// <summary>
    /// Applies the contract rules the transport enforces to every type info a resolver creates, whether the resolver
    /// is the library's own or one registered by a consumer.
    /// </summary>
    /// <param name="resolver">The resolver to modify.</param>
    /// <returns>The modified resolver.</returns>
    /// <remarks>
    /// The members that describe a command are removed first, so that the extension-data guard judges names against
    /// the properties that are actually written.
    /// </remarks>
    private static IJsonTypeInfoResolver AddContractModifiers(IJsonTypeInfoResolver resolver)
    {
        return ExtensionDataNameGuard.AddTo(CommandParametersContract.AddTo(resolver));
    }

    private static EventMessageRegistration CreateEventMessageRegistration<T>()
    {
        // T is a compile-time generic argument here, so building the envelope's type info with the
        // library-owned converter is ahead-of-time compatible and needs only T to be resolvable.
        return new EventMessageRegistration(typeof(EventMessage<T>), static options => JsonMetadataServices.CreateValueInfo<EventMessage<T>>(options, new EventMessageJsonConverter<T>()));
    }

    private static ReceivedDataDictionary ConvertPayloadExtensionData(Dictionary<string, JsonElement>? extensionData)
    {
        return extensionData is null ? ReceivedDataDictionary.EmptyDictionary : JsonConverterUtilities.ConvertIncomingExtensionData(extensionData);
    }

    private static string TruncateMessage(string message, int maxLength)
    {
        if (message.Length <= maxLength)
        {
            return message;
        }

#if NETSTANDARD2_0
        return string.Concat(message.Substring(0, maxLength), "...");
#else
        return string.Concat(message.AsSpan(0, maxLength), "...");
#endif
    }

    /// <summary>
    /// Describes why a command response could not be deserialized, naming the depth limit when the response exceeds it.
    /// </summary>
    /// <param name="packet">The response message.</param>
    /// <returns>The message for the exception that fails the command.</returns>
    /// <remarks>
    /// The serializer reports a response nested too deeply as malformed JSON, which hides the cause and its remedy.
    /// The depth is measured only once deserialization has failed.
    /// </remarks>
    private static string DescribeResponseFailure(IncomingMessage packet)
    {
        int depth = MeasureJsonDepth(packet.MessageData.Span);
        return depth > MaxJsonDepth
            ? $"Response is nested {depth} levels of JSON deep, beyond the limit of {MaxJsonDepth} levels the library reads; limit the depth the remote end serializes with SerializationOptions.MaxObjectDepth or SerializationOptions.MaxDomDepth (response JSON:{packet.MessageText})"
            : $"Response did not contain properly formed JSON for response type (response JSON:{packet.MessageText})";
    }

    private static int MeasureJsonDepth(ReadOnlySpan<byte> json)
    {
        // Reading tokens does not recurse, so this is safe at any depth. The message was already parsed as a document,
        // so it is well formed.
        Utf8JsonReader reader = new(json, new JsonReaderOptions { MaxDepth = int.MaxValue });
        int maximumDepth = 0;
        while (reader.Read())
        {
            if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
            {
                maximumDepth = Math.Max(maximumDepth, reader.CurrentDepth + 1);
            }
        }

        return maximumDepth;
    }

    private static string GetDiscardedMessagesText(int messageCount)
    {
        return $"Discarded {messageCount} message(s) received but not processed when the session ended";
    }

    private void ThrowIfDisposed()
    {
        if (this.IsDisposed)
        {
            throw new ObjectDisposedException(this.GetType().FullName);
        }
    }

    private Exception CreateRefusalException()
    {
        if (this.IsDisposed)
        {
            return new ObjectDisposedException(this.GetType().FullName);
        }

        return this.TryGetTerminationException(out Exception? terminationException)
            ? terminationException
            : new WebDriverBiDiConnectionException("Transport must be connected to a remote end to execute commands.");
    }

    private void RegisterEventMessageType(Action registrationAction)
    {
        this.ThrowIfDisposed();
        if (!this.TryExecuteBeforeSession(registrationAction))
        {
            throw new InvalidOperationException("Cannot register an event message after the transport has started connecting");
        }
    }

    /// <summary>
    /// Rebuilds the serializer state so that the resolvers registered since the last connect attempt participate
    /// in serialization and deserialization, combined with the resolvers already in effect.
    /// </summary>
    /// <remarks>
    /// A <see cref="JsonSerializerOptions"/> becomes read-only once type info has been obtained from it, as the
    /// constructor does. This builds a fresh, mutable copy that combines the existing resolvers with the new ones, then
    /// re-derives the cached command and error type infos. No type info of a response or an event is cached before
    /// the session begins. The existing resolvers come first: a source-generated context in another assembly may hold metadata
    /// for a library type it cannot fully construct, which must not displace the library's own. Each added
    /// resolver is guarded against extension data that shadows a serialized property name,
    /// as the library's own resolver is.
    /// </remarks>
    private void ApplyRegisteredTypeInfoResolvers()
    {
        if (this.appliedTypeInfoResolverCount == this.typeInfoResolvers.Count)
        {
            return;
        }

        List<IJsonTypeInfoResolver?> resolvers = [this.options.TypeInfoResolver];
        for (int i = this.appliedTypeInfoResolverCount; i < this.typeInfoResolvers.Count; i++)
        {
            resolvers.Add(AddContractModifiers(this.typeInfoResolvers[i]));
        }

        this.options = new JsonSerializerOptions(this.options)
        {
            TypeInfoResolver = JsonTypeInfoResolver.Combine([.. resolvers]),
        };
        this.appliedTypeInfoResolverCount = this.typeInfoResolvers.Count;
        this.commandJsonTypeInfo = (JsonTypeInfo<Command>)this.options.GetTypeInfo(typeof(Command));
        this.errorResponseJsonTypeInfo = (JsonTypeInfo<ErrorResponseMessage>)this.options.GetTypeInfo(typeof(ErrorResponseMessage));
    }

    /// <summary>
    /// Gets the type info used to deserialize responses to a command, preferring the command's own
    /// envelope type info (which needs only the result type to be resolvable) over the serializer options.
    /// </summary>
    /// <param name="command">The command awaiting a response.</param>
    /// <returns>The type info for the response envelope.</returns>
    private JsonTypeInfo GetResponseTypeInfo(Command command)
    {
        // Look the cache up before falling back to GetOrAdd: the factory lambda captures the command
        // and this transport, so passing it to GetOrAdd allocates a closure on every response, while
        // the cache misses only once per response type.
        if (this.responseTypeInfoCache.TryGetValue(command.ResponseType, out JsonTypeInfo? cachedTypeInfo))
        {
            return cachedTypeInfo;
        }

        return this.responseTypeInfoCache.GetOrAdd(
            command.ResponseType,
            _ => command.CommandParameters.CreateResponseTypeInfo(this.options) ?? this.options.GetTypeInfo(command.ResponseType));
    }

    // A failing observer of the transport's own events is reported by the observer itself, through the
    // reporter each event is created with (see CreateEventSource), so notifying these events does not
    // throw for an observer's failure.
    private Task OnProtocolEventReceivedAsync(EventReceivedEventArgs e)
    {
        return this.eventReceivedEventSource.NotifyObserversAsync(e);
    }

    private Task OnProtocolErrorEventReceivedAsync(ErrorReceivedEventArgs e)
    {
        return this.unexpectedErrorReceivedEventSource.NotifyObserversAsync(e);
    }

    private Task OnProtocolUnknownMessageReceivedAsync(UnknownMessageReceivedEventArgs e)
    {
        return this.unknownMessageReceivedEventSource.NotifyObserversAsync(e);
    }

    private async Task OnConnectionDataReceivedAsync(ConnectionDataReceivedEventArgs e)
    {
        IncomingMessage message;
        try
        {
            message = this.CreateIncomingMessage(e.BufferOwner, e.DataLength);
        }
        catch (Exception ex)
        {
            e.BufferOwner.Dispose();
            await this.LogAsync($"Unexpected error receiving a message: {ex.Message}", WebDriverBiDiLogLevel.Error).ConfigureAwait(false);
            WebDriverBiDiEventSource.RaiseEvent.ProtocolError(this.ConnectionId, this.CurrentSessionId, ex.Message, "Unexpected error receiving a message");
            this.RecordError(UnhandledErrorKind.ProtocolError, ex, "Unexpected error receiving a message");
            return;
        }

        if (!this.session.TryEnqueueMessage(message))
        {
            // The connection gave up waiting for its receive loop, which has gone on.
            message.Dispose();
            await this.LogAsync(GetDiscardedMessagesText(1), WebDriverBiDiLogLevel.Warn).ConfigureAwait(false);
        }
    }

    private ConnectAttempt BeginConnecting()
    {
        TransportPhase phase;
        lock (this.stateLock)
        {
            this.ThrowIfDisposed();
            phase = this.Phase;
            if (phase == TransportPhase.New)
            {
                // Published before anything is awaited, so that no registration is accepted from here on.
                this.Phase = TransportPhase.Starting;
                this.connectAttempt = new ConnectAttempt();
                return this.connectAttempt;
            }
        }

        string reason = phase switch
        {
            TransportPhase.Starting => "The transport is already connecting",
            TransportPhase.Started => $"The transport is already connected to {this.Connection.ConnectionString}",
            TransportPhase.Ending => "The session of this transport is ending",
            _ => "The session of this transport has ended",
        };
        throw new WebDriverBiDiConnectionException($"{reason}; a transport serves one session, so create a new driver to connect again");
    }

    private async Task OpenConnectionAsync(string connectionString, CancellationToken cancellationToken)
    {
        WebDriverBiDiEventSource.RaiseEvent.ConnectionOpening(this.ConnectionId, string.Empty, connectionString);

        cancellationToken.ThrowIfCancellationRequested();
        this.ApplyRegisteredTypeInfoResolvers();

        // An adopted connection can deliver before the transport connects. Those messages belong to no session.
        List<IncomingMessage> earlyMessages = this.session.TakeQueuedMessages();
        this.session = new TransportSession(this.maxTrackedCanceledCommands);
        this.UnhandledErrors.ClearUnhandledErrors();
        this.TerminationReason = NormalShutdownReason;

        // Logged only now, so that the failure of a log observer is not cleared with the errors before this session.
        await this.LogAsync("Transport connecting", WebDriverBiDiLogLevel.Info).ConfigureAwait(false);
        await this.DiscardEarlyMessagesAsync(earlyMessages).ConfigureAwait(false);

        if (!this.Connection.IsActive)
        {
            await this.Connection.StartAsync(connectionString, cancellationToken).ConfigureAwait(false);
        }
        else if (this.Connection.ConnectionString != connectionString)
        {
            // The connection string for a connection is immutable while the connection is
            // connected. Rejecting the mismatch keeps a caller from believing a session was
            // established with the remote end they named while it runs against a different one.
            throw new ArgumentException($"The connection is already open to '{this.Connection.ConnectionString}'; connecting the transport cannot change the connection string of an open connection. Pass that same value to use the open connection.", nameof(connectionString));
        }
    }

    // Publishes the session, unless a disconnect, a disposal or a loss has ended the attempt. One that comes later
    // finds the session, and ends that.
    private bool TryBeginSession(ConnectAttempt attempt)
    {
        lock (this.stateLock)
        {
            if (attempt.EndReason is not null || attempt.Loss is not null)
            {
                return false;
            }

            this.session.StartMessageQueueProcessing(this.ReadIncomingMessagesAsync);
            this.Phase = TransportPhase.Started;
            return true;
        }
    }

    // Leaves the transport able to connect again if the connection never opened, and ends it otherwise. Always throws.
    private async Task EndFailedAttemptAsync(ConnectAttempt attempt, Exception? failure, CancellationToken cancellationToken)
    {
        bool isConnectionUsable = failure is not null && !this.Connection.HasEnded;
        bool isOver;
        TransportDisconnectReason? endReason;
        WebDriverBiDiConnectionException? loss;
        List<IncomingMessage> earlyMessages;
        lock (this.stateLock)
        {
            endReason = attempt.EndReason;
            loss = attempt.Loss?.Exception;
            isOver = endReason is not null || !isConnectionUsable;
            earlyMessages = this.session.TakeQueuedMessages();
            if (!isOver)
            {
                this.Phase = TransportPhase.New;
            }
        }

        string message = failure?.Message ?? loss?.Message ?? "The attempt to connect was ended";
        WebDriverBiDiEventSource.RaiseEvent.ConnectionError(this.ConnectionId, this.CurrentSessionId, message);
        await this.DiscardEarlyMessagesAsync(earlyMessages).ConfigureAwait(false);
        if (isOver)
        {
            this.StartEnding(null, null);
            await this.overSource.Task.ConfigureAwait(false);
        }

        if (endReason == TransportDisconnectReason.Disposed)
        {
            throw new ObjectDisposedException(this.GetType().FullName, "The transport was disposed while it was connecting; the connect attempt did not complete.");
        }

        if (endReason is not null)
        {
            throw new OperationCanceledException("The transport was disconnected while it was connecting; the connect attempt did not complete.", failure);
        }

        if (failure is OperationCanceledException && cancellationToken.IsCancellationRequested)
        {
            // Names the caller's token rather than the linked one, which the caller has never seen.
            throw new OperationCanceledException(failure.Message, failure, cancellationToken);
        }

#pragma warning disable IDE0011, SA1503
        if (failure is not null)
            ExceptionDispatchInfo.Capture(failure).Throw();
#pragma warning restore IDE0011, SA1503

        // The attempt neither failed nor was ended, so the connection was lost.
        throw new WebDriverBiDiConnectionException("The connection was lost while the session was being established; the remote end closed it, or the connection reported an error, before the transport finished connecting.", loss!);
    }

    private async Task DiscardEarlyMessagesAsync(List<IncomingMessage> messages)
    {
        if (messages.Count == 0)
        {
            return;
        }

        messages.ForEach(this.DisposeMessage);
        await this.LogAsync($"Discarded {messages.Count} message(s) that arrived before the transport connected; they belong to no session and were not dispatched", WebDriverBiDiLogLevel.Warn).ConfigureAwait(false);
    }

    private void DisposeMessage(IncomingMessage message)
    {
        this.RunGuarded(message.Dispose, "releasing the memory of a message");
    }

    private void RunGuarded(Action action, string description)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            this.Log($"Unexpected exception {description}: {ex.Message}", WebDriverBiDiLogLevel.Warn);
        }
    }

    // Begins the ending of the session, or joins one that has begun. A request is given the errors of the session when it is
    // over, or at once if it is over already.
    private void RequestEnd(TransportDisconnectReason reason, EndRequest? request = null, ConnectionLoss? loss = null)
    {
        Exception? errorToLog = null;
        CancellationTokenSource? attemptTokenSource = null;
        lock (this.stateLock)
        {
            TransportPhase phase = this.Phase;
            if (request is not null)
            {
                this.isEndRequested = true;
                if (!this.areErrorsReported)
                {
                    this.endRequests.Add(request);
                }
                else if (request.IsErrorThrown)
                {
                    request.Error = this.TakeErrors(false);
                }
                else
                {
                    errorToLog = this.TakeErrors(true);
                }
            }

            if (phase == TransportPhase.Started)
            {
                this.Phase = TransportPhase.Ending;
                this.PendingCommands.Close();
                this.StartEnding(reason, loss);
            }
            else if (phase == TransportPhase.Starting)
            {
                if (loss is not null)
                {
                    this.connectAttempt.Loss ??= loss;
                }
                else
                {
                    this.connectAttempt.EndReason ??= reason;
                    attemptTokenSource = this.connectAttempt.EndRequestedTokenSource;
                }
            }
            else if (phase == TransportPhase.New && request is not null)
            {
                this.Phase = TransportPhase.Ended;
                this.StartEnding(null, null);
            }
        }

        if (attemptTokenSource is not null)
        {
            _ = CancellationUtilities.CancelInBackgroundAsync(attemptTokenSource, this.LogAsync);
        }

        this.LogUnthrownErrors(errorToLog);
    }

    // Called with the state lock held, or by the one attempt to connect that has failed.
    private void StartEnding(TransportDisconnectReason? reason, ConnectionLoss? loss)
    {
        _ = Task.Run(() => this.EndAsync(reason, loss));
    }

    /// <summary>
    /// Ends the session, whatever the cause. It runs once, and nothing cancels it. A failure in one step is logged, and the
    /// steps after it still run.
    /// </summary>
    /// <param name="reason">What ended the session, or <see langword="null"/> if none had begun.</param>
    /// <param name="loss">The loss of the connection, if that is what ended the session.</param>
    /// <returns>A task that represents the asynchronous operation.</returns>
    private async Task EndAsync(TransportDisconnectReason? reason, ConnectionLoss? loss)
    {
        string stopReason = loss?.Reason ?? this.TerminationReason;
        TimeSpan elapsed = TimeSpan.Zero;
        if (reason is not null)
        {
            await this.session.AnnouncedTask.ConfigureAwait(false);
            if (loss is null)
            {
                WebDriverBiDiEventSource.RaiseEvent.ConnectionClosing(this.ConnectionId, this.CurrentSessionId, stopReason);
            }
            else
            {
                await this.LogAsync(loss.LogMessage, loss.LogLevel).ConfigureAwait(false);
            }

            // An event handler may be waiting for a command, and would hold up the messages queued behind its own.
            long searchTimestamp = this.TimeProvider.GetTimestamp();
            HashSet<long> answeredCommandIds = this.session.GetUnprocessedReplyCommandIds(() => TimeoutUtilities.GetRemainingTimeout(this.ShutdownTimeout, this.TimeProvider.GetElapsedTime(searchTimestamp)) == TimeSpan.Zero);
            this.EndPendingCommands(answeredCommandIds, reason.Value, loss, "before its reply was received");
            elapsed = this.TimeProvider.GetElapsedTime(searchTimestamp);
        }

        await this.RunEndingStepAsync(() => this.Connection.StopAsync(CancellationToken.None)).ConfigureAwait(false);

        long processingTimestamp = this.TimeProvider.GetTimestamp();
        if (reason is null)
        {
            await this.DiscardEarlyMessagesAsync(this.session.TakeQueuedMessages()).ConfigureAwait(false);
        }
        else
        {
            await this.FinishProcessingAsync(TimeoutUtilities.GetRemainingTimeout(this.ShutdownTimeout, elapsed)).ConfigureAwait(false);
            this.EndPendingCommands(new HashSet<long>(), reason.Value, loss, "after its reply was received, but before that was processed");
        }

        await this.ReleaseResourcesAsync(TimeoutUtilities.GetRemainingTimeout(this.ShutdownTimeout, elapsed + this.TimeProvider.GetElapsedTime(processingTimestamp))).ConfigureAwait(false);
        if (reason is not null)
        {
            WebDriverBiDiEventSource.RaiseEvent.ConnectionClosed(this.ConnectionId, this.CurrentSessionId);
            WebDriverBiDiEventSource.RaiseEvent.TransportStopped(this.ConnectionId, this.CurrentSessionId, stopReason);
            this.session.RaiseMessageStatisticsEvent(this.ConnectionId);
            await this.LogAsync("Transport disconnected", WebDriverBiDiLogLevel.Info).ConfigureAwait(false);
        }

        // Delivered before the errors are taken, so that they always include the failures of the handlers of log messages.
        long deliveryTimestamp = this.TimeProvider.GetTimestamp();
        bool isDelivered = await this.WaitForDiagnosticEventsAsync(deliveryTimestamp).ConfigureAwait(false);
        this.LogUnthrownErrors(this.PublishEnd());
        TimeSpan raiseTimeout = TimeoutUtilities.GetRemainingTimeout(this.ShutdownTimeout, this.TimeProvider.GetElapsedTime(deliveryTimestamp));
        if (!await this.WaitForCompletionAsync(this.RaiseEndEventsAsync(reason, loss), raiseTimeout).ConfigureAwait(false) && raiseTimeout != TimeSpan.Zero)
        {
            await this.LogAsync($"Timed out waiting for the filter of a data collector of {nameof(this.OnDisconnected)} or {nameof(this.OnConnectionLost)}; the handlers of the event will be called once it has returned", WebDriverBiDiLogLevel.Warn).ConfigureAwait(false);
        }

        if (isDelivered)
        {
            // For what has been logged since.
            await this.WaitForDiagnosticEventsAsync(deliveryTimestamp).ConfigureAwait(false);
        }

        this.endedSource.SetResult(0);
    }

    // Completes when every collector of the events has its data and every handler has been started. Only the filter of a
    // collector can hold it up.
    private async Task RaiseEndEventsAsync(TransportDisconnectReason? reason, ConnectionLoss? loss)
    {
        if (reason is not null)
        {
            await this.disconnectedEventSource.StartHandlersAsync(new TransportDisconnectedEventArgs(reason.Value)).ConfigureAwait(false);
            if (loss is not null)
            {
                await this.connectionLostEventSource.StartHandlersAsync(new ConnectionLostEventArgs(loss.Exception)).ConfigureAwait(false);
            }
        }

        this.EndEventsLifetime.SignalNoMoreEvents();
    }

    private async Task RunEndingStepAsync(Func<Task> step)
    {
        try
        {
            await step().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            await this.LogAsync($"Unexpected exception while the session was ending: {ex.Message}", WebDriverBiDiLogLevel.Warn).ConfigureAwait(false);
        }
    }

    private void EndPendingCommands(ISet<long> excludedCommandIds, TransportDisconnectReason reason, ConnectionLoss? loss, string replyDescription)
    {
        string cause = reason switch
        {
            TransportDisconnectReason.Stopped => "The session was stopped",
            TransportDisconnectReason.Disposed => "The session was ended by disposal",
            TransportDisconnectReason.Terminated => "The session was ended by an error",

            // A lost connection always has a loss.
            _ => loss!.Exception.Message,
        };
        this.PendingCommands.EndPendingCommands(excludedCommandIds, command =>
        {
            string description = $"{cause}; command {command.CommandName} with id {command.CommandId} ended {replyDescription}";
            command.SessionEndDescription = description;

            // Each command has an exception of its own, as throwing one adds to its stack trace.
            this.RunGuarded(() => _ = loss is null ? command.Cancel() : command.SetException(new WebDriverBiDiConnectionException(description, loss.Exception.InnerException ?? loss.Exception)), $"ending command {command.CommandId}");
        });
    }

    private async Task FinishProcessingAsync(TimeSpan timeout)
    {
        Task processedTask = this.session.CloseMessageQueue();
        if (!processedTask.IsCompleted)
        {
            // Logged only when there is something to wait for, so that the log shows what is held up, and for how long at most.
            await this.LogAsync($"Waiting for message processing to complete (timeout: {timeout})", WebDriverBiDiLogLevel.Debug).ConfigureAwait(false);
            if (!await this.WaitForCompletionAsync(processedTask, timeout).ConfigureAwait(false))
            {
                await this.LogAsync("Timed out waiting for message processing to complete when the session ended; a handler that is still running is left to finish, and the observers not yet called for its message will not be called", WebDriverBiDiLogLevel.Warn).ConfigureAwait(false);
            }
        }

        int discardedMessageCount = 0;
        foreach (IncomingMessage message in this.session.GiveUpProcessing(this.MessageEventsLifetime))
        {
            if (this.PendingCommands.TrackedCanceledCommandCount > 0
                && TransportSession.GetReplyCommandId(message) is long commandId
                && this.PendingCommands.TryRemoveCanceledCommand(commandId, out CanceledCommandInfo? canceledCommand))
            {
                await this.ReportDiscardedCanceledCommandResponseAsync(canceledCommand).ConfigureAwait(false);
            }
            else
            {
                discardedMessageCount++;
            }

            this.DisposeMessage(message);
        }

        if (discardedMessageCount > 0)
        {
            await this.LogAsync(GetDiscardedMessagesText(discardedMessageCount), WebDriverBiDiLogLevel.Warn).ConfigureAwait(false);
        }
    }

    private async Task ReleaseResourcesAsync(TimeSpan timeout)
    {
        this.connectionDataReceivedObserver.Dispose();
        this.connectionErrorObserver.Dispose();
        this.connectionRemoteDisconnectObserver.Dispose();
        this.connectionStoppingObserver.Dispose();
        await this.RunEndingStepAsync(() => this.Connection.DisposeAsync().AsTask()).ConfigureAwait(false);

        // A handler that is still running may use the resources of a derived class, so they are released once it has finished.
        Task releaseTask = this.RunEndingStepAsync(async () =>
        {
            await this.session.MessageQueueProcessingTask.ConfigureAwait(false);
            await Task.Run(() => this.DisposeAsyncCore().AsTask()).ConfigureAwait(false);
        });
        if (!await this.WaitForCompletionAsync(releaseTask, timeout).ConfigureAwait(false) && timeout != TimeSpan.Zero)
        {
            await this.LogAsync($"Timed out waiting for {nameof(this.DisposeAsyncCore)} to complete when the session ended; it was left to finish", WebDriverBiDiLogLevel.Warn).ConfigureAwait(false);
        }
    }

    private async Task<bool> WaitForCompletionAsync(Task task, TimeSpan timeout)
    {
        using CancellationTokenSource timeoutCancelTokenSource = new();
        await Task.WhenAny(task, TimeoutUtilities.DelayAsync(this.TimeProvider, timeout, timeoutCancelTokenSource.Token)).ConfigureAwait(false);
        timeoutCancelTokenSource.Cancel();
        return task.IsCompleted;
    }

    // Waits for what has been logged so far to be delivered, until ShutdownTimeout has passed since the timestamp.
    // Returns whether it was.
    private async Task<bool> WaitForDiagnosticEventsAsync(long timestamp)
    {
        Task deliveryTask = this.DiagnosticEvents.WhenDeliveredAsync();
        TimeSpan shutdownTimeout = this.ShutdownTimeout;
        TimeSpan remainingTimeout = TimeoutUtilities.GetRemainingTimeout(shutdownTimeout, this.TimeProvider.GetElapsedTime(timestamp));
        bool isDelivered = deliveryTask.IsCompleted || await this.WaitForCompletionAsync(deliveryTask, remainingTimeout).ConfigureAwait(false);
        if (!isDelivered && shutdownTimeout != TimeSpan.Zero)
        {
            await this.LogAsync("Timed out waiting for log messages to be delivered when the session ended; a handler of OnLogMessage or OnEventHandlerErrorOccurred has not returned", WebDriverBiDiLogLevel.Warn).ConfigureAwait(false);
        }

        return isDelivered;
    }

    // Decides, in one step with the end of the session, who reports its errors: the first disconnect still waiting; the log,
    // if only disposals or canceled disconnects waited; or whoever comes first. Returns an exception to log.
    private Exception? PublishEnd()
    {
        Exception? errorToLog = null;
        lock (this.stateLock)
        {
            if (this.endRequests.Find(request => request.IsErrorThrown) is EndRequest firstRequest)
            {
                firstRequest.Error = this.TakeErrors(false);
            }
            else if (this.isEndRequested)
            {
                errorToLog = this.TakeErrors(true);
            }

            this.areErrorsReported = true;
            this.Phase = TransportPhase.Ended;
            this.MessageEventsLifetime.SignalNoMoreEvents();
        }

        this.overSource.SetResult(0);
        return errorToLog;
    }

    // Returns whether the request had already been given an error. Otherwise, it will not be given one.
    private bool TryGetErrorOfWithdrawnRequest(EndRequest request)
    {
        lock (this.stateLock)
        {
            this.endRequests.Remove(request);
            return request.Error is not null;
        }
    }

    // Takes the errors that nothing has reported. Called with the state lock held.
    private Exception? TakeErrors(bool isForLog)
    {
        this.UnhandledErrors.TryTakeExceptions(TransportErrorBehavior.Collect, out IList<Exception> collectedExceptions);
        IList<Exception> terminateExceptions = this.UnhandledErrors.ReportTerminateExceptions(false);
        if (collectedExceptions.Count + terminateExceptions.Count == 0)
        {
            return null;
        }

        // An AggregateException has the messages of all its exceptions in its own, which is what the log needs.
        bool isAggregate = isForLog || collectedExceptions.Count > 0;
        return this.CreateTerminationException([.. collectedExceptions, .. terminateExceptions], isAggregate ? TransportErrorBehavior.Collect : TransportErrorBehavior.Terminate);
    }

    private void LogUnthrownErrors(Exception? exception)
    {
        if (exception is not null)
        {
            this.Log($"Errors of the session that no disconnect has thrown: {exception.Message}", WebDriverBiDiLogLevel.Warn);
        }
    }

    // The observers of the connection's end return at once, as its receive loop waits for them.
    private Task OnConnectionRemotelyDisconnectedAsync(ConnectionDisconnectedEventArgs e)
    {
        const string Reason = "Remote end closed the connection";
        this.RequestEnd(TransportDisconnectReason.ConnectionLost, loss: new ConnectionLoss(Reason, new WebDriverBiDiConnectionException(Reason), "Remote end closed connection; pending commands failed", WebDriverBiDiLogLevel.Warn));
        return Task.CompletedTask;
    }

    // The transport's own ending has begun before it stops the connection, so only a stop by someone else has an effect here.
    private Task OnConnectionStoppingAsync(ConnectionDisconnectedEventArgs e)
    {
        const string Reason = "The connection was stopped by something other than its transport";
        this.RequestEnd(TransportDisconnectReason.ConnectionLost, loss: new ConnectionLoss(Reason, new WebDriverBiDiConnectionException(Reason), $"{Reason}; pending commands failed", WebDriverBiDiLogLevel.Warn));
        return Task.CompletedTask;
    }

    private Task OnConnectionErrorAsync(ConnectionErrorEventArgs e)
    {
        string message = e.Exception.Message;
        WebDriverBiDiEventSource.RaiseEvent.ConnectionError(this.ConnectionId, this.CurrentSessionId, message);
        this.RequestEnd(TransportDisconnectReason.ConnectionLost, loss: new ConnectionLoss($"Connection error: {message}", new WebDriverBiDiConnectionException($"Unexpected connection error: {message}", e.Exception), $"Connection error; pending commands failed: {message}", WebDriverBiDiLogLevel.Error));
        return Task.CompletedTask;
    }

    // Processes the session's messages until the queue is closed and empty. It never fails.
    private async Task ReadIncomingMessagesAsync()
    {
        // Dequeuing goes through the session rather than over the channel directly, which keeps the session's own
        // account of the queued messages accurate.
        PendingCommandCollection pendingCommands = this.PendingCommands;
        while (await this.session.WaitToDequeueMessageAsync().ConfigureAwait(false))
        {
            while (this.session.TryDequeueMessageForProcessing(out IncomingMessage? packet))
            {
                try
                {
                    await this.ProcessMessageAsync(packet, pendingCommands).ConfigureAwait(false);

                    // The message is disposed by now, but its kind was determined while it was
                    // processed and is retained, so it can still be read.
                    this.session.IncrementMessageReceivedCount(packet.MessageKind);
                }
                catch (Exception ex)
                {
                    await this.LogAsync($"Unexpected error in message processing loop: {ex.Message}", WebDriverBiDiLogLevel.Error).ConfigureAwait(false);
                    WebDriverBiDiEventSource.RaiseEvent.ProtocolError(this.ConnectionId, this.CurrentSessionId, ex.Message, "Unexpected error in message processing loop");
                    this.RecordError(UnhandledErrorKind.ProtocolError, ex, "Unexpected error in message processing loop");
                    if (this.session.ProcessingReplyCommandId is long commandId && pendingCommands.RemovePendingCommand(commandId, out Command? command))
                    {
                        this.RunGuarded(() => command.SetException(new WebDriverBiDiException($"The reply to command {command.CommandName} with id {commandId} could not be processed: {ex.Message}", ex)), $"ending command {commandId}");
                    }

                    this.DisposeMessage(packet);
                }
            }
        }
    }

    private async Task<bool> ProcessCommandResponseMessageAsync(IncomingMessage packet, PendingCommandCollection pendingCommands)
    {
        if (packet.TryGetCommandId(out long responseId))
        {
            if (pendingCommands.TryGetPendingCommand(responseId, out Command? executedCommand))
            {
                // It stays pending until its result is ready, so that the end of the session ends it if that never is.
                executedCommand.StopTiming();
                CommandResult? commandResult = null;
                Exception? failure = null;
                try
                {
                    JsonTypeInfo responseTypeInfo = this.GetResponseTypeInfo(executedCommand);
                    CommandResponseMessage response = packet.DeserializeCommandResponseMessage(responseTypeInfo);
                    commandResult = response.Result;

                    // Extension properties live in two distinct places and are never merged: inside the
                    // result object (AdditionalData) and on the response envelope (AdditionalResponseProperties).
                    commandResult.AdditionalData = ConvertPayloadExtensionData(packet.CollectPayloadExtensionData("result", this.options.GetTypeInfo(commandResult.GetType())));
                    commandResult.AdditionalResponseProperties = response.AdditionalData;
                    if (this.IsLogLevelEnabled(WebDriverBiDiLogLevel.Debug))
                    {
                        await this.LogAsync($"Received result for command '{executedCommand.CommandName}' (command ID: {executedCommand.CommandId})", WebDriverBiDiLogLevel.Debug).ConfigureAwait(false);
                    }
                }
                catch (Exception ex)
                {
                    failure = new WebDriverBiDiSerializationException(DescribeResponseFailure(packet), ex);
                }

                // A command whose caller gave up first has already reported that as its outcome.
                if (pendingCommands.RemovePendingCommand(responseId, out _))
                {
                    if (failure is null && executedCommand.SetResult(commandResult!))
                    {
                        WebDriverBiDiEventSource.RaiseEvent.CommandCompleted(this.ConnectionId, this.CurrentSessionId, responseId, executedCommand.CommandName, executedCommand.ElapsedMilliseconds);
                    }

                    if (failure is not null && executedCommand.SetException(failure))
                    {
                        WebDriverBiDiEventSource.RaiseEvent.CommandError(this.ConnectionId, this.CurrentSessionId, responseId, executedCommand.CommandName, ErrorCode.UnsetErrorCode, "invalid response json", "Command response could not be deserialized");
                    }

                    return true;
                }
            }

            if (pendingCommands.TryRemoveCanceledCommand(responseId, out CanceledCommandInfo? canceledCommand))
            {
                // The local end stopped waiting for this command (timeout, cancellation, or
                // shutdown), but the remote end answered anyway. This is not a protocol anomaly,
                // so it is reported for diagnostics and discarded rather than being routed to the
                // unknown-message pipeline.
                await this.ReportDiscardedCanceledCommandResponseAsync(canceledCommand).ConfigureAwait(false);
                return true;
            }
        }

        return false;
    }

    private async Task<bool> ProcessErrorMessageAsync(IncomingMessage packet, PendingCommandCollection pendingCommands)
    {
        try
        {
            // If the message doesn't match the schema of an actual error message,
            // an exception will be thrown by the JSON serializer, and we can log
            // the malformed response.
            if (packet.TryGetErrorResponse(this.errorResponseJsonTypeInfo, out ErrorResponseMessage? errorMessage))
            {
                ErrorResult result = errorMessage.GetErrorResponseData();
                if (errorMessage.CommandId.HasValue && pendingCommands.RemovePendingCommand(errorMessage.CommandId.Value, out Command? executedCommand))
                {
                    executedCommand.StopTiming();
                    if (this.IsLogLevelEnabled(WebDriverBiDiLogLevel.Debug))
                    {
                        await this.LogAsync($"Received error response for command '{executedCommand.CommandName}' (command ID: {errorMessage.CommandId.Value})", WebDriverBiDiLogLevel.Debug).ConfigureAwait(false);
                    }

                    if (executedCommand.SetResult(result))
                    {
                        WebDriverBiDiEventSource.RaiseEvent.CommandError(this.ConnectionId, this.CurrentSessionId, errorMessage.CommandId.Value, executedCommand.CommandName, result.ErrorCode, result.ErrorType.ToString(), result.ErrorMessage);
                    }
                }
                else if (errorMessage.CommandId.HasValue && pendingCommands.TryRemoveCanceledCommand(errorMessage.CommandId.Value, out CanceledCommandInfo? canceledCommand))
                {
                    // An error response for a command the local end stopped waiting for; see
                    // the equivalent branch in ProcessCommandResponseMessageAsync.
                    await this.ReportDiscardedCanceledCommandResponseAsync(canceledCommand).ConfigureAwait(false);
                }
                else
                {
                    string commandIdDescription = errorMessage.CommandId.HasValue ? $"for unknown command ID {errorMessage.CommandId.Value}" : "with no command ID";
                    await this.OnProtocolErrorEventReceivedAsync(new ErrorReceivedEventArgs(result)).ConfigureAwait(false);
                    this.RecordError(UnhandledErrorKind.UnexpectedError, new WebDriverBiDiProtocolException($"Received {result.ErrorCode} ('{result.ErrorType}') error {commandIdDescription}: {result.ErrorMessage}", result), $"Received error {commandIdDescription}");
                }
            }

            return true;
        }
        catch (Exception ex)
        {
            string messageString = packet.MessageText;

            // If the malformed payload correlates to a pending command (denoted by the
            // payload having an `id` property and a command with the value of that ID
            // existing in the pending command collection), resolve the command so that
            // the caller does not have to wait for the full command timeout. Note that
            // the invalid error payload is deliberately not routed to the transport
            // unhandled error pipeline.
            if (packet.TryGetCommandId(out long commandId) && pendingCommands.RemovePendingCommand(commandId, out Command? executedCommand))
            {
                executedCommand.StopTiming();
                if (executedCommand.SetException(new WebDriverBiDiSerializationException($"Error response for command {commandId} contained incorrect JSON for protocol error (response JSON: {messageString})", ex)))
                {
                    WebDriverBiDiEventSource.RaiseEvent.CommandError(this.ConnectionId, this.CurrentSessionId, commandId, executedCommand.CommandName, ErrorCode.UnsetErrorCode, "invalid error json", "Error response contained incorrect JSON for a protocol error");
                }

                return true;
            }

            await this.LogAsync($"Unexpected error parsing error JSON: {ex.Message} (JSON: {messageString})", WebDriverBiDiLogLevel.Error).ConfigureAwait(false);
            this.RecordError(UnhandledErrorKind.ProtocolError, ex, $"Invalid JSON in protocol error response: {messageString}");
            WebDriverBiDiEventSource.RaiseEvent.ProtocolError(this.ConnectionId, this.CurrentSessionId, ex.Message, TruncateMessage(messageString, 100));

            // The message was recognized as an error response, and its malformed payload has
            // been captured as a protocol error above, so the message is handled.
            return true;
        }
    }

    private async Task<bool> ProcessEventMessageAsync(IncomingMessage packet)
    {
        if (!packet.TryGetEventName(out string eventName)
            || (!this.eventMessageTypes.TryGetValue(eventName, out EventMessageRegistration? registration)
                && !this.eventMessagePrefixTypes.TryGetValue(eventName, out registration)))
        {
            // An event with no method name, or with a method name that is not registered,
            // is reported as an unknown message by the caller: the message-level
            // forward-compatibility path for events the library does not know.
            return false;
        }

        Type eventMessageType = registration.EventMessageType;
        try
        {
            JsonTypeInfo eventTypeInfo = registration.GetTypeInfo(this.options);
            if (!packet.TryDeserializeEventMessage(eventTypeInfo, out EventMessage? eventMessageData))
            {
                throw new WebDriverBiDiSerializationException($"Deserialization of event message returned null for event type {eventMessageType}");
            }

            WebDriverBiDiEventSource.RaiseEvent.EventReceived(this.ConnectionId, this.CurrentSessionId, eventName);
            if (this.IsLogLevelEnabled(WebDriverBiDiLogLevel.Debug))
            {
                await this.LogAsync($"Received event {eventName}", WebDriverBiDiLogLevel.Debug).ConfigureAwait(false);
            }

            // As for responses, extension properties inside the params object and on the event
            // envelope are exposed separately (AdditionalData and AdditionalEventProperties). The
            // envelope converter rejects a null or missing 'params', so data is non-null for every
            // event registered through RegisterEventMessage<T>. A type registered through
            // AddEventMessageType is read by the serializer's own metadata instead, which accepts
            // both; such an envelope fails here and is reported as a protocol error by the catch.
            ReceivedDataDictionary payloadExtensionData = eventMessageData.EventData is IExtensibleEventPayload extensiblePayload
                ? extensiblePayload.AdditionalData
                : ConvertPayloadExtensionData(packet.CollectPayloadExtensionData("params", this.options.GetTypeInfo(eventMessageData.EventData!.GetType())));
            await this.OnProtocolEventReceivedAsync(new EventReceivedEventArgs(eventMessageData, payloadExtensionData)).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            string messageString = packet.MessageText;
            await this.LogAsync($"Unexpected error parsing event JSON: {ex.Message} (JSON: {messageString})", WebDriverBiDiLogLevel.Error).ConfigureAwait(false);
            this.RecordError(UnhandledErrorKind.ProtocolError, ex, $"Invalid JSON in event message: {messageString}");
            WebDriverBiDiEventSource.RaiseEvent.ProtocolError(this.ConnectionId, this.CurrentSessionId, ex.Message, TruncateMessage(messageString, 100));

            // The message was recognized as a registered event; its malformed payload has
            // been captured as a protocol error above, so the message is handled and must
            // not additionally be reported as an unknown message by the caller.
            return true;
        }
    }

    private async Task ReportDiscardedCanceledCommandResponseAsync(CanceledCommandInfo canceledCommand)
    {
        long millisecondsSinceCancellation = (long)canceledCommand.TimeSinceCancellation.TotalMilliseconds;
        WebDriverBiDiEventSource.RaiseEvent.CanceledCommandResponseDiscarded(this.ConnectionId, this.CurrentSessionId, canceledCommand.CommandId, canceledCommand.CommandName, canceledCommand.Reason, millisecondsSinceCancellation);
        if (this.IsLogLevelEnabled(WebDriverBiDiLogLevel.Debug))
        {
            await this.LogAsync($"Discarding late response for command '{canceledCommand.CommandName}' (command ID: {canceledCommand.CommandId}); the command was canceled ({canceledCommand.Reason}) {millisecondsSinceCancellation} ms before this response arrived", WebDriverBiDiLogLevel.Debug).ConfigureAwait(false);
        }
    }

    private Task LogAsync(string message, WebDriverBiDiLogLevel level)
    {
        this.Log(message, level);
        return Task.CompletedTask;
    }

    private void Log(string message, WebDriverBiDiLogLevel level, Func<EventObserverErrorInfo, Task>? reporter = null, string excludedObserverId = "")
    {
        if (this.IsLogLevelEnabled(level))
        {
            this.logMessageEventSource.EnqueueNotification(this.DiagnosticEvents, new LogMessageEventArgs(message, level, LoggerComponentName), reporter, excludedObserverId);
        }
    }

    // Tells everybody but the failed handler of its failure, and records it. The reporter is for handlers that fail when
    // told, or null to use that of their event.
    private Task ReportHandlerFailureAsync(EventObserverErrorInfo errorInfo, Func<EventObserverErrorInfo, Task>? reporter)
    {
        this.TraceHandlerFailure(errorInfo);

        // Read once, so that a failure is either logged as late or recorded.
        bool isLate = this.AreErrorsReported();
        this.eventHandlerErrorOccurredEventSource.EnqueueNotification(this.DiagnosticEvents, new EventHandlerErrorOccurredEventArgs(errorInfo), reporter, errorInfo.ObserverId);
        if (isLate || this.EventHandlerExceptionBehavior == TransportErrorBehavior.Ignore)
        {
            string description = isLate ? "An event handler threw an exception after the session had ended" : "Ignored an exception from an event handler";
            this.Log($"{description} (event: {errorInfo.ObservableEventName}, observer: {errorInfo.ObserverDescription}): {errorInfo.Exception.Message}", WebDriverBiDiLogLevel.Warn, reporter, errorInfo.ObserverId);
        }

        this.RecordHandlerFailure(errorInfo, isLate);
        return Task.CompletedTask;
    }

    private Task RecordHandlerFailureAsync(EventObserverErrorInfo errorInfo)
    {
        this.TraceHandlerFailure(errorInfo);
        this.RecordHandlerFailure(errorInfo, this.AreErrorsReported());
        return Task.CompletedTask;
    }

    private void RecordHandlerFailure(EventObserverErrorInfo errorInfo, bool isLate)
    {
        if (!isLate)
        {
            this.RecordError(UnhandledErrorKind.EventHandlerException, errorInfo.Exception, this.GetEventHandlerTerminalReason(errorInfo.ObservableEventName));
        }
    }

    private void TraceHandlerFailure(EventObserverErrorInfo errorInfo)
    {
        WebDriverBiDiEventSource.RaiseEvent.EventHandlerError(this.ConnectionId, this.CurrentSessionId, errorInfo.ObservableEventName, errorInfo.Exception.Message);
    }

    // Once they have been, a failure comes too late for a disconnect to throw it.
    private bool AreErrorsReported()
    {
        lock (this.stateLock)
        {
            return this.areErrorsReported;
        }
    }

    // Records an error as its behavior says, whatever an override does.
    private void RecordError(UnhandledErrorKind errorType, Exception exception, string terminalReason)
    {
        try
        {
            this.CaptureUnhandledError(errorType, exception, terminalReason);
        }
        catch (Exception ex)
        {
            this.Log($"Unexpected exception from an override of {nameof(this.CaptureUnhandledError)}: {ex.Message}", WebDriverBiDiLogLevel.Warn);
            if (!this.UnhandledErrors.Exceptions.Contains(exception))
            {
                this.StoreError(errorType, exception, terminalReason);
            }
        }
    }

    private void StoreError(UnhandledErrorKind errorType, Exception exception, string terminalReason)
    {
        TransportErrorBehavior errorBehavior = errorType switch
        {
            UnhandledErrorKind.ProtocolError => this.ProtocolErrorBehavior,
            UnhandledErrorKind.UnknownMessage => this.UnknownMessageBehavior,
            UnhandledErrorKind.UnexpectedError => this.UnexpectedErrorBehavior,
            _ => this.EventHandlerExceptionBehavior,
        };
        bool isLate;
        lock (this.stateLock)
        {
            isLate = this.areErrorsReported;
            if (!isLate)
            {
                // Does nothing for an error that is ignored.
                this.UnhandledErrors.AddUnhandledError(errorType, exception);
                this.TerminationReason = errorBehavior == TransportErrorBehavior.Terminate ? terminalReason : this.TerminationReason;
            }
        }

        if (isLate)
        {
            this.Log($"An error ({errorType}) arose after the session had ended: {exception.Message}", WebDriverBiDiLogLevel.Warn);
        }
        else if (errorBehavior == TransportErrorBehavior.Ignore && errorType != UnhandledErrorKind.EventHandlerException)
        {
            // The failure of an event handler is logged where it is reported, which knows whose it was.
            this.Log($"Ignored an error ({errorType}): {exception.Message}", WebDriverBiDiLogLevel.Warn);
        }
    }

    private Exception CreateTerminationException(IList<Exception> exceptions, TransportErrorBehavior errorBehavior = TransportErrorBehavior.Terminate)
    {
        string message = $"Unhandled exception during transport operations. Transport was terminated with the following reason: {this.TerminationReason}";
        if (errorBehavior != TransportErrorBehavior.Collect && exceptions.Count == 1)
        {
            return new WebDriverBiDiException(message, exceptions[0]);
        }

        return new AggregateException(message, exceptions);
    }

    private string GetEventHandlerTerminalReason(string observableEventName)
    {
        if (observableEventName == this.OnUnexpectedErrorReceived.EventName)
        {
            return "Unhandled exception in user event handler for error event";
        }

        if (observableEventName == this.OnUnknownMessageReceived.EventName)
        {
            return "Unhandled exception in user event handler for unknown message event";
        }

        return $"Unhandled exception in user event handler for event name {observableEventName}";
    }

    private ObservableEventSource<T> CreateEventSource<T>(string eventName)
        where T : WebDriverBiDiEventArgs
    {
        ObservableEventSource<T> eventSource = new(eventName);
        eventSource.SetObserverErrorReporter(this.ReportEventObserverErrorAsync);
        return eventSource;
    }

    /// <summary>
    /// A disconnect or a disposal that waits for the session to end.
    /// </summary>
    private sealed class EndRequest
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="EndRequest"/> class.
        /// </summary>
        /// <param name="isErrorThrown"><see langword="true"/> for a disconnect, which throws the errors of the session; <see langword="false"/> for a disposal, for which they are logged.</param>
        public EndRequest(bool isErrorThrown)
        {
            this.IsErrorThrown = isErrorThrown;
        }

        /// <summary>
        /// Gets a value indicating whether the caller throws the errors of the session.
        /// </summary>
        public bool IsErrorThrown { get; }

        /// <summary>
        /// Gets or sets the exception that the caller must throw, if any. Set under the state lock, before the wait ends.
        /// </summary>
        public Exception? Error { get; set; }
    }

    /// <summary>
    /// An attempt to connect. Its settable properties are guarded by the state lock.
    /// </summary>
    private sealed class ConnectAttempt
    {
        /// <summary>
        /// Gets the source canceled by a disconnect or a disposal. Never disposed, as the attempt can end while it is being
        /// canceled. It holds no timer or wait handle.
        /// </summary>
        public CancellationTokenSource EndRequestedTokenSource { get; } = new();

        /// <summary>
        /// Gets or sets whether a disconnect or a disposal was the first to end the attempt, if either did.
        /// </summary>
        public TransportDisconnectReason? EndReason { get; set; }

        /// <summary>
        /// Gets or sets the loss of the connection, if it was reported during the attempt.
        /// </summary>
        public ConnectionLoss? Loss { get; set; }
    }

    /// <summary>
    /// Describes the loss of a connection.
    /// </summary>
    private sealed class ConnectionLoss
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ConnectionLoss"/> class.
        /// </summary>
        /// <param name="reason">The reason to give for the end of the session in its diagnostic events.</param>
        /// <param name="exception">The exception that describes the loss.</param>
        /// <param name="logMessage">The message to log.</param>
        /// <param name="logLevel">The level at which to log it.</param>
        public ConnectionLoss(string reason, WebDriverBiDiConnectionException exception, string logMessage, WebDriverBiDiLogLevel logLevel)
        {
            this.Reason = reason;
            this.Exception = exception;
            this.LogMessage = logMessage;
            this.LogLevel = logLevel;
        }

        /// <summary>
        /// Gets the reason to give for the end of the session in its diagnostic events.
        /// </summary>
        public string Reason { get; }

        /// <summary>
        /// Gets the exception that describes the loss.
        /// </summary>
        public WebDriverBiDiConnectionException Exception { get; }

        /// <summary>
        /// Gets the message to log.
        /// </summary>
        public string LogMessage { get; }

        /// <summary>
        /// Gets the level at which to log the message.
        /// </summary>
        public WebDriverBiDiLogLevel LogLevel { get; }
    }

    /// <summary>
    /// The state of the transport's session: the queue of messages received on its connection,
    /// its pending commands, and its message statistics.
    /// </summary>
    /// <remarks>
    /// Each connect attempt installs a new one rather than resetting shared state.
    /// </remarks>
    private sealed class TransportSession
    {
        private readonly Channel<IncomingMessage> messageChannel;
        private readonly Queue<IncomingMessage> queuedMessages = new();

        // Held while a message is taken from the queue and parsed, and while the queued messages are parsed, so that no
        // message is parsed twice at once. It is taken before queueLock.
        private readonly object processingLock = new();

        // Held only to change or copy the queue. The receive loop waits for it, so nothing is parsed under it.
        private readonly object queueLock = new();
        private readonly TaskCompletionSource<int> processedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<int> announcedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private long? processingReplyCommandId;

        // Both are guarded by queueLock.
        private bool isMessageProcessingInProgress = false;
        private bool isMessageQueueClosed = false;
        private long commandMessagesSent = 0;
        private long commandResponseMessagesReceived = 0;
        private long eventMessagesReceived = 0;
        private long errorMessagesReceived = 0;

        /// <summary>
        /// Initializes a new instance of the <see cref="TransportSession"/> class.
        /// </summary>
        /// <param name="maxTrackedCanceledCommands">
        /// The number of most recent cancellations within which the session's pending commands remember a
        /// canceled command.
        /// </param>
        public TransportSession(uint maxTrackedCanceledCommands)
        {
            this.PendingCommands = new PendingCommandCollection(maxTrackedCanceledCommands);

            // We are using an unbounded channel by design. This decision was
            // carefully considered, as the rate of incoming messages is unlikely
            // to cause memory issues by exceeding the rate of processing. Should
            // real-world usage indicate otherwise, we will update this behavior
            // with a bounded channel, and add monitoring of the queue depth to
            // the transport events.
            //
            // The messages are also kept in queuedMessages, because a channel cannot be read without emptying it.
            this.messageChannel = Channel.CreateUnbounded<IncomingMessage>(new UnboundedChannelOptions()
            {
                SingleReader = false,
                SingleWriter = true,
            });
        }

        /// <summary>
        /// Gets the unique ID of this session.
        /// </summary>
        public string Id { get; } = Guid.NewGuid().ToString();

        /// <summary>
        /// Gets the ID of the command that the message being processed answers, or <see langword="null"/> if it is not a reply.
        /// For use by the processing of that message.
        /// </summary>
        public long? ProcessingReplyCommandId => this.processingReplyCommandId;

        /// <summary>
        /// Gets a task that completes when the start of the session has been announced, which comes before its end is.
        /// </summary>
        public Task AnnouncedTask => this.announcedSource.Task;

        /// <summary>
        /// Gets the pending commands of this session.
        /// </summary>
        public PendingCommandCollection PendingCommands { get; }

        /// <summary>
        /// Gets the number of messages queued on this session that have not yet been dequeued.
        /// </summary>
        /// <remarks>
        /// This counter is used solely for observability, through
        /// <see cref="IncomingQueueDepth"/>; it does not affect correctness.
        /// </remarks>
        public int QueuedMessageCount
        {
            get
            {
                lock (this.queueLock)
                {
                    return this.queuedMessages.Count;
                }
            }
        }

        /// <summary>
        /// Gets the task processing this session's message queue, which is a completed task until the processing starts.
        /// </summary>
        public Task MessageQueueProcessingTask { get; private set; } = Task.CompletedTask;

        /// <summary>
        /// Gets the ID of the command that a message answers.
        /// </summary>
        /// <param name="message">The message.</param>
        /// <returns>The ID, or <see langword="null"/> if the message is not a reply or cannot be parsed.</returns>
        public static long? GetReplyCommandId(IncomingMessage message)
        {
            try
            {
                // The parsed document is kept by the message, so processing it does not parse it again.
                message.Parse();
            }
            catch (Exception)
            {
                // Processing the message parses it again, and reports the failure.
                return null;
            }

            bool isReply = message.MessageKind is IncomingMessageKind.CommandResponse or IncomingMessageKind.ErrorResponse;
            return isReply && message.TryGetCommandId(out long commandId) ? commandId : null;
        }

        /// <summary>
        /// Starts processing the queued messages on the thread pool.
        /// </summary>
        /// <param name="processor">Processes the messages.</param>
        public void StartMessageQueueProcessing(Func<Task> processor)
        {
            this.MessageQueueProcessingTask = Task.Run(processor, CancellationToken.None);
        }

        /// <summary>
        /// Completes <see cref="AnnouncedTask"/>.
        /// </summary>
        public void SetAnnounced()
        {
            this.announcedSource.TrySetResult(0);
        }

        /// <summary>
        /// Queues a message received on this session's connection.
        /// </summary>
        /// <param name="message">The message to queue.</param>
        /// <returns>
        /// <see langword="true"/> if the message was queued; <see langword="false"/> if the queue has been
        /// closed, in which case the caller still owns the message and must dispose of it.
        /// </returns>
        public bool TryEnqueueMessage(IncomingMessage message)
        {
            lock (this.queueLock)
            {
                if (!this.messageChannel.Writer.TryWrite(message))
                {
                    return false;
                }

                this.queuedMessages.Enqueue(message);
                return true;
            }
        }

        /// <summary>
        /// Dequeues the next message queued on this session for the processing loop, if one is available now,
        /// recording the command it replies to so that a connection loss does not fail that command.
        /// </summary>
        /// <param name="message">When this method returns <see langword="true"/>, the message dequeued.</param>
        /// <returns><see langword="true"/> if a message was dequeued; otherwise, <see langword="false"/>.</returns>
        public bool TryDequeueMessageForProcessing([NotNullWhen(true)] out IncomingMessage? message)
        {
            lock (this.processingLock)
            {
                lock (this.queueLock)
                {
                    this.isMessageProcessingInProgress = this.TryDequeueMessage(out message);
                    if (this.isMessageQueueClosed && !this.isMessageProcessingInProgress)
                    {
                        this.processedSource.TrySetResult(0);
                    }
                }

                this.processingReplyCommandId = message is null ? null : GetReplyCommandId(message);
            }

            return message is not null;
        }

        /// <summary>
        /// Gets the IDs of the commands whose replies have been received but not yet processed. The messages
        /// stay queued, in order.
        /// </summary>
        /// <param name="isTimeoutElapsed">Whether to end the search early, asked before each message.</param>
        /// <returns>The command IDs found.</returns>
        public HashSet<long> GetUnprocessedReplyCommandIds(Func<bool> isTimeoutElapsed)
        {
            HashSet<long> commandIds = [];
            if (this.PendingCommands.PendingCommandCount == 0)
            {
                return commandIds;
            }

            lock (this.processingLock)
            {
                if (this.processingReplyCommandId is long processingCommandId)
                {
                    commandIds.Add(processingCommandId);
                }

                IncomingMessage[] messages;
                lock (this.queueLock)
                {
                    messages = [.. this.queuedMessages];
                }

                foreach (IncomingMessage message in messages)
                {
                    if (isTimeoutElapsed())
                    {
                        break;
                    }

                    if (GetReplyCommandId(message) is long queuedCommandId)
                    {
                        commandIds.Add(queuedCommandId);
                    }
                }
            }

            return commandIds;
        }

        /// <summary>
        /// Waits until a message can be dequeued from this session, or the queue has been closed and
        /// emptied.
        /// </summary>
        /// <returns>
        /// A task whose result is <see langword="true"/> when a message can be dequeued, and
        /// <see langword="false"/> when no more messages will ever be available.
        /// </returns>
        public ValueTask<bool> WaitToDequeueMessageAsync()
        {
            return this.messageChannel.Reader.WaitToReadAsync();
        }

        /// <summary>
        /// Closes the queue, so that no more messages can be added to it. Those in it can still be processed.
        /// </summary>
        /// <returns>A task that completes when every message that was added has been processed.</returns>
        public Task CloseMessageQueue()
        {
            lock (this.queueLock)
            {
                this.messageChannel.Writer.TryComplete();
                this.isMessageQueueClosed = true;
                return this.isMessageProcessingInProgress || this.queuedMessages.Count > 0 ? this.processedSource.Task : Task.CompletedTask;
            }
        }

        /// <summary>
        /// Gives up the processing of the messages that have not been processed, if there are any.
        /// </summary>
        /// <param name="messageEventsLifetime">The lifetime of the events that the messages raise.</param>
        /// <returns>The messages that were waiting in the queue, which the caller must dispose.</returns>
        public List<IncomingMessage> GiveUpProcessing(EventLifetime messageEventsLifetime)
        {
            lock (this.queueLock)
            {
                if (this.isMessageProcessingInProgress || this.queuedMessages.Count > 0)
                {
                    messageEventsLifetime.StopDispatch();
                }

                return this.TakeQueuedMessages();
            }
        }

        /// <summary>
        /// Closes the queue and takes every message waiting in it.
        /// </summary>
        /// <returns>The messages, which the caller must dispose.</returns>
        public List<IncomingMessage> TakeQueuedMessages()
        {
            List<IncomingMessage> messages = [];
            this.messageChannel.Writer.TryComplete();
            while (this.TryDequeueMessage(out IncomingMessage? message))
            {
                messages.Add(message);
            }

            return messages;
        }

        /// <summary>
        /// Increments the count of commands sent in this session.
        /// </summary>
        public void IncrementCommandSentCount()
        {
            Interlocked.Increment(ref this.commandMessagesSent);
        }

        /// <summary>
        /// Increments the count of messages received on this session's connection, by its kind.
        /// </summary>
        /// <param name="messageKind">The kind of the message received.</param>
        /// <remarks>
        /// Only command responses, error responses, and events are counted; the statistics have no
        /// count for other kinds of message.
        /// </remarks>
        public void IncrementMessageReceivedCount(IncomingMessageKind messageKind)
        {
            switch (messageKind)
            {
                case IncomingMessageKind.CommandResponse:
                    Interlocked.Increment(ref this.commandResponseMessagesReceived);
                    break;
                case IncomingMessageKind.ErrorResponse:
                    Interlocked.Increment(ref this.errorMessagesReceived);
                    break;
                case IncomingMessageKind.Event:
                    Interlocked.Increment(ref this.eventMessagesReceived);
                    break;
            }
        }

        /// <summary>
        /// Raises the <c>MessageStatistics</c> event with this session's counts.
        /// </summary>
        /// <param name="connectionId">The identifier of the connection this session runs on.</param>
        public void RaiseMessageStatisticsEvent(string connectionId)
        {
            WebDriverBiDiEventSource.RaiseEvent.MessageStatistics(connectionId, this.Id, Interlocked.Read(ref this.commandMessagesSent), Interlocked.Read(ref this.commandResponseMessagesReceived), Interlocked.Read(ref this.eventMessagesReceived), Interlocked.Read(ref this.errorMessagesReceived));
        }

        private bool TryDequeueMessage([NotNullWhen(true)] out IncomingMessage? message)
        {
            lock (this.queueLock)
            {
                if (!this.messageChannel.Reader.TryRead(out message))
                {
                    return false;
                }

                this.queuedMessages.Dequeue();
                return true;
            }
        }
    }
}
