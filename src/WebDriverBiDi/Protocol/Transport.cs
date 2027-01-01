// <copyright file="Transport.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Protocol;

using System.Buffers;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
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
/// This class is thread-safe. <see cref="SendCommandAsync"/> may be called concurrently from multiple threads. Connection lifecycle operations
/// (<see cref="ConnectAsync"/>, <see cref="DisconnectAsync(CancellationToken)"/>) are serialized via an internal semaphore.
/// Both <see cref="DisconnectAsync(CancellationToken)"/> and <see cref="SendCommandAsync"/> check
/// the connected state before taking the semaphore (and again after acquiring it). This prevents a
/// deadlock when a disconnect is triggered while another caller already holds the lock, and lets a
/// command sent from a synchronous event handler while
/// <see cref="DisconnectAsync(CancellationToken)"/> is in progress fail immediately with
/// <see cref="WebDriverBiDiConnectionException"/> rather than blocking on the semaphore for the
/// duration of the shutdown wait. Event observers may be added or removed concurrently with message
/// processing.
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
    private const string ConnectionLostEventName = "transport.connectionLost";

    // Shared by the log events of the connection, the transport and the driver.
    private const string LogMessageEventNameSuffix = ".logMessage";

    private const string NormalShutdownReason = "Normal shutdown";

    private readonly ObservableEventSource<EventReceivedEventArgs> eventReceivedEventSource;
    private readonly ObservableEventSource<ErrorReceivedEventArgs> unexpectedErrorReceivedEventSource;
    private readonly ObservableEventSource<UnknownMessageReceivedEventArgs> unknownMessageReceivedEventSource;
    private readonly ObservableEventSource<EventHandlerErrorOccurredEventArgs> eventHandlerErrorOccurredEventSource;
    private readonly ObservableEventSource<LogMessageEventArgs> logMessageEventSource;
    private readonly ObservableEventSource<ConnectionLostEventArgs> connectionLostEventSource;

    private readonly ConcurrentDictionary<string, EventMessageRegistration> eventMessageTypes = [];
    private readonly EventNamePrefixMap<EventMessageRegistration> eventMessagePrefixTypes = new();
    private readonly ConcurrentDictionary<Type, JsonTypeInfo> responseTypeInfoCache = [];
    private readonly SemaphoreSlim connectDisconnectSemaphore = new(1, 1);

    // The registered resolvers, in order. Added to only while disconnected, under the connection state lock, and
    // read only by a connect attempt that has published Connecting, so the two never overlap.
    private readonly List<IJsonTypeInfoResolver> typeInfoResolvers = [];

    // Guards each state publication against the decision that depends on it: Connecting against work
    // legal only while disconnected (TryExecuteWhileDisconnected), and Connected against a loss
    // reported mid-attempt (ConnectAsync, HandleConnectionDisconnectionAsync). It is deliberately an
    // instance lock: the state it protects is per-transport, and the action passed to
    // TryExecuteWhileDisconnected runs while the lock is held, so a process-wide lock would let
    // one transport's registration block every other transport in the process. Nothing awaits or
    // blocks while holding it.
    private readonly object connectionStateLock = new();

    // Serializes attributing an error to a session with replacing the session, so that an error is
    // collected by the session it arose in, or discarded because that session has ended, but never
    // collected by a session it does not belong to. See CaptureSessionErrorAsync.
    private readonly object sessionErrorLock = new();

    // Guards isSendInProgress and each session's DisconnectRequestCount, which let a disconnect interrupt a send. A send
    // holds the connection lock while the connection writes the message, which has no bound of its own, so
    // a disconnect that only waited for the lock could not end a send the remote end has stopped reading.
    private readonly object sendInterruptionLock = new();

    // The session the current asynchronous flow works for. The session's reader sets it, as does raising a log
    // message, and it flows to the handlers they run, and to the reporting of those handlers' faults, however late.
    // Each operation on this transport clears it, because the operation works for the session it acts on,
    // whichever session's handler called it. It is an instance member, so another transport's reader sets nothing here.
    private readonly AsyncLocal<SessionFlow?> sessionFlow = new();

    private readonly EventObserver<ConnectionDataReceivedEventArgs> connectionDataReceivedObserver;
    private readonly EventObserver<ConnectionErrorEventArgs> connectionErrorObserver;
    private readonly EventObserver<ConnectionDisconnectedEventArgs> connectionRemoteDisconnectObserver;
    private readonly EventObserver<LogMessageEventArgs> connectionLogMessageObserver;

    // Canceled when disposal begins. Separate from disconnectRequestedTokenSource so that what ended an attempt is never in doubt,
    // and never disposed for the same reasons.
    private readonly CancellationTokenSource disposalStartedTokenSource = new();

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

    private TransportSession session;

    // Guarded by sendInterruptionLock.
    private bool isSendInProgress = false;

    private long nextCommandId = 0;
    private string terminationReason = NormalShutdownReason;

    // TaskCompletionSource used as a signal that DisconnectAsync owns the attempt
    // at shutdown of the Transport. This field is refreshed in ConnectAsync when
    // a new session is created. Used so that a terminated Connection does not
    // enter a circular lock.
    private TaskCompletionSource<int> disconnectOwnedSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // Records a connection loss reported while a connect attempt is still in flight, which
    // HandleConnectionDisconnectionAsync cannot act on because there is not yet a session to tear
    // down. ConnectAsync reads and clears it, and fails the attempt rather than publishing the
    // Connected state over a connection that is already gone. The exception the connection reported
    // is kept rather than a flag, so the failure names the cause. Both the write and the read happen
    // under connectionStateLock with the state test each depends on, so a loss can never be recorded
    // against an attempt that has already published Connected and then go unread.
    private WebDriverBiDiConnectionException? connectionLostWhileConnecting;

    // Canceled, and replaced, by each requested disconnect. A connect attempt observes the source that was here
    // when it began, so a disconnect ends every attempt that preceded it and none that follows. Never disposed:
    // an attempt may still be reading its token, and the source holds no timer or wait handle.
    private CancellationTokenSource disconnectRequestedTokenSource = new();

    // Note: Interlocked operations provide necessary memory barriers; volatile keyword not required.
    // Backing store for the State property; holds a TransportState value. Zero is
    // TransportState.Disconnected, matching the field's default.
    private int transportStateValue = (int)TransportState.Disconnected;
    private int isDisposedFlag = 0;
    private long disposalTimestamp = ElapsedTimeUtilities.TimestampNotSet;
    private Task<bool>? disposalLockWait;

    private TimeSpan shutdownTimeout = TimeSpan.FromSeconds(10);
    private TimeSpan connectionLockTimeout = TimeSpan.FromSeconds(60);
    private uint maxTrackedCanceledCommands = PendingCommandCollection.DefaultMaxTrackedCanceledCommands;

    // Message/event sent/received statistics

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
        this.session = new TransportSession(this.maxTrackedCanceledCommands, Task.CompletedTask);

        // Cache the JsonTypeInfo for JSON serialized or deserialized classes for perf reasons.
        this.commandJsonTypeInfo = (JsonTypeInfo<Command>)this.options.GetTypeInfo(typeof(Command));
        this.errorResponseJsonTypeInfo = (JsonTypeInfo<ErrorResponseMessage>)this.options.GetTypeInfo(typeof(ErrorResponseMessage));

        this.eventReceivedEventSource = this.CreateEventSource<EventReceivedEventArgs>(EventReceivedEventName);
        this.unexpectedErrorReceivedEventSource = this.CreateEventSource<ErrorReceivedEventArgs>(UnexpectedErrorReceivedEventName);
        this.unknownMessageReceivedEventSource = this.CreateEventSource<UnknownMessageReceivedEventArgs>(UnknownMessageReceivedEventName);
        this.eventHandlerErrorOccurredEventSource = this.CreateEventSource<EventHandlerErrorOccurredEventArgs>(EventHandlerErrorOccurredEventName);
        this.logMessageEventSource = this.CreateEventSource<LogMessageEventArgs>(LogMessageEventName);
        this.connectionLostEventSource = this.CreateEventSource<ConnectionLostEventArgs>(ConnectionLostEventName);

        // Route failures of observers of the connection's own events through this transport's
        // unhandled-error pipeline, so that a fault in a user's asynchronously-run observer of
        // (for example) Connection.OnLogMessage is governed by EventHandlerExceptionBehavior
        // exactly like a fault in an observer of a transport or module event, rather than being
        // observed and then discarded. This applies to observers the connection already carries,
        // because the reporter is read when a fault is reported, not when an observer is added.
        connection.SetObserverErrorReporter(this.ReportEventObserverErrorAsync);

        this.connectionDataReceivedObserver = connection.OnDataReceived.AddObserver(this.OnConnectionDataReceivedAsync);
        this.connectionErrorObserver = connection.OnConnectionError.AddObserver(this.OnConnectionErrorAsync);
        this.connectionRemoteDisconnectObserver = connection.OnRemoteDisconnected.AddObserver(this.OnConnectionRemotelyDisconnectedAsync);
        this.connectionLogMessageObserver = connection.OnLogMessage.AddObserver(this.OnConnectionLogMessageAsync);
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
    public ObservableEvent<LogMessageEventArgs> OnLogMessage => this.logMessageEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies when an established connection ends without the client stopping
    /// it: the remote end closed it, as when the browser exits, or it failed.
    /// </summary>
    /// <remarks>
    /// It is raised by the loop that dispatches the session's messages, after every message received before the
    /// loss, once the transport has torn the session down: its state is <see cref="TransportState.Disconnected"/>
    /// and commands with no reply have failed. Like any observer run on that loop, an observer can stop the
    /// transport, but connecting it again waits for the loop to finish, at most <see cref="ShutdownTimeout"/>, so
    /// reconnect from outside the observer, or from one added with
    /// <see cref="ObservableEventHandlerOptions.RunHandlerAsynchronously"/>. It is not raised when the client stops
    /// the transport, nor for a connection lost while it is being established, which fails the start instead.
    /// </remarks>
    public ObservableEvent<ConnectionLostEventArgs> OnConnectionLost => this.connectionLostEventSource.Event;

    /// <summary>
    /// Gets or sets a value indicating how this <see cref="Transport"/> should behave when an
    /// observer of an observable event throws, or the task it returns faults.
    /// Defaults to <see cref="TransportErrorBehavior.Ignore"/>, in which case the error is neither
    /// collected nor thrown from a later call; it is still raised on <see cref="OnEventHandlerErrorOccurred"/>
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
    /// collected nor thrown from a later call; it is still written to <see cref="OnLogMessage"/> at
    /// <see cref="WebDriverBiDiLogLevel.Error"/> and, for a payload that cannot be deserialized, raised as the
    /// <c>ProtocolError</c> event of <see cref="WebDriverBiDiEventSource"/> as well. A fault of the
    /// message-processing loop itself raises that EventSource event and is not logged. No observable event is
    /// raised for any of them.
    /// </summary>
    public TransportErrorBehavior ProtocolErrorBehavior { get => this.UnhandledErrors.ProtocolErrorBehavior; set => this.UnhandledErrors.ProtocolErrorBehavior = value; }

    /// <summary>
    /// Gets or sets a value indicating how this <see cref="Transport"/> should behave when an
    /// unknown message is encountered: a message that cannot be parsed as JSON, or one that is not a
    /// command response, an error response, or an event registered with this transport, such as a
    /// response for a command ID that was never issued or an event whose name is not registered.
    /// Defaults to <see cref="TransportErrorBehavior.Ignore"/>, in which case the error is neither
    /// collected nor thrown from a later call; it is still raised on <see cref="OnUnknownMessageReceived"/>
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
    /// collected nor thrown from a later call; it is still raised on <see cref="OnUnexpectedErrorReceived"/>.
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
    /// By default this is the same setting as <see cref="Protocol.Connection.LogLevel"/> on the connection
    /// this transport wraps, which holds it for the whole pipeline; setting it here sets it for the
    /// connection's messages as well as this transport's own. Raise it to
    /// <see cref="WebDriverBiDiLogLevel.Debug"/> for per-command messages, or to
    /// <see cref="WebDriverBiDiLogLevel.Trace"/> to also see the raw protocol traffic the connection logs.
    /// </para>
    /// <para>
    /// A derived transport may override this to keep a level of its own rather than share the
    /// connection's. Note what that decouples: <see cref="IsLogLevelEnabled"/> and this transport's
    /// <c>LogAsync</c> read this property, and so does the driver through
    /// <see cref="BiDiDriver.TransportConfiguration"/>, so all three
    /// follow the override; the connection keeps filtering its own messages — the <c>SEND</c> and
    /// <c>RECV</c> traffic among them — by <see cref="Protocol.Connection.LogLevel"/>. An override whose
    /// setter also assigns <see cref="Protocol.Connection.LogLevel"/> keeps the whole pipeline together.
    /// </para>
    /// </remarks>
    public virtual WebDriverBiDiLogLevel LogLevel { get => this.Connection.LogLevel; set => this.Connection.LogLevel = value; }

    /// <summary>
    /// Gets or sets the timeout to wait for message processing to complete during shutdown.
    /// If message processing does not complete within this timeout, the shutdown stops waiting and
    /// proceeds, and any pending commands are canceled. The default is 10 seconds.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This timeout applies to waiting for the incoming message queue to empty, to waiting for
    /// the messages in the queue to be processed, and, during disposal, to waiting for an
    /// in-flight connect attempt to complete before the transport's resources are released.
    /// </para>
    /// <para>
    /// Abandoning the wait does not stop the reader. Messages already delivered to the queue go on
    /// being processed in the background, and their handlers go on running; what this timeout bounds is
    /// how long the shutdown waits for them, not whether they run. A subsequent <see cref="ConnectAsync"/>
    /// waits for that processing to finish, bounded by this same timeout, before opening a new
    /// connection. It also waits, bounded in the same way, for an earlier disconnect that is still stopping
    /// the previous connection. With <see cref="Timeout.InfiniteTimeSpan"/>, a custom connection whose stop
    /// never finishes therefore holds up the reconnect until the connect is canceled.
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
    /// Gets or sets the timeout to wait for exclusive access to this transport's connection while
    /// another operation holds it. The default is 60 seconds.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="ConnectAsync"/>, <see cref="DisconnectAsync(CancellationToken)"/> and
    /// <see cref="SendCommandAsync"/> each take exclusive access for the duration of their work, so one of them waits while another is in
    /// progress. Bounding that wait keeps an operation issued from code this transport itself
    /// invoked while holding the access — a synchronous observer of <see cref="OnLogMessage"/> that
    /// sends a command, for example — from waiting on an operation that is itself waiting on the
    /// observer to return. Such an operation fails with <see cref="WebDriverBiDiTimeoutException"/>
    /// instead of never completing. An observer that needs to drive the transport should be
    /// registered with <see cref="ObservableEventHandlerOptions.RunHandlerAsynchronously"/> so that
    /// it does not hold up the operation it was dispatched from.
    /// </para>
    /// <para>
    /// The default is deliberately longer than the longest legitimate hold, so that lowering it is
    /// a deliberate choice rather than a trap. A disconnect that exhausts every wait it is allowed
    /// holds the access for the connection's close handshake and for its receive-loop wait (each
    /// bounded by <see cref="Connection.ShutdownTimeout"/>), and then for the message-queue drain
    /// (bounded by <see cref="ShutdownTimeout"/>), which is about 30 seconds at the default
    /// settings. A value shorter than the longest hold a session can legitimately take will fail
    /// operations that would otherwise have succeeded. <see cref="TimeSpan.Zero"/> never waits, and
    /// <see cref="Timeout.InfiniteTimeSpan"/> restores an unbounded wait.
    /// </para>
    /// <para>
    /// Disposal takes the access too, so that an operation holding it -- a connect attempt, a
    /// disconnect, or the teardown after a connection loss -- is not torn down from under itself. That
    /// wait is bounded by <see cref="ShutdownTimeout"/> and by this timeout alike; whichever elapses first
    /// ends it, a warning is raised on <see cref="OnLogMessage"/>, and disposal proceeds.
    /// </para>
    /// <para>
    /// Handling a lost connection waits for the access too, on the connection's receive loop. A wait
    /// abandoned there leaves the session standing rather than tearing it down without the access:
    /// the transport stays <see cref="TransportState.Connected"/>, its pending commands end at their
    /// own timeouts, and a <see cref="WebDriverBiDiLogLevel.Warn"/> message naming the cause is
    /// raised on <see cref="OnLogMessage"/>.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when the value is negative (other than <see cref="Timeout.InfiniteTimeSpan"/>) or exceeds
    /// the maximum timer duration supported by the runtime.
    /// </exception>
    public TimeSpan ConnectionLockTimeout
    {
        get
        {
            return this.connectionLockTimeout;
        }

        set
        {
            if (!TimeoutUtilities.IsValidTimeout(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value), TimeoutUtilities.GetInvalidTimeoutMessage("Connection lock timeout"));
            }

            this.connectionLockTimeout = value;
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
    /// Canceled commands are remembered per session, so the value takes effect for the session started by
    /// the next <see cref="ConnectAsync"/>, and does not change the session in progress.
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
    /// The value reflects the queue for the <em>current</em> connection. Each call to
    /// <see cref="ConnectAsync"/> installs a fresh queue whose depth begins at zero, and every
    /// message is counted against the queue it was written to for as long as that queue is being
    /// drained. A reconnect that gives up waiting for the previous connection's reader therefore
    /// reports only the current connection's backlog, even while the previous reader is still
    /// draining what remains of its own queue. Reading this property before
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
    public virtual int IncomingQueueDepth => this.session.QueuedMessageCount;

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
    public virtual int PendingCommandCount => this.PendingCommands.PendingCommandCount;

    /// <summary>
    /// Gets a value indicating the lifecycle state of this transport with respect to its connection
    /// to a remote end. The returned value is a snapshot and may be stale by the time the caller
    /// observes it.
    /// </summary>
    /// <remarks>
    /// The transport leaves <see cref="TransportState.Connected"/>, on a disconnect or a connection loss, by a
    /// compare-and-swap, because a disposal that gave up waiting for the connection lock does so without holding
    /// it. Every other transition is made while holding that lock, so the setter is an unconditional atomic publish.
    /// </remarks>
    public TransportState State
    {
        get => (TransportState)Interlocked.CompareExchange(ref this.transportStateValue, 0, 0);
        private set => Interlocked.Exchange(ref this.transportStateValue, (int)value);
    }

    /// <summary>
    /// Gets a value indicating whether this transport is disposed.
    /// </summary>
    internal bool IsDisposed => Interlocked.CompareExchange(ref this.isDisposedFlag, 0, 0) == 1;

    /// <summary>
    /// Gets the identifier of the connection, for the diagnostic events raised by this transport.
    /// </summary>
    internal string ConnectionId => this.Connection.Id;

    /// <summary>
    /// Gets the identifier of the session a diagnostic event belongs to: the one the calling flow works for, or
    /// the transport's current session.
    /// </summary>
    internal string CurrentSessionId => this.sessionFlow.Value?.SessionId ?? this.session.Id;

    /// <summary>
    /// Gets the identifier of the transport's session, for the diagnostic events of an operation on it. Unlike
    /// <see cref="CurrentSessionId"/>, this is not affected by the operation being called from a handler that a
    /// previous session's reader started.
    /// </summary>
    internal string ActiveSessionId => this.session.Id;

    /// <summary>
    /// Gets or sets the <see cref="TimeProvider"/> whose clock measures this transport's
    /// timeouts, and the command timeouts of a <see cref="BiDiDriver"/> that uses it. Defaults to
    /// <see cref="TimeProvider.System"/>. A derived type may substitute another, for example to drive the
    /// waits with virtual time in a test. The <see cref="Connection"/> measures its own timeouts with its
    /// own provider.
    /// </summary>
    protected internal TimeProvider TimeProvider { get; set; } = TimeProvider.System;

    /// <summary>
    /// Gets the collection of pending commands of the current session: commands that have been sent and
    /// have not yet received a response. This collection is thread-safe.
    /// </summary>
    /// <remarks>
    /// Each session has its own collection, created by <see cref="ConnectAsync"/> with the capacity set by
    /// <see cref="MaxTrackedCanceledCommands"/>, so the collection returned here changes when the transport
    /// reconnects.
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
    /// A disconnect removes the errors it throws, a disposal removes those it logs, and a connect clears the
    /// collection. To keep a record of every error, override <see cref="CaptureUnhandledError"/>.
    /// </remarks>
    protected UnhandledErrorCollection UnhandledErrors { get; } = new();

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
    /// Thrown when the transport is already connected to a remote end, when the <see cref="Connection"/>
    /// refuses to open, or when the connection is lost while the session is being established. The last
    /// case carries the loss the connection reported as its inner exception; the transport is left
    /// disconnected, so a further attempt may be made.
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
    /// Thrown when the transport is disposed, including when disposal begins while this attempt is waiting for
    /// the connection lock or is connecting; the attempt then fails rather than connecting a transport that is
    /// being disposed.
    /// </exception>
    /// <remarks>
    /// <para>
    /// Connecting starts a new session and clears the errors the previous session accumulated under
    /// <see cref="TransportErrorBehavior.Collect"/>. Those errors are thrown only by
    /// <see cref="DisconnectAsync(CancellationToken)"/>. After a remote disconnect the transport is already in the
    /// <see cref="TransportState.Disconnected"/> state, so this method proceeds; to observe the errors
    /// collected by the session that was lost, call <see cref="DisconnectAsync(CancellationToken)"/>, which throws them,
    /// before reconnecting. Reconnecting directly discards them.
    /// </para>
    /// <para>
    /// A <see cref="Connection"/> that is already open is adopted rather than opened again, so a caller
    /// who opened the connection themselves before handing it to this transport may start a session over
    /// it. Because nothing is opened in that case, <paramref name="connectionString"/> cannot select a
    /// different remote end, and one that names a different remote end is rejected rather than silently
    /// ignored: pass the value the connection was opened with, or stop the connection first and let this
    /// method open it. The two values are compared exactly, so a string that names the same remote end
    /// in a different form (a different case, or a trailing slash) is treated as a different one. A
    /// connection that is not open is unaffected by any of this, including one being reopened to a
    /// different remote end after <see cref="DisconnectAsync(CancellationToken)"/>.
    /// </para>
    /// </remarks>
    public virtual async Task ConnectAsync(string connectionString, CancellationToken cancellationToken = default)
    {
        this.ThrowIfDisposed();
        CancellationToken disconnectRequestedToken = Volatile.Read(ref this.disconnectRequestedTokenSource).Token;
        using CancellationTokenSource attemptTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, disconnectRequestedToken, this.disposalStartedTokenSource.Token);
        try
        {
            await this.EstablishSessionAsync(connectionString, disconnectRequestedToken, attemptTokenSource.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
        {
            // Names the caller's token rather than the linked one, which the caller has never seen.
            throw new OperationCanceledException(ex.Message, ex, cancellationToken);
        }
        catch (OperationCanceledException ex) when (disconnectRequestedToken.IsCancellationRequested)
        {
            throw new OperationCanceledException("The transport was disconnected while it was connecting; the connect attempt did not complete.", ex);
        }
        catch (OperationCanceledException) when (this.disposalStartedTokenSource.IsCancellationRequested)
        {
            throw new ObjectDisposedException(this.GetType().FullName, "The transport was disposed while it was connecting; the connect attempt did not complete.");
        }
    }

    /// <summary>
    /// Asynchronously disconnects from the remote end web socket.
    /// </summary>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled.</param>
    /// <returns>The task object representing the asynchronous operation.</returns>
    /// <remarks>
    /// A command that is being sent is interrupted by stopping the connection, and fails with a
    /// <see cref="WebDriverBiDiConnectionException"/>; a command waiting to be sent is refused.
    /// <para>
    /// A connect attempt still in progress is ended: its <see cref="ConnectAsync"/> fails with an
    /// <see cref="OperationCanceledException"/>, and this method returns once it has.
    /// </para>
    /// <para>
    /// If the session has already ended, because the connection was lost or an earlier call was canceled, this method
    /// waits, for at most <see cref="ShutdownTimeout"/>, for the messages already received to be processed, and then
    /// throws the errors collected. Called from an observer that is handling one of those messages, or the loss
    /// itself, it does not wait, and throws the errors collected so far.
    /// </para>
    /// <para>
    /// Called with <paramref name="cancellationToken"/> already canceled, this method changes nothing.
    /// Canceling the token while this method waits for access to the connection leaves the
    /// transport connected, unless a command is being sent: that send has then been interrupted, so the session ends
    /// all the same. Canceling the token once the session has begun to end cuts short the waits that remain: the
    /// session still ends, messages already received go on being processed in the background, and this method then
    /// throws <see cref="OperationCanceledException"/>. Collected errors are not lost; a further call throws them.
    /// </para>
    /// </remarks>
    /// <exception cref="AggregateException">
    /// Thrown when <see cref="TransportErrorBehavior.Collect"/> is configured for any error category and one
    /// or more errors were collected during the session. The aggregated exceptions describe the collected
    /// errors. Each one is thrown once: an error that arises after a disconnect has thrown is thrown by the next one,
    /// or logged by <see cref="DisposeAsync"/> if it arises before the disposal ends. A <see cref="ConnectAsync"/> that
    /// comes first discards it. A disposal that gives up waiting for a disconnect in progress logs the errors and leaves
    /// them for that disconnect to throw.
    /// </exception>
    /// <exception cref="WebDriverBiDiTimeoutException">Thrown when exclusive access to the connection is not obtained within <see cref="ConnectionLockTimeout"/>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public virtual async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await CancellationUtilities.CancelAsync(Interlocked.Exchange(ref this.disconnectRequestedTokenSource, new CancellationTokenSource()), this.LogAsync).ConfigureAwait(false);
        if (this.State == TransportState.Connecting)
        {
            // The attempt holds the lock until it has ended.
            await this.AcquireConnectionLockAsync(cancellationToken).ConfigureAwait(false);
            this.ReleaseConnectionLock();
        }

        await this.DisconnectAsync(true, cancellationToken).ConfigureAwait(false);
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
    /// <exception cref="WebDriverBiDiTimeoutException">Thrown when exclusive access to the connection is not obtained within <see cref="ConnectionLockTimeout"/>.</exception>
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

        // Read before the errors, which a new session clears, so that errors found are never taken for those of a later session.
        TransportSession terminatedSession = this.session;
        if (this.UnhandledErrors.TryGetExceptions(TransportErrorBehavior.Terminate, out IList<Exception> terminationExceptions))
        {
            // Created before the disconnect, after which a new session may have reset the termination reason.
            Exception terminationException = this.CreateTerminationException(terminationExceptions);
            try
            {
                await this.DisconnectTerminatedSessionAsync(terminatedSession, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                // The caller needs to know why the session ended more than how ending it went.
                await this.LogAsync($"Unexpected exception ending a terminated session: {ex.Message}", WebDriverBiDiLogLevel.Warn).ConfigureAwait(false);
            }

            throw terminationException;
        }

        // Fast-path guard, mirroring the one in DisconnectAsync: DisconnectAsync marks the
        // transport disconnected before it starts waiting (up to ShutdownTimeout) for the
        // message-processing task while holding the connection lock. A command sent from a
        // synchronous event handler during that window would otherwise block on the lock for
        // the whole shutdown wait before failing; checking here lets it fail immediately. The
        // state is re-checked under the lock below, so this is an optimization, not the
        // correctness guarantee.
        if (this.State != TransportState.Connected)
        {
            throw new WebDriverBiDiConnectionException("Transport must be connected to a remote end to execute commands.");
        }

        // A log observer's failure belongs to the session the command is sent in, whoever sends it.
        this.sessionFlow.Value = null;

        // Capture the current session to allow us to detect if the connection has been
        // disconnected and reconnected before we actually send the command down the wire.
        TransportSession currentSession = this.session;

        // Serialize the command immediately. This happens synchronously, as
        // we are doing it before the first async call in this method. We do
        // this to make the command parameters immutable for this command
        // execution and prevent modification of the parameters while the
        // command is being sent.
        Command command = this.CreateCommand(commandData);
        command.SessionId = currentSession.Id;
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

        // Notify log-message observers before acquiring the connection lock. Emitting this inside the
        // lock would deadlock if a synchronous observer re-entered the transport (for example, by
        // sending another command or disconnecting): the observer would block acquiring the same
        // non-reentrant lock the notifying call already holds. The command is already created and
        // serialized here, so its name and id are available, and this keeps the notification ordered
        // ahead of the send.
        if (this.IsLogLevelEnabled(WebDriverBiDiLogLevel.Debug))
        {
            await this.LogAsync($"Sending command data for command '{command.CommandName}' (command ID: {command.CommandId})", WebDriverBiDiLogLevel.Debug).ConfigureAwait(false);
        }

        await this.AcquireConnectionLockAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (this.State != TransportState.Connected)
            {
                throw new WebDriverBiDiConnectionException("Transport must be connected to a remote end to execute commands.");
            }

            this.BeginSend();

            if (currentSession != this.session)
            {
                throw new WebDriverBiDiConnectionException("The connection was replaced while the command was being prepared; the command was not sent. Retry the command on the current connection.");
            }

            await this.PendingCommands.AddPendingCommandAsync(command, cancellationToken).ConfigureAwait(false);
            try
            {
                // Start timing and raise the command-sending event. The log-message notification for
                // this command was emitted before the connection lock was acquired (see above), so a
                // synchronous observer of it re-enters the transport without contending for the lock at
                // all. That hoist does not cover the connection's own Trace-level traffic message, which
                // Connection.SendDataAsync raises below while this lock is held: an observer of that
                // message which re-enters the transport waits for a lock this call holds, and is bounded
                // by ConnectionLockTimeout rather than waiting indefinitely.
                command.StartTiming();
                WebDriverBiDiEventSource.RaiseEvent.CommandSending(this.ConnectionId, currentSession.Id, command.CommandId, command.CommandName);

                await this.Connection.SendDataAsync(commandJson, cancellationToken).ConfigureAwait(false);

                // Counted under the connection lock, after the check above that the session was not
                // replaced, so the count goes to the session the command was sent in.
                this.session.IncrementCommandSentCount();
                WebDriverBiDiEventSource.RaiseEvent.PendingCommandCount(this.ConnectionId, currentSession.Id, this.PendingCommands.PendingCommandCount);

                return command;
            }
            catch (Exception ex)
            {
                // Command failed to send, so roll back adding the command to the pending command
                // collection, and emit the event for the failure.
                if (this.PendingCommands.RemovePendingCommand(command.CommandId, out _))
                {
                    command.StopTiming();
                }

                WebDriverBiDiEventSource.RaiseEvent.CommandSendFailed(this.ConnectionId, currentSession.Id, command.CommandId, command.CommandName, ex.GetType().ToString(), ex.Message, command.ElapsedMilliseconds);
                WebDriverBiDiEventSource.RaiseEvent.PendingCommandCount(this.ConnectionId, currentSession.Id, this.PendingCommands.PendingCommandCount);
                throw;
            }
        }
        finally
        {
            this.EndSend();
            this.ReleaseConnectionLock();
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
    /// This method must be called while the transport is not connected: before the first
    /// connection, or after a disconnect. Resolvers registered earlier remain in effect.
    /// </summary>
    /// <param name="resolver">The type info resolver to add. Registering the same instance again has no effect.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="resolver"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when the transport has been disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown if the transport is connecting or connected to a remote end.
    /// </exception>
    /// <remarks>
    /// The resolver takes effect when the transport next connects. The library's own resolver is always consulted
    /// first, so a registered resolver supplies metadata only for types the library does not know.
    /// </remarks>
    public virtual void RegisterTypeInfoResolver(IJsonTypeInfoResolver resolver)
    {
        this.ThrowIfDisposed();
        if (resolver is null)
        {
            throw new ArgumentNullException(nameof(resolver), "The type info resolver must not be null");
        }

        // The serializer state is not rebuilt here, because the reader of a session being torn down may still
        // be using it. ConnectAsync rebuilds it once that reader has finished.
        void RegistrationAction()
        {
            if (!this.typeInfoResolvers.Contains(resolver))
            {
                this.typeInfoResolvers.Add(resolver);
            }
        }

        if (!this.TryExecuteWhileDisconnected(RegistrationAction))
        {
            throw new InvalidOperationException("Cannot register a type info resolver after the transport is connected");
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
        return level != WebDriverBiDiLogLevel.Off && level >= this.LogLevel && this.OnLogMessage.CurrentObserverCount > 0;
    }

    /// <summary>
    /// Registers an event message to be recognized when received from the connection.
    /// </summary>
    /// <typeparam name="T">The type of data to be returned in the event.</typeparam>
    /// <param name="eventName">The name of the event.</param>
    public virtual void RegisterEventMessage<T>(string eventName)
    {
        this.eventMessageTypes[eventName] = CreateEventMessageRegistration<T>();
    }

    /// <summary>
    /// Registers the message of every event whose name begins with a prefix to be recognized when received from
    /// the connection. An event whose exact name is registered is read through that registration instead.
    /// </summary>
    /// <typeparam name="T">The type of data to be returned in the events.</typeparam>
    /// <param name="eventNamePrefix">The prefix of the names of the events, which must end in a period.</param>
    /// <exception cref="ArgumentException">Thrown when the prefix is <see langword="null"/> or does not end in a period, or when it contains, or is contained by, a prefix already registered with this transport.</exception>
    public virtual void RegisterEventMessagePrefix<T>(string eventNamePrefix)
    {
        this.eventMessagePrefixTypes.Add(eventNamePrefix, CreateEventMessageRegistration<T>());
    }

    /// <summary>
    /// Asynchronously releases the resources used by this <see cref="Transport"/>.
    /// </summary>
    /// <returns>A task that represents the asynchronous dispose operation.</returns>
    /// <remarks>
    /// Disposal waits for an operation that holds the connection lock, for no longer than
    /// <see cref="ShutdownTimeout"/> or <see cref="ConnectionLockTimeout"/>, and then tears the session down
    /// without it. Every command still pending is canceled.
    /// <para/>
    /// Disposing a transport that is already disposed does nothing, as <see cref="IAsyncDisposable"/>
    /// requires. The teardown cannot simply be repeated: it releases resources that are then gone, and a
    /// second run would again wait, up to <see cref="ShutdownTimeout"/>, for an operation still holding the
    /// connection lock, which is what remains when the first run's wait for that operation timed out.
    /// </remarks>
    public async ValueTask DisposeAsync()
    {
        if (this.SetDisposed())
        {
            await this.DisposeAsyncCore().ConfigureAwait(false);
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Refuses further use of the connection, and waits, bounded by <see cref="ShutdownTimeout"/>, for the operation
    /// that holds it to finish. The waits of the disposal that follows are measured from the first call.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> if the session can be ended by an ordinary disconnect; <see langword="false"/> if a
    /// disconnect would wait for an operation that has not finished.
    /// </returns>
    /// <remarks>
    /// <see cref="BiDiDriver"/> calls this before it stops, so that its disposal is bounded as this transport's is.
    /// </remarks>
    internal async Task<bool> BeginDisposalAsync()
    {
        if (Volatile.Read(ref this.disposalLockWait) is Task<bool> finishedLockWait)
        {
            return await finishedLockWait.ConfigureAwait(false);
        }

        // The wait here and the wait for message processing share one shutdown budget.
        Interlocked.CompareExchange(ref this.disposalTimestamp, this.TimeProvider.GetTimestamp(), ElapsedTimeUtilities.TimestampNotSet);

        // Ends an attempt to connect, which would otherwise hold the lock for as long as the remote end is silent.
        await CancellationUtilities.CancelAsync(this.disposalStartedTokenSource, this.LogAsync).ConfigureAwait(false);

        // The request is never withdrawn, as nothing may be sent from here on.
        _ = this.RequestDisconnect(out TaskCompletionSource<int>? sendInterruption);
        if (sendInterruption is not null)
        {
            await this.InterruptSendAsync(sendInterruption, CancellationToken.None).ConfigureAwait(false);
        }

        // An operation that holds the connection lock -- a connect attempt, a disconnect, or the
        // teardown after a connection loss -- is actively using the connection, and each publishes
        // its outcome in State only as it goes. Tearing the connection down under it would race that
        // operation: a disconnect or loss teardown would still be closing the connection while it
        // was disposed, and a connect attempt could publish Connected over a disposed transport.
        // Serialize with whichever operation holds the lock by acquiring and releasing the lock,
        // which cannot succeed until that operation has finished; then tear down whichever state
        // resulted. An operation that has not yet acquired the lock cannot run afterwards: the
        // transport is already marked disposed, which ConnectAsync checks once it holds the lock,
        // and a disconnect finds nothing left to do. The wait is bounded by ShutdownTimeout so a
        // pathological disposal from code the lock holder itself invoked (such as a synchronous
        // log observer) degrades to a logged, time-bounded wait rather than a deadlock; on timeout,
        // disposal proceeds without the serialization, and must not wait for the lock again. That is
        // safe because only one caller can end the connected state, and because the lock itself is
        // never disposed (see below). The wait goes through AcquireConnectionLockAsync,
        // which is also bounded by ConnectionLockTimeout and reports that bound as a
        // WebDriverBiDiTimeoutException rather than a cancellation; when that timeout is the
        // shorter of the two (including TimeSpan.Zero, which never waits), it is the one that
        // ends the wait, and disposal must proceed on that path exactly as on the other.
        // Letting it escape would abandon the teardown below and leave the connection
        // undisposed, with no second attempt possible because disposal has already been
        // recorded.
        bool isLockAvailable = true;
        TimeSpan lockWaitTimeout = TimeoutUtilities.GetRemainingTimeout(this.ShutdownTimeout, this.GetElapsedDisposalTime());
        using (CancellationTokenSource lockWaitCancellationTokenSource = TimeoutUtilities.CreateCancellationTokenSource(this.TimeProvider, lockWaitTimeout))
        {
            try
            {
                await this.AcquireConnectionLockAsync(lockWaitCancellationTokenSource.Token).ConfigureAwait(false);
                this.ReleaseConnectionLock();
            }
            catch (Exception ex) when (ex is OperationCanceledException or WebDriverBiDiTimeoutException)
            {
                isLockAvailable = false;
                await this.LogAsync("Timed out waiting for an in-progress connection operation to complete during disposal", WebDriverBiDiLogLevel.Warn).ConfigureAwait(false);
            }
        }

        Volatile.Write(ref this.disposalLockWait, Task.FromResult(isLockAvailable));
        return isLockAvailable;
    }

    /// <summary>
    /// Reports an error thrown by an event handler to this transport's unhandled-error pipeline,
    /// optionally without raising <see cref="OnEventHandlerErrorOccurred"/>.
    /// </summary>
    /// <param name="errorInfo">The details of the observer failure.</param>
    /// <param name="notifyObservers">
    /// <see langword="true"/> to raise <see cref="OnEventHandlerErrorOccurred"/> for the failure;
    /// <see langword="false"/> to capture the failure without raising the event, which callers
    /// use when the failing observer belongs to an error-occurred event and re-raising would
    /// re-invoke that same observer in a feedback loop.
    /// </param>
    /// <returns>A task that represents the asynchronous operation.</returns>
    /// <remarks>
    /// This method never throws for a failure in an observer of
    /// <see cref="OnEventHandlerErrorOccurred"/> itself. Such a failure is reported by that observer,
    /// through the event's own reporter, as a separate event-handler error, without re-raising the
    /// error event; the original handler failure is captured regardless.
    /// </remarks>
    internal async Task ReportEventObserverErrorAsync(EventObserverErrorInfo errorInfo, bool notifyObservers)
    {
        WebDriverBiDiEventSource.RaiseEvent.EventHandlerError(this.ConnectionId, this.CurrentSessionId, errorInfo.ObservableEventName, errorInfo.Exception.Message);
        if (notifyObservers)
        {
            await this.eventHandlerErrorOccurredEventSource.NotifyObserversAsync(new EventHandlerErrorOccurredEventArgs(errorInfo)).ConfigureAwait(false);
        }

        // Logging that a log observer's failure was discarded would invoke the failing observer again.
        bool logIfDiscarded = !errorInfo.ObservableEventName.EndsWith(LogMessageEventNameSuffix, StringComparison.Ordinal);
        await this.CaptureSessionErrorAsync(UnhandledErrorKind.EventHandlerException, errorInfo.Exception, this.GetEventHandlerTerminalReason(errorInfo.ObservableEventName), logIfDiscarded).ConfigureAwait(false);
    }

    /// <summary>
    /// Tries to execute the given action while this Transport is disconnected.
    /// </summary>
    /// <param name="action">The action to execute.</param>
    /// <returns><see langword="true"/> if the Transport was disconnected and the execution completed; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// <para>
    /// The state is tested and <paramref name="action"/> is executed under the same lock that
    /// <see cref="ConnectAsync"/> takes to publish <see cref="TransportState.Connecting"/>, which is what
    /// makes the pair atomic with respect to a connect attempt beginning on another thread. This is the
    /// mechanism behind the driver's registration guard: a registration either completes in full while the
    /// transport is still idle, or is rejected because the transport is not.
    /// </para>
    /// <para>
    /// <paramref name="action"/> runs while the lock is held, so it must not block, must not wait on
    /// another thread, and must not re-enter this transport's connection lifecycle. It may call members
    /// that are themselves thread-safe and non-blocking, as the driver's registration actions do.
    /// </para>
    /// </remarks>
    internal bool TryExecuteWhileDisconnected(Action action)
    {
        lock (this.connectionStateLock)
        {
            if (this.State == TransportState.Disconnected)
            {
                action();
                return true;
            }

            return false;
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
    protected void AddEventMessageType(string eventName, Type eventMessageType)
    {
        this.eventMessageTypes[eventName] = new EventMessageRegistration(eventMessageType, null);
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
    /// Command IDs are unique for the lifetime of the transport; they are not reset when the transport
    /// reconnects. A response still in flight from a previous session, such as one delivered late over
    /// a connection that survives the reconnect, therefore cannot be mistaken for the response to a
    /// command of the current session.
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
    /// Asynchronously disconnects from the remote end web socket.
    /// </summary>
    /// <param name="throwCollectedExceptions"> A value indicating whether to throw the collected exceptions.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled.</param>
    /// <returns>The task object representing the asynchronous operation.</returns>
    protected virtual async Task DisconnectAsync(bool throwCollectedExceptions, CancellationToken cancellationToken = default)
    {
        // Fast-path guard: if not connected, there is nothing to disconnect.
        // This check runs before acquiring the semaphore to prevent a deadlock
        // when an event handler processed during shutdown calls SendCommandAsync,
        // which in turn calls DisconnectAsync on the thread that already holds
        // the semaphore.
        //
        // The transport may have already been marked disconnected by a remote
        // disconnect or connection error (see HandleConnectionDisconnectionAsync),
        // which closes the incoming message queue but does not run the rest of
        // the teardown below and therefore never reaches the collected-exceptions
        // throw at the end of this method. This is the only remaining opportunity
        // to surface Collect-mode errors to a caller of StopAsync/DisconnectAsync
        // for that session.
        SessionFlow? callerFlow = this.sessionFlow.Value;
        this.sessionFlow.Value = null;
        if (this.State != TransportState.Connected)
        {
            await this.SurfaceCollectedExceptionsAsync(throwCollectedExceptions, callerFlow, cancellationToken).ConfigureAwait(false);
            return;
        }

        TransportSession session = await this.AcquireConnectionLockForDisconnectAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (this.session != session)
            {
                // Another disconnect ended the session while this one waited, and a new one has since begun.
                return;
            }

            await this.TearDownSessionAsync(throwCollectedExceptions, callerFlow, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            this.ReleaseConnectionLock();
        }
    }

    /// <summary>
    /// Asynchronously releases the resources used by this <see cref="Transport"/>.
    /// Override this method in derived classes to add custom cleanup logic.
    /// </summary>
    /// <returns>A task that represents the asynchronous dispose operation.</returns>
    /// <remarks>
    /// <para>
    /// <see cref="DisposeAsync"/> calls this method once, on the first disposal only, and records the
    /// disposal before calling it, so an override neither repeats that guard nor needs one of its own.
    /// Because the transport is marked disposed before the teardown rather than after it, an operation
    /// that rejects a disposed transport -- <see cref="ConnectAsync"/>,
    /// <see cref="SendCommandAsync"/> and <see cref="RegisterTypeInfoResolver"/> -- fails from the
    /// moment disposal begins rather than only once it has finished.
    /// </para>
    /// <para>
    /// The teardown first waits, up to <see cref="ShutdownTimeout"/>, for any operation holding the
    /// connection lock to finish: a connect attempt, a disconnect, or the teardown after a connection loss.
    /// A connect attempt still in progress then fails with <see cref="ObjectDisposedException"/> rather than
    /// completing. If the wait times out, the teardown proceeds without it, and the operation still holding
    /// the lock finishes against the disposed transport.
    /// </para>
    /// </remarks>
    protected virtual async ValueTask DisposeAsyncCore()
    {
        this.sessionFlow.Value = null;
        bool isLockAvailable = await this.BeginDisposalAsync().ConfigureAwait(false);

        if (this.State == TransportState.Connected)
        {
            try
            {
                Task disconnectTask = isLockAvailable ? this.DisconnectAsync(false) : this.TearDownSessionAsync(false, null, CancellationToken.None);
                await disconnectTask.ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                await this.LogAsync($"Unexpected exception during disposal: {ex.Message}", WebDriverBiDiLogLevel.Warn).ConfigureAwait(false);
            }
        }
        else
        {
            // If we lost our connection, we still need to wait for delivered messages to
            // be processed. HandleConnectionDisconnectionAsync closes the queue, but does
            // not wait for message processing. A disconnect that never finished has not
            // closed it, and its reader would otherwise wait for messages forever.
            this.session.CloseMessageQueue();
            await this.WaitForSessionTaskAsync(this.session.MessageQueueProcessingTask, TimeoutUtilities.GetRemainingTimeout(this.ShutdownTimeout, this.GetElapsedDisposalTime()), "Timed out waiting for message processing to complete during disposal", CancellationToken.None).ConfigureAwait(false);
        }

        // Whichever way the session ended, nothing can answer a command still pending, so end its wait here.
        await this.PendingCommands.CloseAsync().ConfigureAwait(false);
        this.PendingCommands.Clear();
        this.PendingCommands.Dispose();
        this.connectionDataReceivedObserver.Dispose();
        this.connectionErrorObserver.Dispose();
        this.connectionRemoteDisconnectObserver.Dispose();

        // A transport disposed without ever connecting still holds its original queue, which nothing
        // ever reads, so draining here is what returns the pooled buffers of anything an adopted
        // connection delivered into it. A queue with a reader is left to it, as in ConnectAsync.
        if (!this.session.IsMessageQueueProcessingStarted)
        {
            int discardedMessageCount = this.session.DrainMessageQueue();
            if (discardedMessageCount > 0)
            {
                await this.LogAsync($"Discarded {discardedMessageCount} message(s) that arrived before the transport connected and were still buffered at disposal", WebDriverBiDiLogLevel.Warn).ConfigureAwait(false);
            }
        }

        // The connection lock is deliberately not disposed. If the wait above timed out, the operation
        // that holds the lock is still running, and it must be able to release the lock on its way out;
        // a disposed SemaphoreSlim would throw ObjectDisposedException from that release instead, into
        // whatever the operation was running on. SemaphoreSlim holds no unmanaged resources unless its
        // AvailableWaitHandle is used, which this class never does.
        try
        {
            await this.Connection.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            // Removed last, so that what the connection logs while it is disposed is still forwarded.
            this.connectionLogMessageObserver.Dispose();

            // A stop may still hold the lock this disposal gave up on, so the errors are left for it to throw.
            bool hasCollectedExceptions = isLockAvailable
                ? this.UnhandledErrors.TryTakeExceptions(TransportErrorBehavior.Collect, out IList<Exception> collectedExceptions)
                : this.UnhandledErrors.TryGetExceptions(TransportErrorBehavior.Collect, out collectedExceptions);
            if (hasCollectedExceptions)
            {
                await this.LogAsync($"Collected errors not thrown before disposal: {this.CreateTerminationException(collectedExceptions, TransportErrorBehavior.Collect).Message}", WebDriverBiDiLogLevel.Warn).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Asynchronously acquires the connection lock to ensure thread-safe operations for connection-related actions.
    /// </summary>
    /// <param name="cancellationToken">A cancellation token that can be used to cancel the asynchronous operation.</param>
    /// <returns>A task that represents the asynchronous acquire operation.</returns>
    /// <exception cref="WebDriverBiDiTimeoutException">
    /// Thrown when the lock is not acquired within <see cref="ConnectionLockTimeout"/>.
    /// </exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    /// <remarks>
    /// <para>
    /// The uncontended case is the overwhelmingly common one, and it is taken without allocating: the
    /// timeout machinery is built only once the lock is found to be held. The bound is measured on this
    /// transport's <see cref="TimeProvider"/>, so a transport running on virtual time waits on that same
    /// clock.
    /// </para>
    /// <para>
    /// Bounding the wait is what keeps a re-entrant call from hanging forever. This transport dispatches
    /// observers while holding the lock — the connection raises its own traffic message from inside
    /// <see cref="Connection.SendDataAsync"/>, and both the connection and this transport log around
    /// connect and disconnect — so a synchronous observer that calls back into the transport arrives
    /// here for a lock its own caller holds. It now fails with a
    /// <see cref="WebDriverBiDiTimeoutException"/> naming the cause, and the operation it interrupted
    /// proceeds, rather than the two waiting on each other indefinitely.
    /// </para>
    /// </remarks>
    protected virtual async Task AcquireConnectionLockAsync(CancellationToken cancellationToken = default)
    {
        // Honor an already-canceled token before the fast path, because SemaphoreSlim.WaitAsync
        // observes the token even when the semaphore is free, and taking the lock instead would
        // change that behavior for a caller who has already given up.
        cancellationToken.ThrowIfCancellationRequested();
        if (this.connectDisconnectSemaphore.Wait(0))
        {
            return;
        }

        using CancellationTokenSource timeoutTokenSource = TimeoutUtilities.CreateCancellationTokenSource(this.TimeProvider, this.ConnectionLockTimeout);
        using CancellationTokenSource linkedTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutTokenSource.Token);
        try
        {
            await this.connectDisconnectSemaphore.WaitAsync(linkedTokenSource.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // The caller did not cancel, so the linked token can only have fired for the timeout.
            throw new WebDriverBiDiTimeoutException($"Timed out after {this.ConnectionLockTimeout} waiting for exclusive access to the connection. An operation issued from an observer that this transport invoked while holding that access cannot proceed until the holder finishes; run such an observer asynchronously with ObservableEventHandlerOptions.RunHandlerAsynchronously.");
        }
        catch (OperationCanceledException ex)
        {
            // Names the caller's token rather than the linked one, which the caller has never seen.
            throw new OperationCanceledException(ex.Message, ex, cancellationToken);
        }
    }

    /// <summary>
    /// Releases the connection lock to allow other threads to perform connection-related actions.
    /// </summary>
    protected virtual void ReleaseConnectionLock()
    {
        this.connectDisconnectSemaphore.Release();
    }

    /// <summary>
    /// Processes a single incoming message read from the connection.
    /// </summary>
    /// <param name="packet">The incoming message to process.</param>
    /// <param name="pendingCommands">
    /// The pending commands of the session on whose connection the message was received, against which a
    /// response in the message is resolved. After a reconnect, this is not the collection in
    /// <see cref="PendingCommands"/> for a message the previous session's reader is still processing.
    /// </param>
    /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
    /// <remarks>
    /// This method is <see langword="protected virtual"/> to allow test doubles to observe or delay the
    /// processing of individual messages (for example to create a backlog of pending messages while the
    /// transport disconnects).
    /// </remarks>
    protected virtual async Task ProcessMessageAsync(IncomingMessage packet, PendingCommandCollection pendingCommands)
    {
        bool isProcessed = false;
        using (packet)
        {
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
                await this.CaptureSessionErrorAsync(UnhandledErrorKind.UnknownMessage, new WebDriverBiDiException($"Received unknown message from protocol connection: {message}"), "Unknown message from connection").ConfigureAwait(false);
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
    /// to the unhandled errors collection.
    /// </remarks>
    protected virtual void CaptureUnhandledError(UnhandledErrorKind errorType, Exception ex, string terminalReason)
    {
        bool isTerminalError = false;
        switch (errorType)
        {
            case UnhandledErrorKind.ProtocolError:
                isTerminalError = this.ProtocolErrorBehavior == TransportErrorBehavior.Terminate;
                break;
            case UnhandledErrorKind.UnknownMessage:
                isTerminalError = this.UnknownMessageBehavior == TransportErrorBehavior.Terminate;
                break;
            case UnhandledErrorKind.UnexpectedError:
                isTerminalError = this.UnexpectedErrorBehavior == TransportErrorBehavior.Terminate;
                break;
            case UnhandledErrorKind.EventHandlerException:
                isTerminalError = this.EventHandlerExceptionBehavior == TransportErrorBehavior.Terminate;
                break;
        }

        // Note carefully that if handling of the error type is "Ignore", adding to the
        // unhandled errors collection is a no-op.
        this.UnhandledErrors.AddUnhandledError(errorType, ex);
        if (isTerminalError)
        {
            this.TerminationReason = terminalReason;
        }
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

    /// <summary>
    /// Waits, for a limited time, for a task of a session to finish, which is its message processing unless described
    /// otherwise, logging a warning and returning if it does not. Canceling the token ends the wait without a warning.
    /// </summary>
    /// <param name="task">The task to wait for.</param>
    /// <param name="timeout">How long to wait before giving up, or <see cref="Timeout.InfiniteTimeSpan"/> to wait indefinitely.</param>
    /// <param name="timeoutLogMessage">The warning to log if the task does not finish within the timeout.</param>
    /// <param name="cancellationToken">A token that ends the wait early.</param>
    /// <param name="taskDescription">What is waited for, for the log.</param>
    /// <returns>A task representing the asynchronous wait.</returns>
    /// <remarks>
    /// The message-processing task completes once the incoming message queue has been closed for writing and its remaining
    /// messages have been dispatched. Every caller therefore closes the queue first; this method only waits.
    /// It never throws, so a caller on a teardown path is not derailed by a stuck message handler. A session
    /// that never started processing reports the processing task of the session before it (see
    /// <see cref="TransportSession.MessageQueueProcessingTask"/>), so a reader that outlived an earlier wait
    /// is waited for again rather than forgotten after a failed connect.
    /// </remarks>
    private async Task WaitForSessionTaskAsync(Task task, TimeSpan timeout, string timeoutLogMessage, CancellationToken cancellationToken, string taskDescription = "message processing of the previous session")
    {
        if (task.IsCompleted)
        {
            return;
        }

        // Logged only when there is something to wait for, so a Debug-level observer can see that a
        // disconnect, a reconnect or a disposal is blocked on the previous session's reader, and for how long at most.
        if (this.IsLogLevelEnabled(WebDriverBiDiLogLevel.Debug))
        {
            await this.LogAsync($"Waiting for {taskDescription} to complete (timeout: {timeout})", WebDriverBiDiLogLevel.Debug).ConfigureAwait(false);
        }

        using CancellationTokenSource waitCancelTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Task waitTask = TimeoutUtilities.DelayAsync(this.TimeProvider, timeout, waitCancelTokenSource.Token);
        Task completedTask = await Task.WhenAny(task, waitTask).ConfigureAwait(false);
        if (completedTask == task)
        {
            waitCancelTokenSource.Cancel();
        }
        else if (!waitTask.IsCanceled)
        {
            await this.LogAsync(timeoutLogMessage, WebDriverBiDiLogLevel.Warn).ConfigureAwait(false);
        }
    }

    private TimeSpan GetElapsedDisposalTime()
    {
        return this.TimeProvider.GetElapsedTime(Interlocked.Read(ref this.disposalTimestamp));
    }

    /// <summary>
    /// Marks this <see cref="Transport"/> as disposed.
    /// </summary>
    /// <returns><see langword="true"/> if the object was not already disposed before calling this method; otherwise, <see langword="false"/>.</returns>
    private bool SetDisposed()
    {
        return Interlocked.Exchange(ref this.isDisposedFlag, 1) == 0;
    }

    private void ThrowIfDisposed()
    {
        if (this.IsDisposed)
        {
            throw new ObjectDisposedException(this.GetType().FullName);
        }
    }

    /// <summary>
    /// Rebuilds the serializer state so that the resolvers registered since the last connect participate
    /// in serialization and deserialization, combined with the resolvers already in effect.
    /// </summary>
    /// <remarks>
    /// A <see cref="JsonSerializerOptions"/> becomes read-only once it has been used for (de)serialization,
    /// so a resolver cannot be appended to the options that served a previous connection. This builds a
    /// fresh, mutable copy that combines the existing resolvers with the new ones, then
    /// re-derives the cached command and error type infos and clears the per-connection response and
    /// event type info caches so that every subsequent lookup binds to the new options rather than the
    /// old. The existing resolvers come first: a source-generated context in another assembly may hold metadata
    /// for a library type it cannot fully construct, which must not displace the library's own. Each added
    /// resolver is guarded against extension data that shadows a serialized property name,
    /// as the library's own resolver is. This runs only while connecting, once the previous session's
    /// message processing has been waited for.
    /// </remarks>
    private void ApplyRegisteredTypeInfoResolvers()
    {
        if (this.appliedTypeInfoResolverCount == this.typeInfoResolvers.Count)
        {
            return;
        }

        IEnumerable<IJsonTypeInfoResolver> newResolvers = this.typeInfoResolvers.Skip(this.appliedTypeInfoResolverCount).Select(AddContractModifiers);
        this.options = new JsonSerializerOptions(this.options)
        {
            TypeInfoResolver = JsonTypeInfoResolver.Combine([this.options.TypeInfoResolver, .. newResolvers]),
        };
        this.appliedTypeInfoResolverCount = this.typeInfoResolvers.Count;
        this.commandJsonTypeInfo = (JsonTypeInfo<Command>)this.options.GetTypeInfo(typeof(Command));
        this.errorResponseJsonTypeInfo = (JsonTypeInfo<ErrorResponseMessage>)this.options.GetTypeInfo(typeof(ErrorResponseMessage));
        this.responseTypeInfoCache.Clear();
        foreach (EventMessageRegistration registration in this.eventMessageTypes.Values.Concat(this.eventMessagePrefixTypes.Values))
        {
            registration.ResetCachedTypeInfo();
        }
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

    private Task OnConnectionLogMessageAsync(LogMessageEventArgs e)
    {
        return this.NotifyLogMessageObserversAsync(e);
    }

    private Task OnConnectionDataReceivedAsync(ConnectionDataReceivedEventArgs e)
    {
        // Queuing a message fails only after the queue has been closed, which DisconnectAsync
        // does once the connection has been asked to stop. A pipe connection's receive loop
        // can outlive that (see PipeConnection.StopAsync), so a late message must be disposed
        // here to return its pooled buffer rather than being dropped.
        IncomingMessage message = this.CreateIncomingMessage(e.BufferOwner, e.DataLength);
        if (!this.session.TryEnqueueMessage(message))
        {
            message.Dispose();
        }

        return Task.CompletedTask;
    }

    // Moves from Connected to Disconnected as one step, so that only one caller tears a session down, even when
    // disposal does so without the connection lock.
    private bool TryEndConnectedState()
    {
        return Interlocked.CompareExchange(ref this.transportStateValue, (int)TransportState.Disconnected, (int)TransportState.Connected) == (int)TransportState.Connected;
    }

    /// <summary>
    /// Ends the connected session. The caller holds the connection lock, except for a disposal that gave up
    /// waiting for it.
    /// </summary>
    /// <param name="throwCollectedExceptions"><see langword="true"/> to throw any collected exceptions; otherwise, <see langword="false"/>.</param>
    /// <param name="callerFlow">What the flow that called the disconnect works for.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled.</param>
    /// <returns>A task that represents the asynchronous teardown.</returns>
    private async Task TearDownSessionAsync(bool throwCollectedExceptions, SessionFlow? callerFlow, CancellationToken cancellationToken)
    {
        // Mark disconnected before performing teardown so that any
        // re-entrant calls (e.g., from event handlers still executing
        // during shutdown) see the transport as disconnected and
        // short-circuit rather than attempting a redundant disconnect.
        // If another thread has already disconnected, we can safely return.
        if (!this.TryEndConnectedState())
        {
            await this.SurfaceCollectedExceptionsAsync(throwCollectedExceptions, callerFlow, cancellationToken).ConfigureAwait(false);
            return;
        }

        WebDriverBiDiEventSource.RaiseEvent.ConnectionClosing(this.ConnectionId, this.ActiveSessionId, this.TerminationReason);

        // DisconnectAsync owns the shutdown, and we are about to await the completion
        // of the receive data loop. We release any connection-loss handler awaiting
        // the lock.
        this.disconnectOwnedSignal.TrySetResult(1);

        // Close the pending command collection to further addition of commands,
        // and stop the connection from receiving further communication traffic.
        await this.PendingCommands.CloseAsync().ConfigureAwait(false);
        try
        {
            try
            {
                await this.Connection.StopAsync(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                // The messages already received are processed even if the connection could not be stopped cleanly.
                await this.FinishMessageProcessingAsync(cancellationToken).ConfigureAwait(false);
            }

            // The collected errors are left in place, so a later disconnect can still throw them.
            cancellationToken.ThrowIfCancellationRequested();
            if (throwCollectedExceptions)
            {
                this.ThrowCollectedExceptions();
            }
        }
        finally
        {
            // Closing the queue and clearing the pending commands must happen even when the
            // Connection.StopAsync method throws (which could happen for a custom Connection
            // implementation), allowing a subsequent ConnectAsync to not wait for the full
            // shutdown timeout before reconnecting. If the try block completed, closing the
            // queue is a no-op, and clearing cancels only a command whose reply is still being
            // processed after the wait for it was abandoned.
            this.session.CloseMessageQueue();
            this.PendingCommands.Clear();

            // The session is over however the stop went, so the events that close it out are raised here,
            // pairing the ConnectionClosing raised above and the TransportStarted raised when it began.
            WebDriverBiDiEventSource.RaiseEvent.ConnectionClosed(this.ConnectionId, this.ActiveSessionId);
            WebDriverBiDiEventSource.RaiseEvent.TransportStopped(this.ConnectionId, this.ActiveSessionId, this.TerminationReason);
        }
    }

    // Ends the session's incoming messages and pending commands, and waits for its reader to finish.
    private async Task FinishMessageProcessingAsync(CancellationToken cancellationToken)
    {
        // Canceling completes this task as the timeout does, so it ends both waits below.
        using CancellationTokenSource timeoutCancelTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Task timeoutTask = TimeoutUtilities.DelayAsync(this.TimeProvider, this.ShutdownTimeout, timeoutCancelTokenSource.Token);
        bool isWaitAbandoned = false;

        // Cancel every pending command that nothing received can still complete. An event handler may be waiting for
        // one, and would hold up the messages queued behind its own until the wait below timed out.
        // Only the timeout ends the search for replies: a caller that cancels has still received them.
        long searchTimestamp = this.TimeProvider.GetTimestamp();
        this.PendingCommands.ClearExcept(this.session.GetUnprocessedReplyCommandIds(
            () => TimeoutUtilities.GetRemainingTimeout(this.ShutdownTimeout, this.TimeProvider.GetElapsedTime(searchTimestamp)) == TimeSpan.Zero));

        // Mark the incoming message queue as closed for writing, indicating
        // no further messages will be written to the queue. Existing messages
        // currently in the queue, however should still be processed. Then,
        // wait for the incoming message queue to consume the remaining messages
        // already in the queue. Note that having all items consumed from the
        // queue does not imply that processing of all items has completed; that
        // must be awaited separately. Closing the queue tolerates a queue already
        // closed by a remote disconnect or connection error that raced with this call.
        this.session.CloseMessageQueue();
        Task messageQueueReaderCompleteTask = await Task.WhenAny(this.session.QueueReadCompletionTask, timeoutTask).ConfigureAwait(false);
        if (messageQueueReaderCompleteTask != this.session.QueueReadCompletionTask)
        {
            isWaitAbandoned = true;
            await this.LogAbandonedWaitAsync(timeoutTask, "Timed out waiting for the message queue to empty during shutdown").ConfigureAwait(false);
        }

        // Then wait for the last message taken from the queue to be processed.
        Task messageQueueProcessingTask = this.session.MessageQueueProcessingTask;
        Task messageProcessingShutdownCompletedTask = await Task.WhenAny(messageQueueProcessingTask, timeoutTask).ConfigureAwait(false);
        if (messageProcessingShutdownCompletedTask != messageQueueProcessingTask)
        {
            isWaitAbandoned = true;
            await this.LogAbandonedWaitAsync(timeoutTask, "Timed out waiting for message processing to complete during shutdown").ConfigureAwait(false);
        }

        if (!isWaitAbandoned)
        {
            timeoutCancelTokenSource.Cancel();
        }

        this.session.RaiseMessageStatisticsEvent(this.ConnectionId);
        await this.LogAsync("Transport disconnected", WebDriverBiDiLogLevel.Info).ConfigureAwait(false);
    }

    // A wait the caller canceled did not time out, so it is not reported as if it had.
    private Task LogAbandonedWaitAsync(Task timeoutTask, string timeoutLogMessage)
    {
        return timeoutTask.IsCanceled ? Task.CompletedTask : this.LogAsync(timeoutLogMessage, WebDriverBiDiLogLevel.Warn);
    }

    // Called with the connection lock held.
    private void BeginSend()
    {
        lock (this.sendInterruptionLock)
        {
            // A disconnect is waiting for the lock. Refusing the send is what lets that disconnect interrupt at
            // most the one send it found in progress, rather than every send queued ahead of it.
            if (this.session.DisconnectRequestCount > 0)
            {
                throw new WebDriverBiDiConnectionException("The transport is disconnecting; the command was not sent.");
            }

            this.isSendInProgress = true;
        }
    }

    private void EndSend()
    {
        lock (this.sendInterruptionLock)
        {
            this.isSendInProgress = false;
        }
    }

    /// <summary>
    /// Refuses any further send in the current session until the request is withdrawn.
    /// </summary>
    /// <param name="sendInterruption">
    /// When this method returns, a hold on the session to pass to <see cref="InterruptSendAsync"/> if a send is already in
    /// progress, which only stopping the connection interrupts; otherwise, <see langword="null"/>.
    /// </param>
    /// <returns>The session the request applies to.</returns>
    private TransportSession RequestDisconnect(out TaskCompletionSource<int>? sendInterruption)
    {
        lock (this.sendInterruptionLock)
        {
            TransportSession session = this.session;
            session.DisconnectRequestCount++;
            sendInterruption = this.isSendInProgress ? session.Hold() : null;
            return session;
        }
    }

    // Stops the connection without the connection lock. The hold keeps it from being the next session's connection.
    private async Task InterruptSendAsync(TaskCompletionSource<int> sendInterruption, CancellationToken cancellationToken)
    {
        Exception? stopException = null;
        try
        {
            await this.Connection.StopAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            stopException = ex;
        }
        finally
        {
            sendInterruption.TrySetResult(0);
        }

        if (stopException is not null)
        {
            // The teardown stops the connection again once it has the lock, and reports that outcome.
            await this.LogAsync($"Unexpected exception stopping the connection to interrupt a send: {stopException.Message}", WebDriverBiDiLogLevel.Warn).ConfigureAwait(false);
        }
    }

    // Ends the session whose errors terminate it, unless a new one has already replaced it.
    private Task DisconnectTerminatedSessionAsync(TransportSession terminatedSession, CancellationToken cancellationToken)
    {
        TaskCompletionSource<int> hold;
        lock (this.sendInterruptionLock)
        {
            // A connect publishes its state before it waits for the holds, so it cannot miss one taken here.
            bool isStillConnected = (this.session == terminatedSession) & (this.State == TransportState.Connected);
            if (!isStillConnected)
            {
                return Task.CompletedTask;
            }

            hold = terminatedSession.Hold();
        }

        try
        {
            // The disconnect has settled which session it ends by the time it returns its task.
            return this.DisconnectAsync(false, cancellationToken);
        }
        finally
        {
            hold.TrySetResult(0);
        }
    }

    private void WithdrawDisconnectRequest(TransportSession session)
    {
        lock (this.sendInterruptionLock)
        {
            session.DisconnectRequestCount--;
        }
    }

    /// <summary>
    /// Performs the connect attempt that <see cref="ConnectAsync"/> describes.
    /// </summary>
    /// <param name="connectionString">The URI used to connect to the web socket.</param>
    /// <param name="disconnectRequestedToken">A token canceled when a disconnect is requested after this attempt began.</param>
    /// <param name="cancellationToken">A token canceled when the caller cancels the attempt, or a disconnect is requested after it began, or the transport is disposed.</param>
    /// <returns>The task object representing the asynchronous operation.</returns>
    private async Task EstablishSessionAsync(string connectionString, CancellationToken disconnectRequestedToken, CancellationToken cancellationToken)
    {
        // What this attempt starts, its connection's receive loop included, must not belong to the session of a
        // handler that called it. The caller's own flow is unaffected.
        this.sessionFlow.Value = null;
        await this.AcquireConnectionLockAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Checked again now that the lock is held: disposal may have begun while this attempt was
            // waiting for it, and disposal waits only for the operation holding the lock when it
            // begins, so an attempt that proceeded now would connect a transport being disposed.
            this.ThrowIfDisposed();
            if (this.State != TransportState.Disconnected)
            {
                throw new WebDriverBiDiConnectionException($"The transport is already connected to {this.Connection.ConnectionString}; you must disconnect before connecting to another URL");
            }

            // Publish the in-flight state before any awaits so that callers observing State (for
            // example the driver's registration guard) treat the transport as no longer idle for the
            // entire duration of the connect attempt, not only once it completes. The finally below
            // rolls this back to Disconnected if the attempt fails before reaching Connected.
            // The publication is made under the connection state lock so that it cannot interleave
            // with work another thread is performing under TryExecuteWhileDisconnected: such work
            // either completes entirely before this transport stops being idle, or observes the
            // transport as no longer idle and is rejected.
            lock (this.connectionStateLock)
            {
                this.State = TransportState.Connecting;
            }

            WebDriverBiDiEventSource.RaiseEvent.ConnectionOpening(this.ConnectionId, string.Empty, connectionString);

            // When reconnecting after disconnect, the message processing of the previous
            // connection may not be complete, even if the queue is closed during
            // disconnect. Wait for that processing to complete before recreating the
            // message processing task.
            await this.WaitForSessionTaskAsync(this.session.MessageQueueProcessingTask, this.ShutdownTimeout, "Timed out waiting for message processing of the previous connection to complete before reconnecting", cancellationToken).ConfigureAwait(false);

            Task sessionHoldsReleased;
            lock (this.sendInterruptionLock)
            {
                sessionHoldsReleased = this.session.HoldsReleased;
            }

            await this.WaitForSessionTaskAsync(sessionHoldsReleased, this.ShutdownTimeout, "Timed out waiting for an earlier disconnect to finish with the previous connection before reconnecting", cancellationToken, "an earlier disconnect").ConfigureAwait(false);

            // Checked before the session is replaced, so a canceled attempt discards nothing of the previous one.
            cancellationToken.ThrowIfCancellationRequested();
            this.ApplyRegisteredTypeInfoResolvers();

            // An adopted connection can deliver before the first connect. Those messages belong to no
            // session, so discard them, draining to return their pooled buffers. Only a queue no
            // reader ever ran over is drained; a reader the wait above gave up on owns its own.
            int discardedMessageCount = this.session.IsMessageQueueProcessingStarted ? 0 : this.session.DrainMessageQueue();

            // Replacing the session and clearing what the previous one collected happen together,
            // under the lock that attributes errors to sessions, so an error from the previous
            // session is either collected before the clear or discarded as belonging to an ended
            // session, and never lands in this one.
            //
            // The new session has its own pending commands. The previous session's collection is disposed,
            // which only stops commands being added to it: a reader still draining that session resolves the
            // responses on its queue against it, and must still find the commands of its own session there.
            TransportSession previousSession = this.session;
            lock (this.sessionErrorLock)
            {
                this.session = new TransportSession(this.maxTrackedCanceledCommands, previousSession.MessageQueueProcessingTask);
                this.UnhandledErrors.ClearUnhandledErrors();

                // Reset the termination reason to its default so a reason carried over from a prior
                // Terminate-triggered session is not reported by a subsequent normal shutdown.
                this.TerminationReason = NormalShutdownReason;
            }

            previousSession.PendingCommands.Dispose();
            Interlocked.Exchange(ref this.disconnectOwnedSignal, new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously));

            // Discard any loss recorded against a previous attempt, so that this attempt is judged
            // only by what happens to its own connection. This must precede Connection.StartAsync
            // below, because a loss reported from the moment that call begins belongs to this attempt.
            Interlocked.Exchange(ref this.connectionLostWhileConnecting, null);

            // Logged only now, so that the failure of a log observer is collected by this session.
            await this.LogAsync("Transport connecting", WebDriverBiDiLogLevel.Info).ConfigureAwait(false);
            if (discardedMessageCount > 0)
            {
                await this.LogAsync($"Discarded {discardedMessageCount} message(s) that arrived before the transport connected; they belong to no session and were not dispatched", WebDriverBiDiLogLevel.Warn).ConfigureAwait(false);
            }

            if (!this.Connection.IsActive)
            {
                // Allow for the possibility of the connection to already being opened.
                await this.Connection.StartAsync(connectionString, cancellationToken).ConfigureAwait(false);
            }
            else if (this.Connection.ConnectionString != connectionString)
            {
                // The connection string for a connection is immutable while the connection is
                // connected. Rejecting the mismatch keeps a caller from believing a session was
                // established with the remote end they named while it runs against a different one.
                throw new ArgumentException($"The connection is already open to '{this.Connection.ConnectionString}'; connecting the transport cannot change the connection string of an open connection. Pass that same value to use the open connection, or stop it before connecting the transport.", nameof(connectionString));
            }

            // The connection's receive loop is live once StartAsync returns, so a loss can be reported
            // at any moment from then on. Reading the record and publishing Connected under the lock
            // the handler records with makes them one decision: either the loss lands first and fails
            // the attempt, or Connected lands first and the handler tears the session down instead.
            // Done separately, a loss arriving between them would be recorded and never read, leaving
            // the transport connected over a connection whose receive loop has already exited.
            //
            // Disposal is checked at the same point. Disposal waits for this attempt only up to
            // ShutdownTimeout, and then tears the transport down without it; the transport is marked
            // disposed before that wait begins, so an attempt that outlived the wait always sees the
            // mark here, and fails rather than publishing Connected over a disposed transport.
            //
            // A requested disconnect is checked here too. One requested later finds the transport connected, and
            // disconnects it.
            WebDriverBiDiConnectionException? connectionLost;
            bool isDisposed;
            bool isDisconnectRequested;
            lock (this.connectionStateLock)
            {
                connectionLost = Interlocked.Exchange(ref this.connectionLostWhileConnecting, null);
                isDisposed = this.IsDisposed;
                isDisconnectRequested = disconnectRequestedToken.IsCancellationRequested;
                if (connectionLost is null && !isDisposed && !isDisconnectRequested)
                {
                    this.State = TransportState.Connected;
                }
            }

            if (isDisposed)
            {
                // As below, the reader is never started, so the queue is drained to return the pooled
                // buffers of anything already received.
                _ = this.session.DrainMessageQueue();
                throw new ObjectDisposedException(this.GetType().FullName, "The transport was disposed while it was connecting; the connect attempt did not complete.");
            }

            if (connectionLost is not null)
            {
                // The reader is never started for this attempt, so anything the remote end managed to
                // push into the queue would otherwise be abandoned holding its pooled buffer. The
                // exception below already tells the caller no session was established.
                _ = this.session.DrainMessageQueue();
                throw new WebDriverBiDiConnectionException("The connection was lost while the session was being established; the remote end closed it, or the connection reported an error, before the transport finished connecting.", connectionLost);
            }

            if (isDisconnectRequested)
            {
                try
                {
                    await this.Connection.StopAsync(CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    await this.LogAsync($"Unexpected exception stopping a connection whose transport was disconnected while connecting: {ex.Message}", WebDriverBiDiLogLevel.Warn).ConfigureAwait(false);
                }

                _ = this.session.DrainMessageQueue();
                throw new OperationCanceledException(disconnectRequestedToken);
            }

            // Delaying starting the processing loop until after establishing the connection
            // shouldn't be an issue, as we are using a Channel for processing the data, which
            // should buffer the data until the first read. If the underlying data structure
            // changes, this logic may need to be refactored.
            //
            // The session records the loop as it schedules it, on this thread and under the connection
            // lock, so a later connect cannot mistake this session's queue for one nothing will read and
            // drain it out from under this reader. The reader is bound to the session here, as it is
            // scheduled, rather than reading the field when it first runs: a reader that has not started
            // by the time a later connect replaces the session would otherwise read the new session, and
            // two readers would dispatch one queue's messages concurrently while this one went unread.
            TransportSession connectedSession = this.session;
            Task messageQueueProcessingTask = connectedSession.StartMessageQueueProcessing(() => this.ProcessSessionMessagesAsync(connectedSession));

            // Defence-in-depth: ReadIncomingMessagesAsync catches per-message exceptions in
            // its inner loop, so under normal operation this continuation never fires. The loop
            // faults only if reporting a per-message failure itself throws, which an override of
            // CaptureUnhandledError can do; the fault is then logged and captured on the
            // unhandled-error pipeline rather than sitting unobserved on the task until
            // DisconnectAsync awaits it. Accessing
            // Task.Exception inside the continuation both observes the fault (preventing
            // UnobservedTaskException on GC) and yields it for reporting.
            _ = messageQueueProcessingTask.ContinueWith(
                this.LogMessageProcessingFault,
                connectedSession,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);

            WebDriverBiDiEventSource.RaiseEvent.ConnectionOpened(this.ConnectionId, connectedSession.Id, connectionString);
            WebDriverBiDiEventSource.RaiseEvent.TransportStarted(this.ConnectionId, connectedSession.Id);
        }
        catch (Exception ex) when (this.State == TransportState.Connecting)
        {
            // The attempt raised ConnectionOpening as it published Connecting, so its failure is raised too,
            // rather than leaving an opening with no outcome.
            WebDriverBiDiEventSource.RaiseEvent.ConnectionError(this.ConnectionId, this.ActiveSessionId, ex.Message);
            throw;
        }
        finally
        {
            // If the attempt did not reach the Connected state (the body threw or was canceled after
            // Connecting was published), roll the transport back to Disconnected so a later
            // ConnectAsync is permitted and no observer is left seeing a stuck Connecting state. A
            // still-Connecting state is the exact signal that the attempt did not complete; reaching
            // Connected, or rejecting a non-idle transport before publishing Connecting, leaves the
            // state untouched here.
            if (this.State == TransportState.Connecting)
            {
                this.State = TransportState.Disconnected;
            }

            this.ReleaseConnectionLock();
        }
    }

    /// <summary>
    /// Acquires the connection lock for a disconnect, interrupting the send that holds it, if one does.
    /// </summary>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled.</param>
    /// <returns>A task whose result is the session to disconnect, which may have been replaced during the wait.</returns>
    private async Task<TransportSession> AcquireConnectionLockForDisconnectAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        TransportSession session = this.RequestDisconnect(out TaskCompletionSource<int>? sendInterruption);
        try
        {
            if (sendInterruption is not null)
            {
                // A connection may report its own stop as a loss.
                this.disconnectOwnedSignal.TrySetResult(1);
                await this.InterruptSendAsync(sendInterruption, cancellationToken).ConfigureAwait(false);
            }

            // Once the connection is stopped, the session must be torn down even if the caller has since canceled.
            await this.AcquireConnectionLockAsync(sendInterruption is not null ? CancellationToken.None : cancellationToken).ConfigureAwait(false);
            return session;
        }
        finally
        {
            // Once this disconnect has the lock, the state it publishes is what refuses further sends.
            this.WithdrawDisconnectRequest(session);
        }
    }

    private async Task OnConnectionRemotelyDisconnectedAsync(ConnectionDisconnectedEventArgs e)
    {
        string logMessage = "Remote end closed connection; pending commands failed";
        await this.HandleConnectionDisconnectionAsync(static () => new WebDriverBiDiConnectionException("Remote end closed the connection"), logMessage, WebDriverBiDiLogLevel.Warn, "Remote end closed the connection").ConfigureAwait(false);
    }

    private async Task OnConnectionErrorAsync(ConnectionErrorEventArgs e)
    {
        Exception connectionError = e.Exception;
        WebDriverBiDiEventSource.RaiseEvent.ConnectionError(this.ConnectionId, this.ActiveSessionId, connectionError.Message);
        string logMessage = $"Connection error; pending commands failed: {connectionError.Message}";
        await this.HandleConnectionDisconnectionAsync(() => new WebDriverBiDiConnectionException($"Unexpected connection error: {connectionError.Message}", connectionError), logMessage, WebDriverBiDiLogLevel.Error, $"Connection error: {connectionError.Message}").ConfigureAwait(false);
    }

    /// <summary>
    /// Reads and processes the messages of a session's incoming message queue until the queue is closed.
    /// </summary>
    /// <param name="session">
    /// The session this reader is bound to, by the connect that scheduled it. Messages are read, counted, and
    /// resolved against this session for the life of the loop, never against whichever session is current: a
    /// reconnect that gives up waiting for this loop replaces the session while the loop is still draining the
    /// queue it started on, and a response must not complete one of the new session's commands with the
    /// previous session's result.
    /// </param>
    /// <returns>A task representing the asynchronous message-processing loop.</returns>
    private async Task ReadIncomingMessagesAsync(TransportSession session)
    {
        // Mark everything this loop runs or starts as belonging to its session, so that an error it
        // gives rise to, even one surfacing after a reconnect, is attributed to this session. The
        // value is scoped to this method's flow, and is restored when the method returns.
        this.sessionFlow.Value = session.ReaderFlow;

        // Dequeuing goes through the session rather than over the channel directly, so an
        // `await foreach` on ChannelReader.ReadAllAsync() is not available here: the pair of methods
        // this loop calls is what keeps the session's queued-message count accurate, and reading the
        // channel behind them would leave the count reporting messages that have already been handled.
        while (await session.WaitToDequeueMessageAsync().ConfigureAwait(false))
        {
            while (session.TryDequeueMessageForProcessing(out IncomingMessage? packet))
            {
                try
                {
                    await this.ProcessMessageAsync(packet, session.PendingCommands).ConfigureAwait(false);

                    // The message is disposed by now, but its kind was determined while it was
                    // processed and is retained, so it can still be read.
                    session.IncrementMessageReceivedCount(packet.MessageKind);
                }
                catch (Exception ex)
                {
                    await this.LogAsync($"Unexpected error in message processing loop: {ex.Message}", WebDriverBiDiLogLevel.Error).ConfigureAwait(false);
                    await this.CaptureSessionErrorAsync(UnhandledErrorKind.ProtocolError, ex, "Unexpected error in message processing loop").ConfigureAwait(false);
                }
            }
        }
    }

    // Reads the session's messages and then, for a session that ended because its connection was lost, reports
    // the loss, so that it follows every message received before it without holding up whoever reported the loss.
    // A reader that faults is returned as it is, with every exception, for the fault to be captured.
    private Task ProcessSessionMessagesAsync(TransportSession session)
    {
        return this.ReadIncomingMessagesAsync(session).ContinueWith(
            reading => reading.Status == TaskStatus.RanToCompletion && session.LostConnection is WebDriverBiDiConnectionException lostConnection ? this.ReportConnectionLostAsync(session, lostConnection) : reading,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default).Unwrap();
    }

    private async Task ReportConnectionLostAsync(TransportSession session, WebDriverBiDiConnectionException lostConnection)
    {
        // An observer's fault is attributed to the session that was lost.
        this.sessionFlow.Value = session.ReaderFlow;

        // A command is left here only if processing the reply it was kept for failed.
        session.PendingCommands.FailAllPendingCommands(() => new WebDriverBiDiConnectionException(lostConnection.Message, lostConnection));
        if (this.session != session)
        {
            // A reconnect that gave up waiting for this reader has replaced the session. An observer told of the
            // loss now would take the new session for the lost one.
            await this.LogAsync($"The loss of the connection of session {session.Id} is not reported, because a new session has begun: {lostConnection.Message}", WebDriverBiDiLogLevel.Warn).ConfigureAwait(false);
            return;
        }

        await this.connectionLostEventSource.NotifyObserversAsync(new ConnectionLostEventArgs(lostConnection)).ConfigureAwait(false);
    }

    /// <summary>
    /// Tears down the session after the connection is lost, failing every pending command whose reply was not
    /// received before the loss.
    /// </summary>
    /// <param name="connectionExceptionFactory">
    /// Creates the exception describing the loss. It is invoked once per pending command, because an
    /// exception completing more than one command is rethrown on each awaiting caller and every such
    /// rethrow appends to the one object's stack trace.
    /// </param>
    /// <param name="logMessage">The message to log for the loss.</param>
    /// <param name="logLevel">The level to log it at.</param>
    /// <param name="stopReason">The reason the session ended, raised with the <c>TransportStopped</c> event.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    private async Task HandleConnectionDisconnectionAsync(Func<WebDriverBiDiConnectionException> connectionExceptionFactory, string logMessage, WebDriverBiDiLogLevel logLevel, string stopReason)
    {
        // Fast-path: if already disconnected, no work to do.
        // Prevents deadlock when connection error occurs during DisconnectAsync.
        //
        // Reading the state and recording a mid-attempt loss under the lock ConnectAsync publishes
        // Connected with orders this against that: the loss either lands in time to fail the attempt,
        // or finds the session published and is torn down below. The lock is released before the
        // teardown waits for the connection, so one is never held while waiting on the other.
        TransportState stateAtNotification;
        lock (this.connectionStateLock)
        {
            stateAtNotification = this.State;
            if (stateAtNotification == TransportState.Connecting)
            {
                // The loss arrived while a connect attempt is still in flight, so there is no session to
                // tear down yet. Record the cause for ConnectAsync to fail the attempt with.
                Interlocked.CompareExchange(ref this.connectionLostWhileConnecting, connectionExceptionFactory(), null);
            }
        }

        if (stateAtNotification != TransportState.Connected)
        {
            return;
        }

        // This method is running on the connection's receive loop. If DisconnectAsync
        // already holds the lock, it will await this loop, so waiting for the lock
        // unconditionally is a cycle. Race the wait against DisconnectAsync's ownership
        // signal instead.
        Task disconnectOwnershipTask = Interlocked.CompareExchange(ref this.disconnectOwnedSignal, null!, null!).Task;
        if (disconnectOwnershipTask.IsCompleted)
        {
            return;
        }

        Task lockAcquisitionTask = this.AcquireConnectionLockAsync(CancellationToken.None);
        Task firstCompletedTask = await Task.WhenAny(lockAcquisitionTask, disconnectOwnershipTask).ConfigureAwait(false);
        if (firstCompletedTask != lockAcquisitionTask)
        {
            // DisconnectAsync owns the teardown. The wait left outstanding here is settled by the
            // helper, which hands the lock back if the wait is granted and leaves it alone if the
            // wait is abandoned instead.
            _ = this.ReleaseConnectionLockWhenAcquiredAsync(lockAcquisitionTask);
            return;
        }

        // Task.WhenAny reports the first task to complete, and an abandoned wait has completed, so
        // awaiting the acquisition is what tells a granted access from an abandoned one. Neither the
        // teardown nor the release below may run without the access.
        try
        {
            await lockAcquisitionTask.ConfigureAwait(false);
        }
        catch (WebDriverBiDiTimeoutException)
        {
            // Tearing down without the access could interleave with a reconnect and close the
            // pending commands of a session this loss has nothing to do with. The loss still
            // surfaces, just not immediately: the connection is closed, so pending commands end at
            // their own timeouts and the next send fails.
            await this.LogAsync($"Timed out after {this.ConnectionLockTimeout} waiting for exclusive access to the connection to handle a connection loss; the transport was left connected and its pending commands left to time out. Stop the transport to tear the session down.", WebDriverBiDiLogLevel.Warn).ConfigureAwait(false);
            return;
        }

        try
        {
            // Only process if we were connected (or thought we were).
            // If we're still in DisconnectAsync, we'll run after it releases the lock,
            // so we'll see the correct post-connect state.
            // Marking the transport as disconnected makes subsequent SendCommandAsync
            // calls fail immediately rather than queuing commands that can never
            // receive a response.
            if (!this.TryEndConnectedState())
            {
                return;
            }

            // Close the pending command collection and fail the in-flight commands that can no longer
            // be answered. A command whose reply is already queued is left for the reader to complete:
            // a remote end that answers a command and then closes, as for browser.close, has answered it.
            await this.PendingCommands.CloseAsync().ConfigureAwait(false);
            this.PendingCommands.FailPendingCommandsExcept(this.session.GetUnprocessedReplyCommandIds(), connectionExceptionFactory);

            // The reader reports the loss once it has drained the queue.
            this.session.LostConnection = connectionExceptionFactory();

            // Close the incoming message queue so that the reader task drains any
            // messages already received and then exits, rather than waiting forever on
            // a queue that will never be written to again. The reader is deliberately
            // not awaited here: this method runs on the connection's receive loop and
            // holds the connection lock, and an event handler still executing on the
            // reader may itself need that lock (e.g., to send a command, which will
            // fail because the transport is now disconnected). ConnectAsync waits for
            // the reader to finish before starting a new session.
            this.session.CloseMessageQueue();

            // Log appropriate statistics and information. The session ends here rather than in DisconnectAsync,
            // which a later stop reaches only by its fast path, so the events that close the session out are
            // raised here too.
            this.session.RaiseMessageStatisticsEvent(this.ConnectionId);
            WebDriverBiDiEventSource.RaiseEvent.ConnectionClosed(this.ConnectionId, this.ActiveSessionId);
            WebDriverBiDiEventSource.RaiseEvent.TransportStopped(this.ConnectionId, this.ActiveSessionId, stopReason);
            await this.LogAsync(logMessage, logLevel).ConfigureAwait(false);
        }
        finally
        {
            this.ReleaseConnectionLock();
        }
    }

    /// <summary>
    /// Hands the connection lock back once a wait that was left outstanding is granted, and does
    /// nothing if that wait is abandoned instead.
    /// </summary>
    /// <param name="lockAcquisitionTask">The outstanding wait for the connection lock.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <remarks>
    /// The wait is the one <see cref="HandleConnectionDisconnectionAsync"/> leaves outstanding when
    /// <see cref="DisconnectAsync(bool, CancellationToken)"/> wins the ownership race. Releasing an
    /// abandoned wait would raise the semaphore's count and let two operations hold the connection at
    /// once; awaiting it also observes the failure a discarded task would leave unobserved.
    /// </remarks>
    private async Task ReleaseConnectionLockWhenAcquiredAsync(Task lockAcquisitionTask)
    {
        try
        {
            await lockAcquisitionTask.ConfigureAwait(false);
        }
        catch (WebDriverBiDiTimeoutException)
        {
            return;
        }

        this.ReleaseConnectionLock();
    }

    private void LogMessageProcessingFault(Task faultedTask, object? state)
    {
        // Task.Exception is guaranteed non-null here because this continuation is
        // scheduled with OnlyOnFaulted; the null-forgiving operator is appropriate. The
        // reader is an async method, which faults with a single exception.
        Exception exception = faultedTask.Exception!.InnerExceptions[0];

        // Use EventSource rather than LogAsync to avoid the async path on this
        // fire-and-forget fault handler. Capture onto the unhandled-error pipeline
        // for symmetry with per-message failures in ReadIncomingMessagesAsync. The state is
        // always the session the reader was started for.
        TransportSession session = (TransportSession)state!;
        WebDriverBiDiEventSource.RaiseEvent.ProtocolError(this.ConnectionId, session.Id, exception.Message, "Message processing loop faulted");
        this.TryCaptureSessionError(session.Id, UnhandledErrorKind.ProtocolError, exception, "Message processing loop faulted");
    }

    private async Task<bool> ProcessCommandResponseMessageAsync(IncomingMessage packet, PendingCommandCollection pendingCommands)
    {
        if (packet.TryGetCommandId(out long responseId))
        {
            if (pendingCommands.RemovePendingCommand(responseId, out Command? executedCommand))
            {
                executedCommand.StopTiming();
                try
                {
                    JsonTypeInfo responseTypeInfo = this.GetResponseTypeInfo(executedCommand);
                    CommandResponseMessage response = packet.DeserializeCommandResponseMessage(responseTypeInfo);
                    CommandResult commandResult = response.Result;

                    // Extension properties live in two distinct places and are never merged: inside the
                    // result object (AdditionalData) and on the response envelope (AdditionalResponseProperties).
                    commandResult.AdditionalData = ConvertPayloadExtensionData(packet.CollectPayloadExtensionData("result", this.options.GetTypeInfo(commandResult.GetType())));
                    commandResult.AdditionalResponseProperties = response.AdditionalData;
                    if (this.IsLogLevelEnabled(WebDriverBiDiLogLevel.Debug))
                    {
                        await this.LogAsync($"Received result for command '{executedCommand.CommandName}' (command ID: {executedCommand.CommandId})", WebDriverBiDiLogLevel.Debug).ConfigureAwait(false);
                    }

                    // A command whose caller gave up first has already reported that as its outcome.
                    if (executedCommand.SetResult(commandResult))
                    {
                        WebDriverBiDiEventSource.RaiseEvent.CommandCompleted(this.ConnectionId, this.CurrentSessionId, responseId, executedCommand.CommandName, executedCommand.ElapsedMilliseconds);
                    }
                }
                catch (Exception ex)
                {
                    if (executedCommand.SetException(new WebDriverBiDiSerializationException(DescribeResponseFailure(packet), ex)))
                    {
                        WebDriverBiDiEventSource.RaiseEvent.CommandError(this.ConnectionId, this.CurrentSessionId, responseId, executedCommand.CommandName, ErrorCode.UnsetErrorCode, "invalid response json", "Command response could not be deserialized");
                    }
                }

                return true;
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
                    await this.CaptureSessionErrorAsync(UnhandledErrorKind.UnexpectedError, new WebDriverBiDiProtocolException($"Received {result.ErrorCode} ('{result.ErrorType}') error {commandIdDescription}: {result.ErrorMessage}", result), $"Received error {commandIdDescription}").ConfigureAwait(false);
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
            await this.CaptureSessionErrorAsync(UnhandledErrorKind.ProtocolError, ex, $"Invalid JSON in protocol error response: {messageString}").ConfigureAwait(false);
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
            await this.CaptureSessionErrorAsync(UnhandledErrorKind.ProtocolError, ex, $"Invalid JSON in event message: {messageString}").ConfigureAwait(false);
            WebDriverBiDiEventSource.RaiseEvent.ProtocolError(this.ConnectionId, this.CurrentSessionId, ex.Message, TruncateMessage(messageString, 100));

            // The message was recognized as a registered event; its malformed payload has
            // been captured as a protocol error above, so the message is handled and must
            // not additionally be reported as an unknown message by the caller.
            return true;
        }
    }

    /// <summary>
    /// Captures an unhandled error for the session it arose in, or discards it, with a warning, if that
    /// session has ended.
    /// </summary>
    /// <param name="errorType">The <see cref="UnhandledErrorKind"/> describing the type of error.</param>
    /// <param name="ex">The exception thrown for the error.</param>
    /// <param name="terminalReason">The reason for terminating the session, if the error is a terminal error.</param>
    /// <param name="logIfDiscarded"><see langword="false"/> to discard the error without the warning, for the failure of a log observer.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <remarks>
    /// An error that arises while a session's reader processes a message, or in a handler the reader ran
    /// or started, belongs to that session, which the reader placed in the asynchronous flow. Once a reconnect has replaced that session, its errors can no longer be thrown
    /// by stopping it or terminate it, and collecting them would attribute them to a session they do not
    /// belong to, so they are logged instead. An error arising in no reader's flow, such as the failure
    /// of an observer of the connection's own events, is attributed to the current session.
    /// </remarks>
    private async Task CaptureSessionErrorAsync(UnhandledErrorKind errorType, Exception ex, string terminalReason, bool logIfDiscarded = true)
    {
        string originSessionId = this.CurrentSessionId;
        if (!this.TryCaptureSessionError(originSessionId, errorType, ex, terminalReason) && logIfDiscarded)
        {
            await this.LogAsync($"Discarded {errorType} error from session {originSessionId}, which has ended; it is not collected by the current session: {ex.Message}", WebDriverBiDiLogLevel.Warn).ConfigureAwait(false);
        }
    }

    private bool TryCaptureSessionError(string originSessionId, UnhandledErrorKind errorType, Exception ex, string terminalReason)
    {
        lock (this.sessionErrorLock)
        {
            if (originSessionId != this.session.Id)
            {
                return false;
            }

            this.CaptureUnhandledError(errorType, ex, terminalReason);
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

    private async Task LogAsync(string message, WebDriverBiDiLogLevel level)
    {
        if (!this.IsLogLevelEnabled(level))
        {
            return;
        }

        await this.NotifyLogMessageObserversAsync(new LogMessageEventArgs(message, level, LoggerComponentName)).ConfigureAwait(false);
    }

    private async Task NotifyLogMessageObserversAsync(LogMessageEventArgs e)
    {
        // An observer that fails later does so for the session that was current when the message was raised.
        this.sessionFlow.Value ??= this.session.OperationFlow;

        // A failing log observer is reported by the observer itself, through the event's reporter, so it
        // does not propagate into whatever operation happened to emit the log message, and is governed by
        // EventHandlerExceptionBehavior like any other observer. ReportEventObserverErrorAsync logs nothing
        // for the failure of a log observer, so reporting such a failure cannot recurse.
        await this.logMessageEventSource.NotifyObserversAsync(e).ConfigureAwait(false);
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

    /// <summary>
    /// Throws the errors collected by a session that has already ended, once its reader has finished: after a
    /// connection loss or a canceled disconnect, the reader goes on processing the messages already received.
    /// </summary>
    /// <param name="throwCollectedExceptions"><see langword="true"/> to throw any collected exceptions; <see langword="false"/> to do nothing.</param>
    /// <param name="callerFlow">What the flow that called the disconnect works for.</param>
    /// <param name="cancellationToken">A token that ends the wait early, leaving the collected errors in place.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    private async Task SurfaceCollectedExceptionsAsync(bool throwCollectedExceptions, SessionFlow? callerFlow, CancellationToken cancellationToken)
    {
        if (!throwCollectedExceptions)
        {
            return;
        }

        // In the flow of the session's own reader, the reader may be waiting for the caller.
        TransportSession endedSession = this.session;
        if (endedSession.IsMessageQueueProcessingStarted && callerFlow != endedSession.ReaderFlow)
        {
            Task messageQueueProcessingTask = endedSession.MessageQueueProcessingTask;
            await this.WaitForSessionTaskAsync(messageQueueProcessingTask, this.ShutdownTimeout, "Timed out waiting for message processing to complete after the session ended", cancellationToken).ConfigureAwait(false);
            if (!messageQueueProcessingTask.IsCompleted)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }
        }

        // A reconnect during the wait has discarded the ended session's errors. Any collected now belong to the
        // new session.
        lock (this.sessionErrorLock)
        {
            if (this.session == endedSession)
            {
                this.ThrowCollectedExceptions();
            }
        }
    }

    // Each error is removed as it is thrown, so that one that arises later is left for a later disconnect, or disposal.
    private void ThrowCollectedExceptions()
    {
        if (this.UnhandledErrors.TryTakeExceptions(TransportErrorBehavior.Collect, out IList<Exception> collectedExceptions))
        {
            throw this.CreateTerminationException(collectedExceptions, TransportErrorBehavior.Collect);
        }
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

    private async Task ReportEventObserverErrorAsync(EventObserverErrorInfo errorInfo)
    {
        // A failure in an observer of OnEventHandlerErrorOccurred itself must not be reported
        // by re-raising OnEventHandlerErrorOccurred: that would invoke the same failing
        // observer again, and for an asynchronously faulting observer would produce an
        // unbounded feedback loop of error events. Capture such a failure without notifying
        // the event that produced it.
        bool notifyObservers = errorInfo.ObservableEventName != EventHandlerErrorOccurredEventName;
        await this.ReportEventObserverErrorAsync(errorInfo, notifyObservers).ConfigureAwait(false);
    }

    /// <summary>
    /// What an asynchronous flow works for. A session has one instance for its reader's flow, and another for
    /// everything else, because only the reader's flow can be what a disconnect would wait for.
    /// </summary>
    private sealed class SessionFlow
    {
        public SessionFlow(string sessionId)
        {
            this.SessionId = sessionId;
        }

        public string SessionId { get; }
    }

    /// <summary>
    /// The state of one session of the transport: the queue of messages received on its connection,
    /// its pending commands, and its message statistics.
    /// </summary>
    /// <remarks>
    /// Each call to <see cref="ConnectAsync"/> installs a new session rather than resetting shared state,
    /// and the reader and the producer of incoming messages each capture the session they operate on. A
    /// reader still draining a previous session after a reconnect therefore resolves, counts, and reports
    /// against that session alone, and nothing it does is attributed to the new one.
    /// </remarks>
    private sealed class TransportSession
    {
        private readonly Channel<IncomingMessage> messageChannel;
        private readonly Task previousMessageQueueProcessingTask;
        private readonly Queue<IncomingMessage> queuedMessages = new();

        // Held while a message is taken from the queue and parsed, and while the queued messages are parsed, so that no
        // message is parsed twice at once. It is taken before queueLock.
        private readonly object processingLock = new();

        // Held only to change or copy the queue. The receive loop waits for it, so nothing is parsed under it.
        private readonly object queueLock = new();
        private Task? messageQueueProcessingTask;
        private long? processingReplyCommandId;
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
        /// <param name="previousMessageQueueProcessingTask">
        /// The message-processing task of the session this one replaces, which this session reports as its own
        /// until it starts processing; see <see cref="MessageQueueProcessingTask"/>.
        /// </param>
        public TransportSession(uint maxTrackedCanceledCommands, Task previousMessageQueueProcessingTask)
        {
            this.ReaderFlow = new SessionFlow(this.Id);
            this.OperationFlow = new SessionFlow(this.Id);
            this.PendingCommands = new PendingCommandCollection(maxTrackedCanceledCommands);
            this.previousMessageQueueProcessingTask = previousMessageQueueProcessingTask;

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
        /// Gets the flow of this session's reader and of the handlers it runs.
        /// </summary>
        public SessionFlow ReaderFlow { get; }

        /// <summary>
        /// Gets the flow of an operation on this session.
        /// </summary>
        public SessionFlow OperationFlow { get; }

        /// <summary>
        /// Gets a task that completes once this session's queue has been closed and every
        /// message queued on it has been dequeued.
        /// </summary>
        public Task QueueReadCompletionTask => this.messageChannel.Reader.Completion;

        /// <summary>
        /// Gets the pending commands of this session.
        /// </summary>
        /// <remarks>
        /// A response is resolved against the commands of the session on whose connection it arrived,
        /// so a reader still draining this session after a reconnect cannot complete a command of the new
        /// session. The collection remains usable for that purpose after the session ends: closing it
        /// stops only the addition of commands, and disposing it releases only the lock that guards
        /// addition.
        /// </remarks>
        public PendingCommandCollection PendingCommands { get; }

        /// <summary>
        /// Gets the number of messages queued on this session that have not yet been dequeued.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The count belongs to this session alone, which is what keeps it accurate across a
        /// reconnect: a reader still draining a previous session cannot decrement the current one.
        /// </para>
        /// <para>
        /// This counter is used solely for observability, through
        /// <see cref="IncomingQueueDepth"/>; it does not affect correctness.
        /// </para>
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
        /// Gets a value indicating whether processing of this session's message queue has been started.
        /// </summary>
        /// <remarks>
        /// True from the moment <see cref="StartMessageQueueProcessing"/> is called, and never cleared,
        /// because a session is never reused. A reader still working through its queue owns those messages
        /// even after the transport has moved on, so only a queue no reader ever ran over is drained.
        /// </remarks>
        public bool IsMessageQueueProcessingStarted => this.messageQueueProcessingTask is not null;

        /// <summary>
        /// Gets the task that must finish before the processing of a later session's queue begins: this
        /// session's own message-processing task once it has started one, and until then, the task of the
        /// session it replaced.
        /// </summary>
        /// <remarks>
        /// A session whose connect attempt failed never starts processing, but the reader of an earlier
        /// session may still be running, having outlived the wait for it. Reporting that reader here means
        /// the next connect, or disposal, waits for it again rather than forgetting it. The first session
        /// has no predecessor, and reports a completed task.
        /// </remarks>
        public Task MessageQueueProcessingTask => this.messageQueueProcessingTask ?? this.previousMessageQueueProcessingTask;

        /// <summary>
        /// Gets or sets the exception describing the loss of this session's connection, set before its queue is
        /// closed when the connection ended without the client stopping it, and <see langword="null"/> otherwise.
        /// </summary>
        public WebDriverBiDiConnectionException? LostConnection { get; set; }

        /// <summary>
        /// Gets or sets the number of disconnects waiting to end this session. Guarded by <see cref="sendInterruptionLock"/>.
        /// </summary>
        public int DisconnectRequestCount { get; set; }

        /// <summary>
        /// Gets a task that completes once nothing holds this session. Guarded by <see cref="sendInterruptionLock"/>.
        /// </summary>
        public Task HoldsReleased { get; private set; } = Task.CompletedTask;

        /// <summary>
        /// Keeps a new session from replacing this one until the source returned is completed, for an operation that
        /// acts on this session without the connection lock. Called with <see cref="sendInterruptionLock"/> held.
        /// </summary>
        /// <returns>The source that releases the hold.</returns>
        public TaskCompletionSource<int> Hold()
        {
            TaskCompletionSource<int> hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
            this.HoldsReleased = Task.WhenAll(this.HoldsReleased, hold.Task);
            return hold;
        }

        /// <summary>
        /// Starts processing this session's message queue.
        /// </summary>
        /// <param name="processor">The loop that dequeues and processes the session's messages.</param>
        /// <returns>The task running <paramref name="processor"/>.</returns>
        /// <remarks>
        /// The task is recorded as it is scheduled, on the calling thread, so the session reports processing
        /// as started even before the loop begins to run; the connect installing the next session therefore
        /// cannot observe this one as unread merely because its reader has not yet run.
        /// </remarks>
        public Task StartMessageQueueProcessing(Func<Task> processor)
        {
            this.messageQueueProcessingTask = Task.Run(processor, CancellationToken.None);
            return this.messageQueueProcessingTask;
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
        /// Dequeues the next message queued on this session, if one is available now.
        /// </summary>
        /// <param name="message">When this method returns <see langword="true"/>, the message dequeued.</param>
        /// <returns><see langword="true"/> if a message was dequeued; otherwise, <see langword="false"/>.</returns>
        public bool TryDequeueMessage([NotNullWhen(true)] out IncomingMessage? message)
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
                if (!this.TryDequeueMessage(out message))
                {
                    return false;
                }

                this.processingReplyCommandId = GetReplyCommandId(message);
                return true;
            }
        }

        /// <summary>
        /// Gets the IDs of the commands whose replies have been received but not yet processed. The messages
        /// stay queued, in order.
        /// </summary>
        /// <param name="isTimeoutElapsed">Whether to end the search early, asked before each message, or <see langword="null"/> to search every message.</param>
        /// <returns>The command IDs found.</returns>
        public HashSet<long> GetUnprocessedReplyCommandIds(Func<bool>? isTimeoutElapsed = null)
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
                    if (isTimeoutElapsed?.Invoke() == true)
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
        /// Closes this session's queue, so that no further messages can be queued on it. Messages
        /// already queued remain available to be dequeued. Closing a queue that is already closed
        /// does nothing.
        /// </summary>
        public void CloseMessageQueue()
        {
            this.messageChannel.Writer.TryComplete();
        }

        /// <summary>
        /// Closes this session's queue to further writes and disposes everything still buffered in it.
        /// </summary>
        /// <returns>The number of buffered messages that were discarded.</returns>
        /// <remarks>
        /// Used when a session is abandoned without a reader ever having run over its queue: what a failed
        /// connect attempt leaves behind, and what an adopted connection leaves behind when it delivers
        /// before the first connect. Each buffered <see cref="IncomingMessage"/> owns a pooled buffer
        /// that only its disposal returns, and dequeuing each one keeps <see cref="QueuedMessageCount"/>, and
        /// through it <see cref="IncomingQueueDepth"/>, from going on reporting messages that no longer
        /// exist. Closing the queue first means a late arrival from a receive loop that has not yet
        /// unwound fails to be queued and is disposed by the producer, rather than being added to a queue
        /// that nothing will drain again.
        /// </remarks>
        public int DrainMessageQueue()
        {
            int discardedMessageCount = 0;
            this.CloseMessageQueue();
            while (this.TryDequeueMessage(out IncomingMessage? bufferedMessage))
            {
                bufferedMessage.Dispose();
                discardedMessageCount++;
            }

            return discardedMessageCount;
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

        private static long? GetReplyCommandId(IncomingMessage message)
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
    }
}
