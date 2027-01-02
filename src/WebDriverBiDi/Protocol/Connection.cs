// <copyright file="Connection.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Protocol;

using System.Buffers;
using System.Runtime.ExceptionServices;
using WebDriverBiDi.Internal;

/// <summary>
/// Represents a connection to a WebDriver BiDi remote end.
/// </summary>
/// <remarks>
/// <para>
/// The <see cref="Connection"/> class is an abstract base class that defines the contract for
/// transport-layer communication with a browser. It is wrapped by the <see cref="Transport"/> class,
/// which handles protocol-level concerns like JSON serialization and command/response correlation.
/// </para>
/// <para>
/// Most users will never need to interact with <see cref="Connection"/> objects directly.
/// The <see cref="BiDiDriver"/> class manages connections automatically. Custom connection
/// implementations are only needed for specialized transport mechanisms.
/// </para>
/// <para>
/// Available implementations:
/// <list type="bullet">
/// <item><term><see cref="WebSocketConnection"/></term><description>Standard WebSocket transport (recommended for all scenarios)</description></item>
/// <item><term><see cref="PipeConnection"/></term><description>Anonymous pipes transport (specialized for high-performance local Chromium automation)</description></item>
/// </list>
/// </para>
/// <para>
/// <see cref="StartAsync"/>, <see cref="StopAsync"/>, <see cref="SendDataAsync"/> and <see cref="DisposeAsync"/> are implemented by
/// this class and are not overridable: the sequence each performs is the same for every transport, and
/// several of its steps are only correct in a particular order. A derived class supplies the
/// transport-specific parts of them:
/// <list type="bullet">
/// <item><term><see cref="ResolveConnectionString"/></term><description>Interprets the connection string, rejecting a value this transport could never connect to. Optional; the default accepts every value</description></item>
/// <item><term><see cref="StartConnectionAsync"/></term><description>Establishes the connection</description></item>
/// <item><term><see cref="StopConnectionAsync"/></term><description>Whatever this transport must exchange with the remote end to close by agreement</description></item>
/// <item><term><see cref="SendConnectionDataAsync"/></term><description>Writes one message to the transport</description></item>
/// <item><term><see cref="ReceiveDataAsync"/></term><description>The receive loop, started once the connection is established</description></item>
/// <item><term><see cref="DisposeAsyncCore"/></term><description>Releases the resources the derived class owns</description></item>
/// <item><term><see cref="IsConnectionOpen"/></term><description>Reports whether the transport-specific connection is open</description></item>
/// </list>
/// </para>
/// <para>
/// <see cref="IsActive"/> is implemented by this class as well. A connection is active only while it is open and its
/// receive loop has neither ended nor reported that it ended. It reports its end by calling
/// <see cref="NotifyRemoteDisconnectedObserversAsync"/> or <see cref="NotifyConnectionErrorObserversAsync"/>.
/// </para>
/// <para>
/// A derived class raises this class's events only through the methods that keep each event consistent with the
/// state of the connection: <see cref="NotifyDataReceivedObserverAsync(MessageBuffer)"/>, or its overload taking
/// pooled memory directly, for <see cref="OnDataReceived"/>; <see cref="LogAsync(string, WebDriverBiDiLogLevel)"/>
/// for <see cref="OnLogMessage"/>; and the two notification methods above for <see cref="OnRemoteDisconnected"/>
/// and <see cref="OnConnectionError"/>. The events are not exposed for raising in any other way, so no
/// implementation can deliver a message without transferring its memory, log a message that
/// <see cref="LogLevel"/> excludes, or report the end of its receive loop and leave the connection active.
/// </para>
/// <para>
/// A connection serves one session, and is then closed for good. Every stop and every disposal joins the one close,
/// which limits how long it waits for the methods of a derived class: see <see cref="StopAsync"/>.
/// </para>
/// <para>
/// Thread safety: every public member can be used from several threads at once.
/// </para>
/// </remarks>
public abstract class Connection : IAsyncDisposable
{
    /// <summary>
    /// Gets the component name for this class to use in log messages.
    /// </summary>
    public const string LoggerComponentName = "Connection";

    /// <summary>
    /// The prefix for logging message content during a send operation.
    /// </summary>
    protected const string LogSendMessagePrefix = "SEND >>> ";

    /// <summary>
    /// The prefix for logging message content during a receive operation.
    /// </summary>
    protected const string LogReceiveMessagePrefix = "RECV <<< ";

    // Default buffer size is 2^20 bytes, or 1MB.
    private const int BufferSizeInBytes = 1 << 20;
    private const string DataReceivedEventName = "connection.dataReceived";
    private const string LogMessageEventName = "connection.logMessage";
    private const string ConnectionErrorEventName = "connection.connectionError";
    private const string RemoteDisconnectedEventName = "connection.remoteDisconnected";
    private const string StoppingEventName = "connection.stopping";

    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    // Each event is raised only through the method that keeps what it reports consistent with the connection's own
    // state: NotifyDataReceivedObserverAsync transfers ownership of the message's pooled memory, and returns it
    // when nothing takes it; LogAsync applies LogLevel; and NotifyConnectionErrorObserversAsync and
    // NotifyRemoteDisconnectedObserversAsync record that the receive loop ended before notifying anyone. Exposing
    // the events themselves to derived classes would let an implementation skip that work, which is how a
    // connection whose receive loop had ended once went on reporting itself active.
    private readonly ObservableEventSource<ConnectionDataReceivedEventArgs> dataReceivedEventSource = new(DataReceivedEventName, 1);
    private readonly ObservableEventSource<ConnectionErrorEventArgs> connectionErrorEventSource = new(ConnectionErrorEventName);
    private readonly ObservableEventSource<ConnectionDisconnectedEventArgs> remoteDisconnectedEventSource = new(RemoteDisconnectedEventName);
    private readonly ObservableEventSource<LogMessageEventArgs> logMessageEventSource = new(LogMessageEventName);
    private readonly ObservableEventSource<ConnectionDisconnectedEventArgs> stoppingEventSource = new(StoppingEventName);

    // Guards the fields below it, up to the timeouts. Nothing is awaited, and no code of a derived class or an observer
    // is called, while it is held.
    private readonly object stateLock = new();

    // Completes when the connection is closed.
    private readonly TaskCompletionSource<int> closedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // None of these is ever disposed: a call that was given up may still use its token. None holds a timer or a wait handle.
    private readonly CancellationTokenSource connectionCancellationTokenSource = new();

    // Ends the part of a close that waits for the remote end.
    private readonly CancellationTokenSource agreementCancellationTokenSource = new();

    // Canceled with the connection's source, and also when the connection is lost.
    private readonly CancellationTokenSource sendCancellationTokenSource;

    private ConnectionState state = ConnectionState.New;
    private bool isLossReported;
    private int deliveriesInProgress;

    // Completes when StartConnectionAsync has returned or thrown.
    private TaskCompletionSource<int>? openingCallEnded;

    // Completes when the call of SendConnectionDataAsync in progress has ended, and is null when there is none.
    private TaskCompletionSource<int>? sendCallEnded;

    // Set by a close that waits for the deliveries in progress to end.
    private TaskCompletionSource<int>? deliveriesEnded;

    // Completes when the receive loop has ended, and an end that it didn't report has been reported on its behalf.
    private Task receiveLoopCompletion = Task.CompletedTask;

    private TimeSpan startupTimeout = DefaultTimeout;
    private TimeSpan shutdownTimeout = DefaultTimeout;
    private TimeSpan dataTimeout = DefaultTimeout;

    // Note: Interlocked operations provide necessary memory barriers; volatile keyword not required
    private int isDisposedFlag;

    /// <summary>
    /// Initializes a new instance of the <see cref="Connection"/> class.
    /// </summary>
    /// <remarks>
    /// The connection starts with a reporter for failures of observers of its events that records each
    /// failure as the <see cref="WebDriverBiDiEventSource.EventHandlerError"/> event. A <see cref="Transport"/>
    /// replaces it with its own. A failing observer therefore never fails a connection
    /// operation, even for a connection used without a <see cref="Transport"/>.
    /// </remarks>
    protected Connection()
    {
        this.sendCancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(this.connectionCancellationTokenSource.Token);
        this.SetObserverErrorReporter(this.RecordObserverError);
    }

    private enum ConnectionState
    {
        New,
        Opening,
        Active,
        Lost,
        Closing,
        Closed,
    }

    /// <summary>
    /// Gets a value indicating whether this connection is active: open, and still read by its receive loop.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A connection is active when <see cref="IsConnectionOpen"/> reports that the transport-specific connection
    /// is open, it has not been stopped, and its receive loop is still running. The receive loop is the only
    /// reader a connection has, so a connection whose loop has ended cannot receive the response to anything
    /// sent on it, even while the connection itself is still open. Such a connection reports itself inactive: from the moment the loop reports its end, by calling
    /// <see cref="NotifyRemoteDisconnectedObserversAsync"/> or <see cref="NotifyConnectionErrorObserversAsync"/>,
    /// before any observer is notified; and in any case once the loop has returned or thrown, whether or not it
    /// reported anything. A loop can return without reporting when a stop cancels it while the transport-specific
    /// channel goes on reporting itself open, for example a socket whose close handshake the remote end never
    /// answered.
    /// </para>
    /// <para>
    /// This matters most to <see cref="Transport.ConnectAsync"/>, which adopts an active connection rather than
    /// starting it. A connection that reported itself active after its loop ended would be adopted, and no command
    /// sent on it would ever be answered.
    /// </para>
    /// </remarks>
    // The receive loop is recorded in the same step that makes the connection active, so its task is not null then.
    public bool IsActive => this.State == ConnectionState.Active && !this.DataReceiveTask!.IsCompleted && this.IsChannelOpen;

    /// <summary>
    /// Gets a value indicating the kind of data transport used by this connection.
    /// </summary>
    public abstract ConnectionKind ConnectionKind { get; }

    /// <summary>
    /// Gets the buffer size for communication used by this connection.
    /// </summary>
    public int BufferSize { get; } = BufferSizeInBytes;

    /// <summary>
    /// Gets the ID of this <see cref="Connection"/>.
    /// </summary>
    public string Id { get; } = Guid.NewGuid().ToString();

    /// <summary>
    /// Gets or sets the string naming the remote end this connection is connected to. For a
    /// <see cref="WebSocketConnection"/> this is the WebSocket URL. A <see cref="PipeConnection"/> does not
    /// interpret the value at all -- the anonymous pipes it uses are its own -- so the string only labels
    /// the session there.
    /// </summary>
    public string ConnectionString { get; protected set; } = string.Empty;

    /// <summary>
    /// Gets or sets the value of the timeout to wait before throwing an error when starting up the connection.
    /// </summary>
    /// <remarks>
    /// The timeout is a single budget for the whole of startup: it bounds each individual connection
    /// attempt as well as the retries between them, so a remote end that accepts slowly is cut off at
    /// the deadline rather than allowed to complete late. Name resolution and address fallback (for
    /// example <c>localhost</c> resolving to an IPv6 address first) count against the budget, so avoid
    /// sub-second values when connecting by host name.
    /// <para>
    /// Because the startup budget is computed by subtracting elapsed time, it must be a finite value;
    /// <see cref="Timeout.InfiniteTimeSpan"/> is not permitted.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when the value is negative, is <see cref="Timeout.InfiniteTimeSpan"/>, or exceeds the
    /// maximum timer duration supported by the runtime.
    /// </exception>
    public TimeSpan StartupTimeout
    {
        get
        {
            return this.startupTimeout;
        }

        set
        {
            if (!TimeoutUtilities.IsValidTimeout(value, allowInfinite: false))
            {
                throw new ArgumentOutOfRangeException(nameof(value), TimeoutUtilities.GetInvalidTimeoutMessage("Startup timeout", allowInfinite: false));
            }

            this.startupTimeout = value;
        }
    }

    /// <summary>
    /// Gets or sets the value of the timeout that bounds each of the two parts of closing the connection.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The first part closes the connection by agreement with the remote end, such as with a WebSocket close handshake. The second
    /// cancels <see cref="ConnectionCancellationToken"/>, and waits for the receive loop and for any other call that has not
    /// returned. A close therefore takes at most two such periods.
    /// </para>
    /// <para>
    /// A wait that reaches its limit does not throw. It raises a <see cref="WebDriverBiDiLogLevel.Warn"/> message on
    /// <see cref="OnLogMessage"/>, and the close goes on.
    /// </para>
    /// <para>
    /// This also bounds the wait for a start that has been canceled, or has reached <see cref="StartupTimeout"/>, when
    /// <see cref="StartConnectionAsync"/> does not return promptly.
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
    /// Gets or sets the value of the timeout to wait for exclusive access when sending data over the connection.
    /// It bounds only that wait, not the send itself and not any receive.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when the value is negative (other than <see cref="Timeout.InfiniteTimeSpan"/>) or exceeds
    /// the maximum timer duration supported by the runtime.
    /// </exception>
    public TimeSpan DataTimeout
    {
        get
        {
            return this.dataTimeout;
        }

        set
        {
            if (!TimeoutUtilities.IsValidTimeout(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value), TimeoutUtilities.GetInvalidTimeoutMessage("Data timeout"));
            }

            this.dataTimeout = value;
        }
    }

    /// <summary>
    /// Gets or sets the minimum <see cref="WebDriverBiDiLogLevel"/> at which this connection raises
    /// <see cref="OnLogMessage"/>. Messages below this level are never built or raised. Defaults to
    /// <see cref="WebDriverBiDiLogLevel.Info"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is the single setting for the whole log pipeline: <see cref="Transport.LogLevel"/> and
    /// <see cref="ITransportConfiguration.LogLevel"/>, reached from
    /// <see cref="BiDiDriver.TransportConfiguration"/>, read and write this property, so setting it on
    /// any of the three sets it for all of them.
    /// </para>
    /// <para>
    /// The default excludes the two most voluminous levels. Every message this connection sends and
    /// receives is logged at <see cref="WebDriverBiDiLogLevel.Trace"/>, and each such message is decoded
    /// from UTF-8 into a string only when that level is enabled, so raising the level to
    /// <see cref="WebDriverBiDiLogLevel.Trace"/> to inspect protocol traffic also opts in to that cost.
    /// <see cref="WebDriverBiDiLogLevel.Off"/> suppresses every message, including
    /// <see cref="WebDriverBiDiLogLevel.Fatal"/>; it is only meaningful here, and is never the level of a
    /// message that is raised.
    /// </para>
    /// </remarks>
    public WebDriverBiDiLogLevel LogLevel { get; set; } = WebDriverBiDiLogLevel.Info;

    /// <summary>
    /// Gets an observable event that notifies when data is received from this connection.
    /// </summary>
    /// <remarks>
    /// Due to the shared-memory nature of the data received, one, and only one,
    /// <see cref="EventObserver{ConnectionDataReceivedEventArgs}"/> can be observing this
    /// event at a time. Attempting to connect a second observer will throw an exception.
    /// </remarks>
    public ObservableEvent<ConnectionDataReceivedEventArgs> OnDataReceived => this.dataReceivedEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies when a communication error occurs on this connection.
    /// </summary>
    public ObservableEvent<ConnectionErrorEventArgs> OnConnectionError => this.connectionErrorEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies when the remote end gracefully closes this connection.
    /// </summary>
    public ObservableEvent<ConnectionDisconnectedEventArgs> OnRemoteDisconnected => this.remoteDisconnectedEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies when a log message is written.
    /// </summary>
    /// <remarks>
    /// The messages of this connection, and of the <see cref="Transport"/> and <see cref="BiDiDriver"/> that use it, are
    /// delivered one at a time and in order, in the background. Nothing that logs a message waits for an observer.
    /// </remarks>
    public ObservableEvent<LogMessageEventArgs> OnLogMessage => this.logMessageEventSource.Event;

    /// <summary>
    /// Gets the queue that delivers the diagnostic events of this connection, and of the transport and driver using it.
    /// </summary>
    internal DiagnosticEventQueue DiagnosticEvents { get; } = new();

    /// <summary>
    /// Gets an observable event that notifies when an active connection begins to close because it was stopped or disposed,
    /// so that its <see cref="Transport"/> learns of a stop that it did not ask for. Nothing waits for its observers.
    /// </summary>
    internal ObservableEvent<ConnectionDisconnectedEventArgs> OnStopping => this.stoppingEventSource.Event;

    /// <summary>
    /// Gets a value indicating whether this connection has been lost, or has begun to close, and so can never be used again.
    /// </summary>
    internal bool HasEnded => this.State >= ConnectionState.Lost;

    /// <summary>
    /// Gets a value indicating whether this connection has been disposed.
    /// </summary>
    protected bool IsDisposed => Interlocked.CompareExchange(ref this.isDisposedFlag, 0, 0) == 1;

    /// <summary>
    /// Gets a value indicating whether the transport-specific connection is open.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is the transport-specific part of <see cref="IsActive"/>, which also requires that the receive loop
    /// has not reported that it ended. An implementation reports only whether the underlying channel is open, and
    /// need not account for the receive loop at all.
    /// </para>
    /// <para>
    /// It must return at once, and must not throw.
    /// </para>
    /// </remarks>
    protected abstract bool IsConnectionOpen { get; }

    /// <summary>
    /// Gets or sets the <see cref="TimeProvider"/> whose clock measures this connection's timeouts:
    /// <see cref="StartupTimeout"/>, <see cref="ShutdownTimeout"/> and <see cref="DataTimeout"/>.
    /// Defaults to <see cref="TimeProvider.System"/>. A derived type may substitute another, for
    /// example to drive the timeouts with virtual time in a test.
    /// </summary>
    protected TimeProvider TimeProvider { get; set; } = TimeProvider.System;

    /// <summary>
    /// Gets a <see cref="SemaphoreSlim"/> to serialize sending data across the connection, ensuring sending data to be an atomic action.
    /// </summary>
    protected SemaphoreSlim DataSendSemaphore { get; } = new(1, 1);

    /// <summary>
    /// Gets the <see cref="Task"/> object representing the method that receives data from the connection, or
    /// <see langword="null"/> if that method has not been called.
    /// </summary>
    protected Task? DataReceiveTask { get; private set; }

    /// <summary>
    /// Gets the <see cref="CancellationToken"/> used to cancel the operations of this connection.
    /// </summary>
    /// <remarks>
    /// The token is canceled when the connection has been closed by agreement with the remote end, or that has reached its time
    /// limit, and at once if the connection is stopped while it is connecting. It is the same token for the life of the connection, and remains
    /// safe to use after the connection is disposed, when the background receive loop or an in-flight send can
    /// still be running.
    /// </remarks>
    protected CancellationToken ConnectionCancellationToken => this.connectionCancellationTokenSource.Token;

    private ConnectionState State
    {
        get
        {
            lock (this.stateLock)
            {
                return this.state;
            }
        }
    }

    private bool IsChannelOpen
    {
        get
        {
            try
            {
                return this.IsConnectionOpen;
            }
            catch (Exception)
            {
                // A property of a derived class that breaks its contract must not make a diagnostic property throw.
                return false;
            }
        }
    }

    /// <summary>
    /// Asynchronously starts communication with the remote end of this connection.
    /// </summary>
    /// <param name="connectionString">The connection string used to connect to the remote end.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled.</param>
    /// <returns>The task object representing the asynchronous operation.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when attempting to start a disposed connection.</exception>
    /// <exception cref="WebDriverBiDiConnectionException">
    /// Thrown when this connection has already been opened, whether or not it has since closed.
    /// </exception>
    /// <exception cref="WebDriverBiDiTimeoutException">Thrown when the connection does not open within <see cref="StartupTimeout"/>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled, or the connection is stopped while it is connecting.</exception>
    /// <remarks>
    /// <para>
    /// A connection serves one session. Once it has opened, or has been stopped, it cannot be started again; create a new one instead. A
    /// start that fails or is canceled before the connection opens leaves it able to be started, unless
    /// <see cref="StartConnectionAsync"/> ignored the cancellation and had to be given up.
    /// </para>
    /// <para>
    /// This method is the whole of the startup sequence every connection performs, and it is not
    /// overridable. A derived class supplies only the transport-specific parts of it, by implementing
    /// <see cref="StartConnectionAsync"/> and, where the connection string admits values it could never
    /// connect to, <see cref="ResolveConnectionString"/>.
    /// </para>
    /// </remarks>
    public async Task StartAsync(string connectionString, CancellationToken cancellationToken = default)
    {
        TaskCompletionSource<int> callEnded = this.BeginOpening();
        try
        {
            // Rejecting a value this connection could never connect to costs nothing, so that comes first.
            this.ResolveConnectionString(connectionString);
            cancellationToken.ThrowIfCancellationRequested();
        }
        catch
        {
            this.EndFailedOpening(callEnded);
            throw;
        }

        await this.LogAsync($"Opening {this.ConnectionKind} connection to {connectionString}").ConfigureAwait(false);

        // Published before the connect, so that StartConnectionAsync, and anything it logs, can name the remote end.
        this.ConnectionString = connectionString;
        using CancellationTokenSource timeoutTokenSource = TimeoutUtilities.CreateCancellationTokenSource(this.TimeProvider, this.StartupTimeout);
        using CancellationTokenSource openingTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, this.ConnectionCancellationToken, timeoutTokenSource.Token);
        using CancellationTokenSource limitTokenSource = new();
        CancellationToken openingToken = openingTokenSource.Token;
        Task limitTask = this.WaitPastCancellationAsync(openingToken, limitTokenSource.Token);

        // On the thread pool, so that the limit holds even if the method blocks its thread. A busy pool can run it after
        // this start has given it up and disposed the source of its token.
        Task openingCall = Task.Run(() => this.StartConnectionAsync(openingToken));
        await Task.WhenAny(openingCall, limitTask).ConfigureAwait(false);
        bool isGivenUp = !openingCall.IsCompleted;
        Exception? failure = isGivenUp ? null : await GetFailureAsync(openingCall).ConfigureAwait(false);
        if (!isGivenUp && failure is null && !openingTokenSource.IsCancellationRequested && this.TryActivate())
        {
            limitTokenSource.Cancel();
            await this.LogAsync($"{this.ConnectionKind} connection opened").ConfigureAwait(false);
            return;
        }

        // Read before this start closes the connection itself.
        bool isStopped = this.State != ConnectionState.Opening;
        bool isTimedOut = timeoutTokenSource.IsCancellationRequested;
        if (failure is not null)
        {
            this.EndFailedOpening(callEnded);
        }
        else
        {
            if (isGivenUp)
            {
                await this.LogGivenUpAsync("start to end after it was canceled", nameof(this.StartConnectionAsync)).ConfigureAwait(false);
            }

            // The channel has opened, or still can, so close it. That goes on in the background past the limit.
            _ = openingCall.ContinueWith(
                _ => callEnded.TrySetResult(0),
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            await Task.WhenAny(this.BeginClosing(), limitTask).ConfigureAwait(false);
        }

        limitTokenSource.Cancel();
        this.ThrowStartFailure(failure, isStopped, isTimedOut, cancellationToken);
    }

    /// <summary>
    /// Asynchronously stops communication with the remote end of this connection, and releases its resources.
    /// </summary>
    /// <param name="cancellationToken">A token that ends this call's wait. The connection is closed all the same.</param>
    /// <returns>The task object representing the asynchronous operation.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled before the connection is closed. If it was canceled before this call, and nothing else has stopped the connection, nothing changes.</exception>
    /// <remarks>
    /// <para>
    /// This method is the whole of the shutdown sequence every connection performs, and it is not
    /// overridable. A derived class supplies only the transport-specific part of it, by implementing
    /// <see cref="StopConnectionAsync"/>.
    /// </para>
    /// <para>
    /// A connection closes once, whatever state it is in and whether or not it was ever started. Every stop and disposal joins that close, and returns
    /// when the connection is closed. The close has two parts, each limited by <see cref="ShutdownTimeout"/>:
    /// <list type="number">
    /// <item><description>It calls <see cref="StopConnectionAsync"/> to close the connection by agreement with the remote end, and lets a send in progress finish.</description></item>
    /// <item><description>It cancels <see cref="ConnectionCancellationToken"/>, which interrupts a send still in progress, and waits for the receive loop.</description></item>
    /// </list>
    /// It then calls <see cref="DisposeAsyncCore"/>. A failure in one part is logged at <see cref="WebDriverBiDiLogLevel.Warn"/>, and the next
    /// part follows.
    /// </para>
    /// <para>
    /// A method of a derived class that has not returned by the end of the second part is given up: a warning that names it is logged,
    /// this method returns, and the resources are released when the method ends.
    /// </para>
    /// <para>
    /// A connection stopped while it is connecting cancels the start, which throws <see cref="OperationCanceledException"/>.
    /// </para>
    /// </remarks>
    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested && this.State < ConnectionState.Closing)
        {
            return Task.FromCanceled(cancellationToken);
        }

        return TimeoutUtilities.WaitAsync(this.BeginClosing(), this.TimeProvider, Timeout.InfiniteTimeSpan, cancellationToken);
    }

    /// <summary>
    /// Asynchronously sends data to the remote end of this connection.
    /// </summary>
    /// <param name="data">The data to be sent to the remote end of this connection.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled.</param>
    /// <returns>The task object representing the asynchronous operation.</returns>
    /// <exception cref="WebDriverBiDiConnectionException">Thrown when the connection is not active, or is stopped or lost before the data is sent.</exception>
    /// <exception cref="WebDriverBiDiTimeoutException">Thrown when exclusive access to the connection for sending times out.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled before the data begins to be sent.</exception>
    /// <remarks>
    /// <para>
    /// <paramref name="data"/> is written to the connection as it stands, rather than copied, so it must not be
    /// modified -- or returned to a pool it was rented from -- until the returned task completes. A buffer
    /// changed while its message is in flight sends the remote end something the caller did not mean to say.
    /// </para>
    /// <para>
    /// <paramref name="cancellationToken"/> is honored while this method waits for exclusive access to the
    /// connection, and up to the moment the data begins to be sent, but not after. Once the first byte may have
    /// been written, the send runs to completion, and only stopping or losing the connection interrupts it. A message is
    /// the unit the remote end reads, so abandoning one part-way cannot leave the connection usable: a WebSocket
    /// is aborted when a send is canceled, and a pipe would be left holding an unterminated message that
    /// misframes every message after it. Honoring the caller's cancellation during the send would therefore end
    /// the session for every other command using the connection, not just the caller's own.
    /// </para>
    /// </remarks>
    public async Task SendDataAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
    {
        if (!this.IsActive)
        {
            // IsActive is false for a connection that has never been started, for one that has been closed,
            // whether by StopAsync or by the remote end, and for one whose receive loop has ended, and this
            // guard does not tell those apart. The message therefore names all of them, rather than telling a
            // caller who did start the connection that they forgot to.
            throw new WebDriverBiDiConnectionException($"The {this.ConnectionKind} connection is not active; it has not been started, it has already been closed, or its receive loop has ended.");
        }

        // Decoding the payload for the message is only worth doing when a Trace message would actually be raised.
        await this.LogMessageContentAsync(LogSendMessagePrefix, data, data.Length).ConfigureAwait(false);

        // Only one send operation at a time can be active for many connection types (e.g.,
        // a ClientWebSocket instance), so we must synchronize send access to the connection
        // for sending in case multiple threads are attempting to send commands or other data
        // simultaneously.
        await this.WaitForSendAccessAsync(cancellationToken).ConfigureAwait(false);
        Task sendCall = this.SendMessageAsync(data, cancellationToken);
        if (!sendCall.IsCompleted)
        {
            using CancellationTokenSource limitTokenSource = new();
            await Task.WhenAny(sendCall, this.WaitPastCancellationAsync(this.sendCancellationTokenSource.Token, limitTokenSource.Token)).ConfigureAwait(false);
            limitTokenSource.Cancel();
            if (!sendCall.IsCompleted)
            {
                _ = GetFailureAsync(sendCall);
                throw this.CreateSendInterruptedException(null);
            }
        }

        await sendCall.ConfigureAwait(false);
    }

    /// <summary>
    /// Asynchronously releases the resources used by this <see cref="Connection"/>.
    /// </summary>
    /// <returns>A task that represents the asynchronous dispose operation.</returns>
    /// <remarks>
    /// This does what <see cref="StopAsync"/> does, and cannot be canceled. If the connection is already being closed, this joins that close. Afterwards,
    /// <see cref="StartAsync"/> throws <see cref="ObjectDisposedException"/>, as does a start that this interrupts. A derived class
    /// releases its own resources by implementing <see cref="DisposeAsyncCore"/>.
    /// </remarks>
    public async ValueTask DisposeAsync()
    {
        Interlocked.Exchange(ref this.isDisposedFlag, 1);
        await this.BeginClosing().ConfigureAwait(false);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Gets a value indicating whether a message at the given level would be raised on
    /// <see cref="OnLogMessage"/>, so that a caller can avoid building a message that would be discarded.
    /// </summary>
    /// <param name="level">The <see cref="WebDriverBiDiLogLevel"/> of the message the caller would raise.</param>
    /// <returns><see langword="true"/> if such a message would be raised; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// Test this before composing any log message whose construction is not free. The connection uses it
    /// for the <c>SEND</c> and <c>RECV</c> traffic messages, whose construction decodes the whole payload
    /// from UTF-8; a custom <see cref="Connection"/> should use it for the same purpose.
    /// <see cref="WebDriverBiDiLogLevel.Off"/> is never enabled. It selects "no messages at all" when
    /// assigned to <see cref="LogLevel"/>, and is not a level a message can carry; without the explicit
    /// test it would compare as enabled against every setting, because it is the highest value.
    /// </remarks>
    public bool IsLogLevelEnabled(WebDriverBiDiLogLevel level)
    {
        return level != WebDriverBiDiLogLevel.Off && level >= this.LogLevel && this.OnLogMessage.HasObserversToQueueFor;
    }

    /// <summary>
    /// Installs the reporter used to surface failures of observers of this connection's events.
    /// </summary>
    /// <param name="reporter">The reporter callback.</param>
    /// <remarks>
    /// <para>
    /// Every failure of an observer of this connection's events is reported through the reporter,
    /// rather than propagating into the connection operation that raised the event: a synchronously-run
    /// observer's failure as it happens, and an asynchronously-run observer's failure after its handler has
    /// returned. The connection starts with a reporter that only records the failure as the
    /// <see cref="WebDriverBiDiEventSource.EventHandlerError"/> event, because a connection on its own has
    /// no error pipeline to route it to.
    /// <see cref="Transport"/> calls this so that such a failure is instead routed through the
    /// same unhandled-error pipeline as a failure in an observer of a transport, driver, or
    /// module event, and is therefore governed by
    /// <see cref="Transport.EventHandlerExceptionBehavior"/>.
    /// </para>
    /// <para>
    /// The reporter applies to observers added before this call as well as after it, because
    /// <see cref="EventObserver{T}"/> reads it when a fault is reported rather than capturing it
    /// when the observer is created.
    /// </para>
    /// </remarks>
    internal void SetObserverErrorReporter(Func<EventObserverErrorInfo, Task> reporter)
    {
        // Every reporter is applied to all the events alike, so a failure is reported the same way whichever
        // connection event the failing observer was added to.
        this.dataReceivedEventSource.SetObserverErrorReporter(reporter);
        this.connectionErrorEventSource.SetObserverErrorReporter(reporter);
        this.remoteDisconnectedEventSource.SetObserverErrorReporter(reporter);
        this.logMessageEventSource.SetObserverErrorReporter(reporter);
        this.stoppingEventSource.SetObserverErrorReporter(reporter);
    }

    /// <summary>
    /// Stops this connection as <see cref="StopAsync"/> does, except that canceling the token also ends the part of the close
    /// that waits for the remote end, and that this then returns rather than throwing.
    /// </summary>
    /// <param name="cancellationToken">The token.</param>
    /// <returns>A task that represents the asynchronous operation.</returns>
    internal async Task StopForTransportAsync(CancellationToken cancellationToken)
    {
        Task closedTask = this.BeginClosing();
        using CancellationTokenRegistration registration = cancellationToken.Register(() => _ = CancellationUtilities.CancelAsync(this.agreementCancellationTokenSource, this.LogAsync));
        using CancellationTokenSource waitTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await Task.WhenAny(closedTask, TimeoutUtilities.DelayAsync(this.TimeProvider, Timeout.InfiniteTimeSpan, waitTokenSource.Token)).ConfigureAwait(false);
        waitTokenSource.Cancel();
    }

    /// <summary>
    /// Asynchronously establishes the transport-specific connection to the remote end, to the target
    /// that <see cref="ResolveConnectionString"/> resolved.
    /// </summary>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled.</param>
    /// <returns>The task object representing the asynchronous operation.</returns>
    /// <remarks>
    /// <para>
    /// This is the transport-specific part of <see cref="StartAsync"/>. When it is called, the
    /// connection is known not to be disposed, and never to have been open;
    /// <see cref="ResolveConnectionString"/> has been called with the connection string
    /// of this attempt and has accepted it; <see cref="ConnectionString"/> already names the remote end
    /// being connected to.
    /// </para>
    /// <para>
    /// It can be called again after an attempt that failed, so an implementation replaces or reuses whatever
    /// that attempt left behind.
    /// </para>
    /// <para>
    /// It takes no connection string, because by the time it runs the string has already been
    /// interpreted: an implementation that needed a parsed form of it has that form, and one that wants
    /// the string itself reads <see cref="ConnectionString"/>.
    /// </para>
    /// <para>
    /// An implementation returns only once the connection is established, which is to say once
    /// <see cref="IsConnectionOpen"/> would report <see langword="true"/>; <see cref="StartAsync"/> starts the
    /// receive loop immediately afterwards. It reports a failure to connect by throwing, which lets the caller of
    /// <see cref="StartAsync"/> see why, and try again.
    /// </para>
    /// <para>
    /// <paramref name="cancellationToken"/> is canceled when the caller cancels the start, when <see cref="StartupTimeout"/> elapses, and
    /// when the connection is stopped or disposed, so an implementation needs no time limit of its own. It throws
    /// <see cref="OperationCanceledException"/> then; if the exception has an inner exception, a start that timed out reports
    /// that as the last failure. If the method returns normally instead, the connection is closed. If it
    /// does not end within <see cref="ShutdownTimeout"/> of the cancellation, it is given up.
    /// </para>
    /// </remarks>
    protected abstract Task StartConnectionAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Asynchronously performs the transport-specific shutdown of the connection to the remote end.
    /// </summary>
    /// <param name="cancellationToken">A token that is canceled when <see cref="ShutdownTimeout"/> has elapsed.</param>
    /// <returns>The task object representing the asynchronous operation.</returns>
    /// <remarks>
    /// <para>
    /// This is the transport-specific part of <see cref="StopAsync"/>, and the only part of shutdown a
    /// derived class supplies. It is where a transport that closes by agreement with the remote end
    /// performs that exchange, because it runs before the connection is canceled, and cancellation
    /// aborts such an exchange rather than completing it.
    /// </para>
    /// <para>
    /// It is called once, including when the connection is not
    /// active and when it was never started, so an implementation that has nothing to do in those cases
    /// tests for them itself. Cancelling the connection and waiting for the receive loop are not its
    /// concern; <see cref="StopAsync"/> does both after it returns, whether it succeeded or not. An exception from it is
    /// logged, and does not fail the stop.
    /// </para>
    /// </remarks>
    protected abstract Task StopConnectionAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Asynchronously sends data to the underlying mechanism of this connection.
    /// </summary>
    /// <param name="messageBuffer">The buffer containing the data to be sent to the remote end of this connection.</param>
    /// <param name="cancellationToken">
    /// A cancellation token that is canceled only when the connection is stopped, or its receive loop reports its end. The cancellation token of the
    /// caller of <see cref="SendDataAsync"/> is deliberately not passed through; see the remarks on that method.
    /// </param>
    /// <returns>The task object representing the asynchronous operation.</returns>
    /// <exception cref="WebDriverBiDiConnectionException">Thrown when an exception is encountered sending data to the remote end of the connection.</exception>
    protected abstract Task SendConnectionDataAsync(ReadOnlyMemory<byte> messageBuffer, CancellationToken cancellationToken = default);

    /// <summary>
    /// Asynchronously receives data from the remote end of this connection.
    /// </summary>
    /// <returns>The task object representing the asynchronous operation.</returns>
    /// <remarks>
    /// The task must stay incomplete for as long as messages can arrive. The loop runs until the connection is stopped, which cancels <see cref="ConnectionCancellationToken"/>, or
    /// until the remote end closes the connection or the connection fails, which the loop reports as its last act
    /// through <see cref="NotifyRemoteDisconnectedObserversAsync"/> or <see cref="NotifyConnectionErrorObserversAsync"/>.
    /// A loop that ends in any other way outside a stop, by returning or by throwing, a cancellation included, is reported through
    /// <see cref="NotifyConnectionErrorObserversAsync"/> on its behalf. Once the loop has ended, however it
    /// ended, the connection is inactive (see <see cref="IsActive"/>).
    /// </remarks>
    protected abstract Task ReceiveDataAsync();

    /// <summary>
    /// Asynchronously releases the resources held by this <see cref="Connection"/>.
    /// </summary>
    /// <returns>A task that represents the asynchronous dispose operation.</returns>
    /// <remarks>
    /// This is called once, as the last step of the close that <see cref="StopAsync"/> describes, whether or not the connection was
    /// ever started. Every other method has ended by then, as has the receive loop. If one of them was given up, this is called
    /// when it ends. An implementation releases only the resources it owns itself. An exception from it is logged.
    /// </remarks>
    protected abstract ValueTask DisposeAsyncCore();

    /// <summary>
    /// Interprets the connection string given to <see cref="StartAsync"/>, rejecting a value this
    /// connection could never connect to and keeping whatever <see cref="StartConnectionAsync"/> will
    /// need from it.
    /// </summary>
    /// <param name="connectionString">The connection string to interpret.</param>
    /// <exception cref="ArgumentException">
    /// Thrown by an implementation when <paramref name="connectionString"/> is a value it could never
    /// connect to.
    /// </exception>
    /// <remarks>
    /// <para>
    /// This is the only place a connection string is interpreted. The base class carries the value but
    /// never reads it, because what counts as a usable connection string is exactly what a transport
    /// knows and nothing above it does. A transport that accepts any string, as a pipe connection does,
    /// need not override this method; the default implementation accepts every value.
    /// </para>
    /// <para>
    /// An implementation rejects a value it could never connect to by throwing
    /// <see cref="ArgumentException"/>. That exception type is the distinction the caller acts on: an
    /// <see cref="ArgumentException"/> out of <see cref="StartAsync"/> means the connection string must
    /// be corrected before starting is worth attempting again, where every other failure means the
    /// attempt itself did not succeed.
    /// </para>
    /// <para>
    /// Validating a connection string and deriving what a connect needs from it are usually the same
    /// act -- parsing a URL both proves it is one and produces the value to connect with -- so this
    /// method does both, and an implementation that must parse keeps the result for
    /// <see cref="StartConnectionAsync"/> rather than parsing a second time there. That is safe to rely
    /// on because <see cref="StartAsync"/> is not overridable: it calls this method on every path that
    /// reaches <see cref="StartConnectionAsync"/>, and nothing between the two can invalidate what this
    /// method resolved.
    /// </para>
    /// <para>
    /// This runs before any operation that can take time, so that rejecting a malformed connection string costs nothing.
    /// </para>
    /// </remarks>
    protected virtual void ResolveConnectionString(string connectionString)
    {
    }

    /// <summary>
    /// Notifies the single allowed observer of the <see cref="OnDataReceived"/> event that a message
    /// has been received, transferring ownership of the message's pooled memory from
    /// <paramref name="messageBuffer"/> to that observer.
    /// </summary>
    /// <param name="messageBuffer">The <see cref="MessageBuffer"/> holding the accumulated message.</param>
    /// <returns>The task object representing the asynchronous operation.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="messageBuffer"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// <para>
    /// This method does nothing when <paramref name="messageBuffer"/> holds no data, so a receive loop may
    /// call it at every point where a message may have completed without first testing
    /// <see cref="MessageBuffer.HasData"/>.
    /// </para>
    /// <para>
    /// When the buffer does hold data, this method takes ownership of its pooled memory block, which leaves
    /// <paramref name="messageBuffer"/> empty and ready to accumulate the next message. Ownership then passes
    /// to the consumer of the <see cref="OnDataReceived"/> event by way of
    /// <see cref="ConnectionDataReceivedEventArgs.BufferOwner"/>, and that consumer is responsible for
    /// returning the block to the pool. A caller must therefore neither dispose the memory nor read from it
    /// after this method returns.
    /// </para>
    /// <para>
    /// The content of a delivered message is logged at the <see cref="WebDriverBiDiLogLevel.Trace"/> level
    /// before the observer is notified.
    /// </para>
    /// <para>
    /// When no observer is attached to <see cref="OnDataReceived"/> there is no consumer to take that
    /// ownership, so the message is discarded and its memory returned to the pool by this method rather
    /// than by an observer. Such a message is not logged, because the logging above describes traffic that
    /// was delivered. A <see cref="Transport"/> attaches its observer before the receive loop starts, so
    /// this applies only to a <see cref="Connection"/> driven without one.
    /// </para>
    /// </remarks>
    protected async Task NotifyDataReceivedObserverAsync(MessageBuffer messageBuffer)
    {
        if (messageBuffer is null)
        {
            throw new ArgumentNullException(nameof(messageBuffer), "The message buffer must not be null");
        }

        if (!messageBuffer.HasData)
        {
            return;
        }

        IMemoryOwner<byte> messageOwner = messageBuffer.TakeOwnership(out int messageLength);
        await this.NotifyDataReceivedObserverAsync(messageOwner, messageLength).ConfigureAwait(false);
    }

    /// <summary>
    /// Notifies the single allowed observer of the <see cref="OnDataReceived"/> event that a message has been
    /// received, transferring ownership of the pooled memory that holds the message to that observer.
    /// </summary>
    /// <param name="messageOwner">
    /// The owner of the memory holding the message, at its start. Ownership passes to this method with the call.
    /// </param>
    /// <param name="messageLength">The length, in bytes, of the message within the memory of <paramref name="messageOwner"/>.</param>
    /// <returns>The task object representing the asynchronous operation.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="messageOwner"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="messageLength"/> is negative or exceeds the length of the memory of
    /// <paramref name="messageOwner"/>. The memory is returned to its pool before the exception is thrown.
    /// </exception>
    /// <remarks>
    /// <para>
    /// Use this overload when the receive loop already holds a complete message in pooled memory, so that it can
    /// hand the message over without first copying it into a <see cref="MessageBuffer"/>. The
    /// <see cref="NotifyDataReceivedObserverAsync(MessageBuffer)"/> overload delivers through this one.
    /// </para>
    /// <para>
    /// Ownership of <paramref name="messageOwner"/> passes to this method whatever the outcome, so a caller neither
    /// disposes the memory nor reads from it after the call. When an observer is attached, ownership passes on to it
    /// by way of <see cref="ConnectionDataReceivedEventArgs.BufferOwner"/>, and that observer returns the memory to
    /// the pool. When no observer is attached, or when the call fails before the observer is notified, this method
    /// returns the memory itself.
    /// </para>
    /// <para>
    /// The message is logged at the <see cref="WebDriverBiDiLogLevel.Trace"/> level before the observer is notified.
    /// It is not logged when no observer is attached, because the logging describes traffic that was delivered.
    /// </para>
    /// </remarks>
    protected async Task NotifyDataReceivedObserverAsync(IMemoryOwner<byte> messageOwner, int messageLength)
    {
        if (messageOwner is null)
        {
            throw new ArgumentNullException(nameof(messageOwner), "The owner of the message memory must not be null");
        }

        int memoryLength = messageOwner.Memory.Length;
        if (messageLength < 0 || messageLength > memoryLength)
        {
            // Ownership passed to this method with the call, so the memory is returned here even though the call is
            // rejected: the caller has no further claim on it, and nothing else will return it.
            messageOwner.Dispose();
            throw new ArgumentOutOfRangeException(nameof(messageLength), $"The message length must be between zero and the length of the memory holding the message ({memoryLength} bytes); received {messageLength}");
        }

        if (messageLength == 0 || this.dataReceivedEventSource.Event.CurrentObserverCount == 0)
        {
            messageOwner.Dispose();
            return;
        }

        if (!this.TryBeginDelivery())
        {
            messageOwner.Dispose();
            await this.LogAsync($"Discarded a message that arrived after the {this.ConnectionKind} connection was closed or lost", WebDriverBiDiLogLevel.Warn).ConfigureAwait(false);
            return;
        }

        try
        {
            await this.LogMessageContentAsync(LogReceiveMessagePrefix, messageOwner.Memory, messageLength).ConfigureAwait(false);
            if (!await this.dataReceivedEventSource.Event.NotifyObserversAsync(new ConnectionDataReceivedEventArgs(messageOwner, messageLength)).ConfigureAwait(false))
            {
                // The last observer has left since it was counted above.
                messageOwner.Dispose();
            }
        }
        finally
        {
            this.EndDelivery();
        }
    }

    /// <summary>
    /// Reports that the receive loop has ended because of an error, logging the error and notifying the observers
    /// of <see cref="OnConnectionError"/>.
    /// </summary>
    /// <param name="logMessage">The message to log at the <see cref="WebDriverBiDiLogLevel.Error"/> level.</param>
    /// <param name="exception">The exception that ended the receive loop.</param>
    /// <returns>The task object representing the asynchronous operation.</returns>
    /// <remarks>
    /// <para>
    /// Call this after the last message, when a failure ends the channel, usually as the last act of the receive loop. A loop that ends without
    /// reporting anything has the base class call this on its behalf. The first report of a session is the only one
    /// that is passed on, and none is once a stop has begun;
    /// nothing else raises <see cref="OnConnectionError"/>. The connection reports itself inactive (see
    /// <see cref="IsActive"/>) before the message is logged and before any observer is notified, so an observer
    /// reacting to the error, such as a <see cref="Transport"/> tearing its session down, already sees that it is over.
    /// </para>
    /// <para>
    /// A failing observer of <see cref="OnConnectionError"/> is reported through the connection's observer-error
    /// reporter rather than thrown, so it neither prevents the other observers from being notified nor fails the
    /// receive loop.
    /// </para>
    /// </remarks>
    protected async Task NotifyConnectionErrorObserversAsync(string logMessage, Exception exception)
    {
        if (!await this.TryRecordLossAsync().ConfigureAwait(false))
        {
            await this.LogAsync($"{logMessage} (after the connection was stopped or its loss was reported)", WebDriverBiDiLogLevel.Debug).ConfigureAwait(false);
            return;
        }

        await this.LogAsync(logMessage, WebDriverBiDiLogLevel.Error).ConfigureAwait(false);
        await this.connectionErrorEventSource.NotifyObserversAsync(new ConnectionErrorEventArgs(exception)).ConfigureAwait(false);
    }

    /// <summary>
    /// Reports that the receive loop has ended because the remote end closed the connection, notifying the
    /// observers of <see cref="OnRemoteDisconnected"/>.
    /// </summary>
    /// <returns>The task object representing the asynchronous operation.</returns>
    /// <remarks>
    /// Call this after the last message, when the remote end closes the connection, usually as the last act of the receive loop. It is the only
    /// way to raise <see cref="OnRemoteDisconnected"/>, and is ignored if the end has already been reported or a stop has begun. The connection reports itself inactive before any observer
    /// is notified, for the reason given on <see cref="NotifyConnectionErrorObserversAsync"/>.
    /// </remarks>
    protected async Task NotifyRemoteDisconnectedObserversAsync()
    {
        if (await this.TryRecordLossAsync().ConfigureAwait(false))
        {
            await this.remoteDisconnectedEventSource.NotifyObserversAsync(new ConnectionDisconnectedEventArgs()).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Raises a logging event at the Info log level, without waiting for it to be delivered.
    /// </summary>
    /// <param name="message">The log message to raise in the event.</param>
    /// <returns>A completed task.</returns>
    protected Task LogAsync(string message)
    {
        return this.LogAsync(message, WebDriverBiDiLogLevel.Info);
    }

    /// <summary>
    /// Raises a logging event at the specified log level, without waiting for it to be delivered.
    /// </summary>
    /// <param name="message">The log message to raise in the event.</param>
    /// <param name="level">The <see cref="WebDriverBiDiLogLevel"/> at which to raise the event.</param>
    /// <returns>A completed task.</returns>
    /// <remarks>
    /// A message below <see cref="LogLevel"/> is discarded here rather than raised. Callers whose
    /// message is expensive to compose should also test <see cref="IsLogLevelEnabled"/> first, because the
    /// message has already been built by the time it reaches this method.
    /// </remarks>
    protected Task LogAsync(string message, WebDriverBiDiLogLevel level)
    {
        if (!this.IsLogLevelEnabled(level))
        {
            return Task.CompletedTask;
        }

        this.OnLogMessage.QueueNotification(this.DiagnosticEvents, new LogMessageEventArgs(message, level, LoggerComponentName));
        return Task.CompletedTask;
    }

    private static async Task<Exception?> GetFailureAsync(Task endedCall)
    {
        try
        {
            await endedCall.ConfigureAwait(false);
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    private Task RecordObserverError(EventObserverErrorInfo errorInfo)
    {
        WebDriverBiDiEventSource.RaiseEvent.EventHandlerError(this.Id, string.Empty, errorInfo.ObservableEventName, errorInfo.Exception.Message);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Logs the content of an incoming or outgoing message at the <see cref="WebDriverBiDiLogLevel.Trace"/> level.
    /// </summary>
    /// <param name="logPrefix">The prefix identifying the direction, either <see cref="LogSendMessagePrefix"/> or <see cref="LogReceiveMessagePrefix"/>.</param>
    /// <param name="messageData">The buffer containing the message, which may be longer than <paramref name="messageLength"/> when it comes from a pool.</param>
    /// <param name="messageLength">The length of the message within <paramref name="messageData"/>.</param>
    /// <returns>The task object representing the asynchronous operation.</returns>
    /// <remarks>
    /// If the <see cref="LogLevel"/> property is set to other than
    /// <see cref="WebDriverBiDiLogLevel.Trace"/>, or if there are no
    /// observers on the OnLogMessage event, this method does nothing.
    /// </remarks>
    private async Task LogMessageContentAsync(string logPrefix, ReadOnlyMemory<byte> messageData, int messageLength)
    {
        if (this.IsLogLevelEnabled(WebDriverBiDiLogLevel.Trace))
        {
            await this.LogAsync($"{logPrefix}{BufferUtilities.GetUtf8String(messageData.Slice(0, messageLength))}", WebDriverBiDiLogLevel.Trace).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Records that a start is in progress.
    /// </summary>
    /// <returns>The source to complete when <see cref="StartConnectionAsync"/> has ended.</returns>
    private TaskCompletionSource<int> BeginOpening()
    {
        lock (this.stateLock)
        {
            if (this.IsDisposed)
            {
                throw new ObjectDisposedException(this.GetType().Name, $"This {this.ConnectionKind} connection has been disposed; the connection cannot be started after disposal.");
            }

            if (this.state != ConnectionState.New)
            {
                string reason = this.state switch
                {
                    ConnectionState.Opening => "is already being started",
                    ConnectionState.Active => $"is already connected to {this.ConnectionString}",
                    _ => "has already been closed",
                };
                throw new WebDriverBiDiConnectionException($"The {this.ConnectionKind} connection {reason}; a connection serves one session, so create a new one to connect again");
            }

            this.state = ConnectionState.Opening;
            this.openingCallEnded = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            return this.openingCallEnded;
        }
    }

    // Ends a start whose channel never opened, which leaves the connection able to be started unless it is being closed.
    private void EndFailedOpening(TaskCompletionSource<int> callEnded)
    {
        lock (this.stateLock)
        {
            this.ConnectionString = string.Empty;
            this.isLossReported = false;
            if (this.state == ConnectionState.Opening)
            {
                this.state = ConnectionState.New;
                this.openingCallEnded = null;
            }
        }

        callEnded.TrySetResult(0);
    }

    // Starts the receive loop of a channel that has opened, unless the connection is being closed.
    private bool TryActivate()
    {
        lock (this.stateLock)
        {
            if (this.state != ConnectionState.Opening)
            {
                return false;
            }

            // The channel's end can be reported from outside the receive loop, and so before this.
            this.state = this.isLossReported ? ConnectionState.Lost : ConnectionState.Active;
            this.openingCallEnded = null;
            this.DataReceiveTask = Task.Run(this.ReceiveDataAsync);

            // Not awaited here, as it reports to observers.
            Task receiveLoop = this.DataReceiveTask;
            this.receiveLoopCompletion = Task.Run(() => this.ReportUnreportedReceiveLoopEndAsync(receiveLoop));
            return true;
        }
    }

    /// <summary>
    /// Throws the exception that says why a start did not succeed.
    /// </summary>
    /// <param name="failure">What <see cref="StartConnectionAsync"/> threw, if it did.</param>
    /// <param name="isStopped"><see langword="true"/> if the connection was stopped or disposed during the start; otherwise, <see langword="false"/>.</param>
    /// <param name="isTimedOut"><see langword="true"/> if <see cref="StartupTimeout"/> elapsed; otherwise, <see langword="false"/>.</param>
    /// <param name="cancellationToken">The token of the caller of the start.</param>
    private void ThrowStartFailure(Exception? failure, bool isStopped, bool isTimedOut, CancellationToken cancellationToken)
    {
        if (this.IsDisposed)
        {
            throw new ObjectDisposedException($"This {this.ConnectionKind} connection was disposed while it was connecting; the connection was not established.", failure);
        }

        if (isStopped)
        {
            throw new OperationCanceledException($"The {this.ConnectionKind} connection was stopped while it was connecting; the connection was not established.", failure, this.ConnectionCancellationToken);
        }

        if (failure is null or OperationCanceledException && cancellationToken.IsCancellationRequested)
        {
            // Names the caller's token, whatever token linked to it the implementation was waiting on.
            throw new OperationCanceledException("The start of the connection was canceled.", failure, cancellationToken);
        }

        // Nothing canceled the call, so it failed: this keeps the exception as it was thrown.
#pragma warning disable IDE0011, SA1503
        if (!isTimedOut)
            ExceptionDispatchInfo.Capture(failure!).Throw();
#pragma warning restore IDE0011, SA1503

        Exception? lastFailure = failure is OperationCanceledException ? failure.InnerException : failure;
        string message = $"Could not connect to remote {this.ConnectionKind} server within {this.StartupTimeout.TotalSeconds} seconds";
        throw lastFailure is null
            ? new WebDriverBiDiTimeoutException(message)
            : new WebDriverBiDiTimeoutException($"{message}; the last attempt failed: {lastFailure.Message}", lastFailure);
    }

    /// <summary>
    /// Waits until a signal is given and, from then, for one <see cref="ShutdownTimeout"/> more.
    /// </summary>
    /// <param name="signal">The token whose cancellation is the signal.</param>
    /// <param name="cancellationToken">A token that ends the wait early, without throwing.</param>
    /// <returns>A task that represents the asynchronous operation.</returns>
    private async Task WaitPastCancellationAsync(CancellationToken signal, CancellationToken cancellationToken)
    {
        using CancellationTokenSource linkedTokenSource = CancellationTokenSource.CreateLinkedTokenSource(signal, cancellationToken);
        await Task.WhenAny(TimeoutUtilities.DelayAsync(this.TimeProvider, Timeout.InfiniteTimeSpan, linkedTokenSource.Token)).ConfigureAwait(false);
        await Task.WhenAny(TimeoutUtilities.DelayAsync(this.TimeProvider, this.ShutdownTimeout, cancellationToken)).ConfigureAwait(false);
    }

    /// <summary>
    /// Begins to close the connection, unless that has already begun.
    /// </summary>
    /// <returns>A task that completes when the connection is closed.</returns>
    private Task BeginClosing()
    {
        lock (this.stateLock)
        {
            if (this.state < ConnectionState.Closing)
            {
                bool wasActive = this.state == ConnectionState.Active;
                this.state = ConnectionState.Closing;
                Task openingCall = this.openingCallEnded?.Task ?? Task.CompletedTask;
                Task sendCall = this.sendCallEnded?.Task ?? Task.CompletedTask;

                // On the thread pool, as it calls methods that can block their thread.
                _ = Task.Run(() => this.CloseAsync(wasActive, openingCall, sendCall));
            }
        }

        return this.closedSource.Task;
    }

    /// <summary>
    /// Performs the one close of this connection, as <see cref="StopAsync"/> describes it.
    /// </summary>
    /// <param name="wasActive"><see langword="true"/> if the connection was active; otherwise, <see langword="false"/>.</param>
    /// <param name="openingCall">A task that completes when <see cref="StartConnectionAsync"/> has ended.</param>
    /// <param name="sendCall">A task that completes when <see cref="SendConnectionDataAsync"/> has ended.</param>
    /// <returns>A task that represents the asynchronous operation.</returns>
    private async Task CloseAsync(bool wasActive, Task openingCall, Task sendCall)
    {
        await this.LogAsync($"Closing {this.ConnectionKind} connection").ConfigureAwait(false);
        if (wasActive)
        {
            _ = this.stoppingEventSource.NotifyObserversAsync(new ConnectionDisconnectedEventArgs());
        }

        using CancellationTokenSource limitTokenSource = new();
        Task agreementLimit = TimeoutUtilities.DelayAsync(this.TimeProvider, this.ShutdownTimeout, limitTokenSource.Token);

        // A start in progress has nothing to close by agreement, so it is canceled first.
        Task cancellationCall = openingCall.IsCompleted ? Task.CompletedTask : this.CancelConnectionAsync();
        Task stopCall = this.CloseChannelAsync(openingCall);
        Task agreementCanceled = TimeoutUtilities.DelayAsync(this.TimeProvider, Timeout.InfiniteTimeSpan, this.agreementCancellationTokenSource.Token);
        await Task.WhenAny(Task.WhenAll(stopCall, sendCall), agreementLimit, agreementCanceled).ConfigureAwait(false);
        if (openingCall.IsCompleted && !stopCall.IsCompleted && agreementLimit.IsCompleted)
        {
            await this.LogAsync($"Timed out waiting for the {this.ConnectionKind} connection to close by agreement with the remote end", WebDriverBiDiLogLevel.Warn).ConfigureAwait(false);
        }

        Task limit = TimeoutUtilities.DelayAsync(this.TimeProvider, this.ShutdownTimeout, limitTokenSource.Token);
        Task agreementCancellationCall = CancellationUtilities.CancelInBackgroundAsync(this.agreementCancellationTokenSource, this.LogAsync);
        cancellationCall = Task.WhenAll(cancellationCall, agreementCancellationCall, this.CancelConnectionAsync());
        await Task.WhenAny(Task.WhenAll(cancellationCall, stopCall, sendCall, this.receiveLoopCompletion), limit).ConfigureAwait(false);

        // What was received whole before this point is delivered, and nothing after it is.
        Task deliveries = this.RefuseDeliveries();
        Task usersOfResources = Task.WhenAll(cancellationCall, stopCall, sendCall, this.receiveLoopCompletion, deliveries);
        Task releaseCall = this.ReleaseResourcesAsync(usersOfResources);
        await Task.WhenAny(releaseCall, limit).ConfigureAwait(false);
        limitTokenSource.Cancel();

        // A start that is given up is logged by StartAsync.
        await this.LogIfGivenUpAsync(openingCall.IsCompleted ? stopCall : Task.CompletedTask, "transport-specific shutdown to complete during shutdown", nameof(this.StopConnectionAsync)).ConfigureAwait(false);
        await this.LogIfGivenUpAsync(sendCall, "send to complete during shutdown", nameof(this.SendConnectionDataAsync)).ConfigureAwait(false);
        await this.LogIfGivenUpAsync(this.receiveLoopCompletion, "receive loop to complete during shutdown", nameof(this.ReceiveDataAsync)).ConfigureAwait(false);
        await this.LogIfGivenUpAsync(deliveries, "delivery of a message to complete during shutdown", nameof(this.OnDataReceived)).ConfigureAwait(false);
        await this.LogIfGivenUpAsync(cancellationCall, "cancellation callbacks to complete during shutdown", nameof(this.ConnectionCancellationToken)).ConfigureAwait(false);
        await this.LogIfGivenUpAsync(usersOfResources.IsCompleted ? releaseCall : Task.CompletedTask, "resources to be released during shutdown", nameof(this.DisposeAsyncCore)).ConfigureAwait(false);

        this.ConnectionString = string.Empty;
        await this.LogAsync($"{this.ConnectionKind} connection closed").ConfigureAwait(false);
        this.closedSource.TrySetResult(0);
    }

    private Task CancelConnectionAsync()
    {
        return CancellationUtilities.CancelInBackgroundAsync(this.connectionCancellationTokenSource, this.LogAsync);
    }

    private async Task CloseChannelAsync(Task openingCall)
    {
        await openingCall.ConfigureAwait(false);
        Exception? failure = await GetFailureAsync(Task.Run(() => this.StopConnectionAsync(this.agreementCancellationTokenSource.Token))).ConfigureAwait(false);
        if (failure is not null and not OperationCanceledException)
        {
            await this.LogAsync($"Unexpected exception closing the {this.ConnectionKind} connection: {failure.Message}", WebDriverBiDiLogLevel.Warn).ConfigureAwait(false);
        }
    }

    private async Task ReleaseResourcesAsync(Task usersOfResources)
    {
        await usersOfResources.ConfigureAwait(false);
        Exception? failure = await GetFailureAsync(Task.Run(() => this.DisposeAsyncCore().AsTask())).ConfigureAwait(false);
        if (failure is not null)
        {
            await this.LogAsync($"Unexpected exception releasing the resources of the {this.ConnectionKind} connection: {failure.Message}", WebDriverBiDiLogLevel.Warn).ConfigureAwait(false);
        }
    }

    private Task LogIfGivenUpAsync(Task call, string awaited, string memberName)
    {
        return call.IsCompleted ? Task.CompletedTask : this.LogGivenUpAsync(awaited, memberName);
    }

    private Task LogGivenUpAsync(string awaited, string memberName)
    {
        return this.LogAsync($"Timed out waiting for {this.ConnectionKind} connection {awaited}; {memberName} was given up", WebDriverBiDiLogLevel.Warn);
    }

    /// <summary>
    /// Waits for exclusive send access, for at most <see cref="DataTimeout"/>, and only while the session lasts.
    /// </summary>
    /// <param name="cancellationToken">The token of the caller of the send.</param>
    /// <returns>A task that represents the asynchronous operation.</returns>
    /// <remarks>
    /// The timeout is applied by canceling the wait rather than by racing it against a delay, so a
    /// wait that is abandoned can never acquire the semaphore later and leave it held forever. A
    /// zero timeout keeps its non-blocking meaning: the semaphore is taken only if it is free now.
    /// </remarks>
    private async Task WaitForSendAccessAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (this.DataSendSemaphore.Wait(0))
        {
            return;
        }

        const string TimeoutMessage = "Timed out waiting to access connection for sending; only one send operation is permitted at a time.";
        if (this.DataTimeout == TimeSpan.Zero)
        {
            throw new WebDriverBiDiTimeoutException(TimeoutMessage);
        }

        using CancellationTokenSource timeoutTokenSource = TimeoutUtilities.CreateCancellationTokenSource(this.TimeProvider, this.DataTimeout);
        using CancellationTokenSource linkedTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, this.sendCancellationTokenSource.Token, timeoutTokenSource.Token);
        try
        {
            await this.DataSendSemaphore.WaitAsync(linkedTokenSource.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                // Names the caller's token rather than the linked one, which the caller has never seen.
                throw new OperationCanceledException(ex.Message, ex, cancellationToken);
            }

            if (this.sendCancellationTokenSource.IsCancellationRequested)
            {
                throw this.CreateSendInterruptedException(ex);
            }

            throw new WebDriverBiDiTimeoutException(TimeoutMessage);
        }
    }

    // Called with send access, which it releases when SendConnectionDataAsync has ended, however long that takes.
    private async Task SendMessageAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        TaskCompletionSource<int> callEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            // The caller's cancellation is honored up to this point and no further; see the remarks of SendDataAsync.
            cancellationToken.ThrowIfCancellationRequested();
            bool isChannelOpen = this.IsChannelOpen;
            lock (this.stateLock)
            {
                // Decided together with recording the call, so that a close waits for every send it did not refuse.
                if (this.state != ConnectionState.Active || !isChannelOpen)
                {
                    throw this.CreateSendInterruptedException(null);
                }

                this.sendCallEnded = callEnded;
            }

            try
            {
                await this.SendConnectionDataAsync(data, this.sendCancellationTokenSource.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (this.sendCancellationTokenSource.IsCancellationRequested)
            {
                throw this.CreateSendInterruptedException(ex);
            }
            catch (Exception ex) when (ex is ObjectDisposedException or OperationCanceledException)
            {
                // The caller canceled nothing, and disposed nothing.
                throw new WebDriverBiDiConnectionException($"An error occurred while sending data: {ex.Message}", ex);
            }
        }
        finally
        {
            lock (this.stateLock)
            {
                this.sendCallEnded = null;
            }

            this.DataSendSemaphore.Release();
            callEnded.TrySetResult(0);
        }
    }

    private WebDriverBiDiConnectionException CreateSendInterruptedException(Exception? innerException)
    {
        string message = $"The {this.ConnectionKind} connection was closed before the send could be completed";
        return innerException is null ? new WebDriverBiDiConnectionException(message) : new WebDriverBiDiConnectionException(message, innerException);
    }

    private bool TryBeginDelivery()
    {
        lock (this.stateLock)
        {
            if (this.isLossReported || this.state == ConnectionState.Closed)
            {
                return false;
            }

            this.deliveriesInProgress++;
            return true;
        }
    }

    private void EndDelivery()
    {
        lock (this.stateLock)
        {
            this.deliveriesInProgress--;
            if (this.deliveriesInProgress == 0)
            {
                this.deliveriesEnded?.TrySetResult(0);
            }
        }
    }

    // Makes the connection Closed, and returns a task that completes when the deliveries in progress have ended.
    private Task RefuseDeliveries()
    {
        lock (this.stateLock)
        {
            this.state = ConnectionState.Closed;
            if (this.deliveriesInProgress == 0)
            {
                return Task.CompletedTask;
            }

            this.deliveriesEnded = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            return this.deliveriesEnded.Task;
        }
    }

    /// <summary>
    /// Records that the session has been lost, unless it already has been, or is being closed.
    /// </summary>
    /// <returns><see langword="true"/> if the loss is to be reported; otherwise, <see langword="false"/>.</returns>
    private async Task<bool> TryRecordLossAsync()
    {
        lock (this.stateLock)
        {
            if (this.isLossReported || this.state is not (ConnectionState.Opening or ConnectionState.Active))
            {
                return false;
            }

            this.isLossReported = true;
            if (this.state == ConnectionState.Opening)
            {
                // Nothing is being sent, and the start may yet fail and be tried again.
                return true;
            }

            this.state = ConnectionState.Lost;
        }

        // What is still being sent can never be answered, and may never finish.
        await CancellationUtilities.CancelAsync(this.sendCancellationTokenSource, this.LogAsync).ConfigureAwait(false);
        return true;
    }

    // Reports the end of a receive loop that did not report it itself, so that an owner such as a Transport ends its
    // session instead of waiting on a connection nothing reads.
    private async Task ReportUnreportedReceiveLoopEndAsync(Task receiveLoop)
    {
        Exception? failure = await GetFailureAsync(receiveLoop).ConfigureAwait(false);
        bool isUnreported = this.State == ConnectionState.Active;
        if (receiveLoop.IsFaulted || isUnreported)
        {
            // A faulted loop that returned a combination of tasks can hold several exceptions, and the message of
            // the AggregateException includes them all. A canceled task has no AggregateException.
            WebDriverBiDiEventSource.RaiseEvent.ConnectionError(this.Id, string.Empty, receiveLoop.Exception?.Message ?? failure?.Message ?? "The receive loop ended");
        }

        if (isUnreported)
        {
            string logMessage = failure is null
                ? $"The {this.ConnectionKind} connection receive loop ended without reporting why"
                : $"The {this.ConnectionKind} connection receive loop ended with an unhandled exception: {failure.Message}";
            await this.NotifyConnectionErrorObserversAsync(logMessage, failure ?? new WebDriverBiDiConnectionException(logMessage)).ConfigureAwait(false);
        }
    }
}
