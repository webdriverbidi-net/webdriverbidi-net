// <copyright file="BiDiDriver.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi;

using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using System.Text.Json.Serialization.Metadata;
using WebDriverBiDi.Bluetooth;
using WebDriverBiDi.Browser;
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.DigitalCredentials;
using WebDriverBiDi.Emulation;
using WebDriverBiDi.Input;
using WebDriverBiDi.Internal;
using WebDriverBiDi.Log;
using WebDriverBiDi.Network;
using WebDriverBiDi.Permissions;
using WebDriverBiDi.Protocol;
using WebDriverBiDi.Script;
using WebDriverBiDi.Session;
using WebDriverBiDi.Speculation;
using WebDriverBiDi.Storage;
using WebDriverBiDi.UserAgentClientHints;
using WebDriverBiDi.WebExtension;

/// <summary>
/// Object containing commands to drive a browser using the WebDriver BiDi protocol.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Thread Safety:</strong>
/// This class is thread-safe for concurrent command execution.
/// <see cref="IBiDiModuleHost.ExecuteCommandAsync{T}(CommandParameters{T}, TimeSpan?, CancellationToken)"/>
/// and module command methods may be called concurrently from multiple threads. Configuration operations
/// (<see cref="RegisterModule"/>, <see cref="RegisterEvent"/>, <see cref="RegisterTypeInfoResolver"/>)
/// must complete before <see cref="StartAsync"/> is called and are serialized via an internal lock.
/// </para>
/// <para>
/// <strong>Interface Design:</strong>
/// This class implements five focused interfaces (<see cref="IBiDiModuleHost"/>,
/// <see cref="IBiDiDriverConfiguration"/>, <see cref="IBiDiDriverLifecycleManager"/>,
/// <see cref="IBiDiDriverEvents"/>, <see cref="IEventObserverErrorReporter"/>) for advanced framework,
/// testing, and extensibility scenarios. Most application code should use <see cref="BiDiDriver"/> directly and
/// ignore these interfaces. See the Core Concepts documentation for guidance on when
/// each interface applies.
/// </para>
/// </remarks>
/// <seealso cref="IBiDiModuleHost"/>
/// <seealso cref="IBiDiDriverConfiguration"/>
/// <seealso cref="IBiDiDriverEvents"/>
/// <seealso cref="IBiDiDriverLifecycleManager"/>
/// <seealso cref="IEventObserverErrorReporter"/>
public class BiDiDriver : IBiDiDriverLifecycleManager, IBiDiModuleHost, IBiDiDriverConfiguration, IBiDiDriverEvents, IEventObserverErrorReporter
{
    /// <summary>
    /// Gets the component name for this class to use in log messages.
    /// </summary>
    public const string LoggerComponentName = "BiDiDriver";

    /// <summary>
    /// Gets the default command timeout if a timeout is not specified in the constructor.
    /// </summary>
    public static readonly TimeSpan DefaultCommandWaitTimeout = TimeSpan.FromSeconds(60);

    private const string EventReceivedEventName = "driver.eventReceived";
    private const string UnexpectedErrorReceivedEventName = "driver.unexpectedErrorReceived";
    private const string UnknownMessageReceivedEventName = "driver.unknownMessageReceived";
    private const string EventHandlerErrorOccurredEventName = "driver.eventHandlerErrorOccurred";
    private const string LogMessageEventName = "driver.logMessage";
    private const string ConnectionLostEventName = "driver.connectionLost";

    private readonly EventObserver<EventReceivedEventArgs> transportEventReceivedObserver;
    private readonly EventObserver<ErrorReceivedEventArgs> transportErrorReceivedObserver;
    private readonly EventObserver<UnknownMessageReceivedEventArgs> transportUnknownMessageReceivedObserver;
    private readonly EventObserver<LogMessageEventArgs> transportLogMessageObserver;
    private readonly EventObserver<EventHandlerErrorOccurredEventArgs> transportEventHandlerErrorOccurredObserver;
    private readonly EventObserver<ConnectionLostEventArgs> transportConnectionLostObserver;

    private readonly ObservableEventSource<EventReceivedEventArgs> eventReceivedEventSource;
    private readonly ObservableEventSource<ErrorReceivedEventArgs> errorReceivedEventSource;
    private readonly ObservableEventSource<UnknownMessageReceivedEventArgs> unknownMessageReceivedEventSource;
    private readonly ObservableEventSource<EventHandlerErrorOccurredEventArgs> eventHandlerErrorOccurredEventSource;
    private readonly ObservableEventSource<LogMessageEventArgs> logMessageEventSource;
    private readonly ObservableEventSource<ConnectionLostEventArgs> connectionLostEventSource;

    private readonly BuiltInModuleExecutor moduleExecutor;
    private readonly Transport transport;
    private readonly ConcurrentDictionary<string, Module> modules = [];
    private readonly ConcurrentDictionary<string, EventInvoker> eventInvokers = [];
    private readonly EventNamePrefixMap<EventInvoker> eventPrefixInvokers = new();
    private readonly object registrationLock = new();

    // Track when constructor work is completed for custom event registration observability.
    private readonly bool isInitializationComplete = false;

    // Note: Interlocked operations provide necessary memory barriers; volatile keyword not required
    private int isDisposedFlag = 0;

    /// <summary>
    /// Initializes a new instance of the <see cref="BiDiDriver" /> class.
    /// </summary>
    public BiDiDriver()
        : this(DefaultCommandWaitTimeout, new Transport())
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="BiDiDriver" /> class with the specified
    /// default command wait timeout.
    /// </summary>
    /// <param name="defaultCommandWaitTimeout">The default timeout to wait for a command to complete.</param>
    public BiDiDriver(TimeSpan defaultCommandWaitTimeout)
        : this(defaultCommandWaitTimeout, new Transport())
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="BiDiDriver" /> class with the specified
    /// <see cref="Transport"/>.
    /// </summary>
    /// <param name="transport">The protocol transport object used to communicate with the browser.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="transport"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// Thrown when the <see cref="Transport.State"/> property of the supplied <paramref name="transport"/> is other than
    /// <see cref="TransportState.Disconnected"/>.
    /// </exception>
    /// <remarks>
    /// <para>
    /// Using this constructor will use the value of <see cref="DefaultCommandWaitTimeout"/> as the
    /// timeout for commands with this driver.
    /// </para>
    /// <para>
    /// <strong>Ownership:</strong> a driver takes ownership of the transport passed to it.
    /// <see cref="DisposeAsync"/> disposes the transport, which in turn disposes its
    /// <see cref="Connection"/>. A transport shared between drivers is therefore torn down for
    /// every one of them as soon as the first is disposed, so a shared transport must outlive all
    /// of its drivers, or the drivers must not be disposed. Additionally, a transport must be
    /// disconnected when passed to the driver, as the driver must register modules and events
    /// with the transport, and cannot do so once a connection has been started.
    /// </para>
    /// </remarks>
    public BiDiDriver(Transport transport)
        : this(DefaultCommandWaitTimeout, transport)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="BiDiDriver" /> class with the specified
    /// default command wait timeout and <see cref="Transport" />.
    /// </summary>
    /// <param name="defaultCommandWaitTimeout">
    /// The default timeout to wait for a command to complete. Must be non-negative and no greater than the
    /// maximum timer duration supported by the runtime (about 49.7 days; about 24.8 days on .NET Framework),
    /// or <see cref="Timeout.InfiniteTimeSpan"/> to wait indefinitely.
    /// </param>
    /// <param name="transport">The protocol transport object used to communicate with the browser.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="transport"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="defaultCommandWaitTimeout"/> is negative (other than <see cref="Timeout.InfiniteTimeSpan"/>)
    /// or exceeds the maximum supported timer duration.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when the <see cref="Transport.State"/> property of the supplied <paramref name="transport"/> is other than
    /// <see cref="TransportState.Disconnected"/>.
    /// </exception>
    /// <remarks>
    /// <para>
    /// This constructor is used when you need to provide a custom <see cref="Transport"/> instance,
    /// typically for advanced scenarios such as:
    /// <list type="bullet">
    /// <item><description>Using a custom <see cref="Connection"/> implementation with specific timeout configurations</description></item>
    /// <item><description>Sharing a transport across multiple driver instances (not recommended for typical usage)</description></item>
    /// <item><description>Integrating with specialized connection management frameworks</description></item>
    /// </list>
    /// </para>
    /// <para>
    /// <strong>Ownership:</strong> a driver takes ownership of the transport passed to it.
    /// <see cref="DisposeAsync"/> disposes the transport, which in turn disposes its
    /// <see cref="Connection"/>. A transport shared between drivers is therefore torn down for
    /// every one of them as soon as the first is disposed, so a shared transport must outlive all
    /// of its drivers, or the drivers must not be disposed. Additionally, a transport must be
    /// disconnected when passed to the driver, as the driver must register modules and events
    /// with the transport, and cannot do so once a connection has been started.
    /// </para>
    /// <para>
    /// Most users should use the simpler <see cref="BiDiDriver(TimeSpan)"/> constructor instead,
    /// which creates a default WebSocket-based transport automatically.
    /// </para>
    /// </remarks>
    public BiDiDriver(TimeSpan defaultCommandWaitTimeout, Transport transport)
    {
        if (!TimeoutUtilities.IsValidTimeout(defaultCommandWaitTimeout))
        {
            throw new ArgumentOutOfRangeException(nameof(defaultCommandWaitTimeout), TimeoutUtilities.GetInvalidTimeoutMessage("Default command wait timeout"));
        }

        if (transport is null)
        {
            throw new ArgumentNullException(nameof(transport), "The transport parameter must not be null");
        }

        TransportState transportState = transport.State;
        if (transportState != TransportState.Disconnected)
        {
            throw new ArgumentException($"The transport must be disconnected; its current state is {transportState}", nameof(transport));
        }

        this.DefaultCommandTimeout = defaultCommandWaitTimeout;

        this.transport = transport;

        // Described, because a failure in dispatching to the driver's own observers, such as event data that is
        // not of the type registered for the event, is reported as a failure of the observer that dispatches it.
        this.transportEventReceivedObserver = this.transport.OnEventReceived.AddObserver(this.OnTransportEventReceivedAsync, description: "driver dispatch of protocol events to modules and driver observers");
        this.transportErrorReceivedObserver = this.transport.OnUnexpectedErrorReceived.AddObserver(this.OnTransportErrorEventReceivedAsync, description: "driver dispatch of unexpected errors");
        this.transportUnknownMessageReceivedObserver = this.transport.OnUnknownMessageReceived.AddObserver(this.OnTransportUnknownMessageReceivedAsync, description: "driver dispatch of unknown messages");
        this.transportLogMessageObserver = this.transport.OnLogMessage.AddObserver(this.OnTransportLogMessageAsync, description: "driver dispatch of transport log messages");
        this.transportEventHandlerErrorOccurredObserver = this.transport.OnEventHandlerErrorOccurred.AddObserver(this.OnTransportEventHandlerErrorOccurredAsync, description: "driver dispatch of event handler errors");
        this.transportConnectionLostObserver = this.transport.OnConnectionLost.AddObserver(this.OnTransportConnectionLostAsync, description: "driver dispatch of connection loss");

        this.eventReceivedEventSource = this.CreateEventSource<EventReceivedEventArgs>(EventReceivedEventName);
        this.errorReceivedEventSource = this.CreateEventSource<ErrorReceivedEventArgs>(UnexpectedErrorReceivedEventName);
        this.unknownMessageReceivedEventSource = this.CreateEventSource<UnknownMessageReceivedEventArgs>(UnknownMessageReceivedEventName);
        this.eventHandlerErrorOccurredEventSource = this.CreateEventSource<EventHandlerErrorOccurredEventArgs>(EventHandlerErrorOccurredEventName);
        this.logMessageEventSource = this.CreateEventSource<LogMessageEventArgs>(LogMessageEventName);
        this.connectionLostEventSource = this.CreateEventSource<ConnectionLostEventArgs>(ConnectionLostEventName);

        this.moduleExecutor = new(this);

        this.Bluetooth = new BluetoothModule(this.moduleExecutor);
        this.RegisterModuleCore(this.Bluetooth);

        this.Browser = new BrowserModule(this.moduleExecutor);
        this.RegisterModuleCore(this.Browser);

        this.BrowsingContext = new BrowsingContextModule(this.moduleExecutor);
        this.RegisterModuleCore(this.BrowsingContext);

        this.DigitalCredentials = new DigitalCredentialsModule(this.moduleExecutor);
        this.RegisterModuleCore(this.DigitalCredentials);

        this.Emulation = new EmulationModule(this.moduleExecutor);
        this.RegisterModuleCore(this.Emulation);

        this.Input = new InputModule(this.moduleExecutor);
        this.RegisterModuleCore(this.Input);

        this.Log = new LogModule(this.moduleExecutor);
        this.RegisterModuleCore(this.Log);

        this.Network = new NetworkModule(this.moduleExecutor);
        this.RegisterModuleCore(this.Network);

        this.Permissions = new PermissionsModule(this.moduleExecutor);
        this.RegisterModuleCore(this.Permissions);

        this.Script = new ScriptModule(this.moduleExecutor);
        this.RegisterModuleCore(this.Script);

        this.Session = new SessionModule(this.moduleExecutor);
        this.RegisterModuleCore(this.Session);

        this.Speculation = new SpeculationModule(this.moduleExecutor);
        this.RegisterModuleCore(this.Speculation);

        this.Storage = new StorageModule(this.moduleExecutor);
        this.RegisterModuleCore(this.Storage);

        this.UserAgentClientHints = new UserAgentClientHintsModule(this.moduleExecutor);
        this.RegisterModuleCore(this.UserAgentClientHints);

        this.WebExtension = new WebExtensionModule(this.moduleExecutor);
        this.RegisterModuleCore(this.WebExtension);

        this.isInitializationComplete = true;
    }

    /// <summary>
    /// Gets an observable event that notifies when a protocol event is received from protocol transport.
    /// </summary>
    public ObservableEvent<EventReceivedEventArgs> OnEventReceived => this.eventReceivedEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies when a protocol error is received from protocol transport.
    /// </summary>
    public ObservableEvent<ErrorReceivedEventArgs> OnUnexpectedErrorReceived => this.errorReceivedEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies when an unknown message is received from protocol transport.
    /// </summary>
    public ObservableEvent<UnknownMessageReceivedEventArgs> OnUnknownMessageReceived => this.unknownMessageReceivedEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies when an error occurs in an observer of an observable event.
    /// </summary>
    /// <remarks>
    /// This event is for diagnostic and observability purposes, and does not prevent
    /// the propagation of the error back to the Transport class.
    /// </remarks>
    public ObservableEvent<EventHandlerErrorOccurredEventArgs> OnEventHandlerErrorOccurred => this.eventHandlerErrorOccurredEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies when a log message is emitted by this driver.
    /// </summary>
    public ObservableEvent<LogMessageEventArgs> OnLogMessage => this.logMessageEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies when an established connection ends without the client stopping
    /// it: the remote end closed it, as when the browser exits, or it failed.
    /// </summary>
    /// <remarks>
    /// It is raised after the events received before the loss, once the session has been torn down:
    /// <see cref="IsStarted"/> is <see langword="false"/> and commands with no reply have failed. Starting the driver
    /// again from inside an observer waits for the loop that runs it, as for any event observer, so restart from
    /// outside the observer, or from one added with <see cref="ObservableEventHandlerOptions.RunHandlerAsynchronously"/>.
    /// It is not raised when the driver is stopped, nor for a
    /// connection lost while it is being established, which fails <see cref="StartAsync(string, CancellationToken)"/> instead.
    /// If the driver has been started again before the loss could be reported, because an observer held up the loop for
    /// longer than <see cref="ITransportConfiguration.ShutdownTimeout"/>, a warning is logged instead.
    /// </remarks>
    public ObservableEvent<ConnectionLostEventArgs> OnConnectionLost => this.connectionLostEventSource.Event;

    /// <summary>
    /// Gets the bluetooth module as described in the W3C Web Bluetooth Specification.
    /// </summary>
    public BluetoothModule Bluetooth { get; private set; }

    /// <summary>
    /// Gets the browser module as described in the WebDriver BiDi protocol.
    /// </summary>
    public BrowserModule Browser { get; private set; }

    /// <summary>
    /// Gets the browsingContext module as described in the WebDriver BiDi protocol.
    /// </summary>
    public BrowsingContextModule BrowsingContext { get; private set; }

    /// <summary>
    /// Gets the digitalCredentials module as described in the W3C Digital Credentials specification.
    /// </summary>
    public DigitalCredentialsModule DigitalCredentials { get; private set; }

    /// <summary>
    /// Gets the emulation module as described in the WebDriver BiDi protocol.
    /// </summary>
    public EmulationModule Emulation { get; private set; }

    /// <summary>
    /// Gets the input module as described in the WebDriver BiDi protocol.
    /// </summary>
    public InputModule Input { get; private set; }

    /// <summary>
    /// Gets the log module as described in the WebDriver BiDi protocol.
    /// </summary>
    public LogModule Log { get; private set; }

    /// <summary>
    /// Gets the network module as described in the WebDriver BiDi protocol.
    /// </summary>
    public NetworkModule Network { get; private set; }

    /// <summary>
    /// Gets the permissions module as described in the W3C Permissions Specification.
    /// </summary>
    public PermissionsModule Permissions { get; private set; }

    /// <summary>
    /// Gets the script module as described in the WebDriver BiDi protocol.
    /// </summary>
    public ScriptModule Script { get; private set; }

    /// <summary>
    /// Gets the session module as described in the WebDriver BiDi protocol.
    /// </summary>
    public SessionModule Session { get; private set; }

    /// <summary>
    /// Gets the speculation module as described in the W3C Community Group Prerendering specification.
    /// </summary>
    public SpeculationModule Speculation { get; private set; }

    /// <summary>
    /// Gets the storage module as described in the WebDriver BiDi protocol.
    /// </summary>
    public StorageModule Storage { get; private set; }

    /// <summary>
    /// Gets the user agent client hints module as described in the W3C Community Group User Agent Client Hints specification.
    /// </summary>
    public UserAgentClientHintsModule UserAgentClientHints { get; private set; }

    /// <summary>
    /// Gets the web extension module as described in the WebDriver BiDi protocol.
    /// </summary>
    public WebExtensionModule WebExtension { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the driver has started communication with the remote end of the WebDriver BiDi protocol.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This property returns <see langword="true"/> after <see cref="StartAsync(string, CancellationToken)"/> completes successfully
    /// and remains <see langword="true"/> until <see cref="StopAsync(CancellationToken)"/> is called or the connection is lost.
    /// </para>
    /// <para>
    /// The value reflects the state the transport itself tracks across its own connect and disconnect
    /// operations; it is not a live query of the underlying <see cref="Connection.IsActive"/>. The two
    /// can therefore disagree briefly: a connection that reaches end-of-file, for example, reports
    /// itself inactive before the transport's disconnection handling has run and cleared this value.
    /// </para>
    /// <para>
    /// Use this property to check driver state before executing commands or during cleanup operations.
    /// </para>
    /// <para>
    /// <strong>Important timing restriction:</strong> Modules (<see cref="RegisterModule(Module)"/>),
    /// custom events (<see cref="RegisterEvent{T}(string, Func{EventInfo{T}, Task})"/>), and type info resolvers
    /// (<see cref="RegisterTypeInfoResolver(IJsonTypeInfoResolver)"/>) must be registered
    /// <em>before</em> calling <see cref="StartAsync(string, CancellationToken)"/>; attempting any of these after the
    /// driver has started throws an <see cref="InvalidOperationException"/>. Adding observers to an
    /// <see cref="ObservableEvent{T}"/> with <see cref="ObservableEvent{T}.AddObserver(Func{T, Task}, ObservableEventHandlerOptions, string)"/>
    /// is not restricted and may be done at any time, before or after the driver has started.
    /// </para>
    /// </remarks>
    public virtual bool IsStarted => this.transport.State == TransportState.Connected;

    /// <summary>
    /// Gets the default timeout to wait for a command to complete. This timeout is specified in
    /// the constructor and is used by the <see cref="ExecuteCommandAsync{T}(CommandParameters{T}, TimeSpan?, CancellationToken)"/>
    /// overloads when a command timeout is not explicitly provided.
    /// </summary>
    public virtual TimeSpan DefaultCommandTimeout { get; private set; }

    /// <summary>
    /// Gets the tunable settings of the transport this driver communicates through.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The settings live on the transport, and this property is how a driver created with
    /// <see cref="BiDiDriver()"/> or <see cref="BiDiDriver(TimeSpan)"/> reaches them: those constructors
    /// create the transport themselves, so there is no other reference to it. A driver constructed with
    /// <see cref="BiDiDriver(TimeSpan, Transport)"/> or <see cref="BiDiDriver(Transport)"/> may equally
    /// use the transport it was handed.
    /// </para>
    /// <para>
    /// Setting a value here is the same as setting it on the transport; there is no driver-level copy.
    /// </para>
    /// </remarks>
    public virtual ITransportConfiguration TransportConfiguration => this.transport;

    /// <summary>
    /// Gets the observable state of the transport this driver communicates through.
    /// </summary>
    /// <remarks>
    /// Every value is a snapshot that may be stale by the time the caller observes it, and none of them
    /// throws at any point of the driver's lifecycle, so they are safe to poll. <see cref="IsStarted"/>
    /// answers the common question more directly; use
    /// <see cref="ITransportDiagnostics.State"/> when the states it collapses into
    /// <see langword="false"/> need to be told apart.
    /// </remarks>
    public virtual ITransportDiagnostics TransportDiagnostics => this.transport;

    /// <summary>
    /// Gets the callback used to report errors thrown by event handlers to the underlying transport.
    /// </summary>
    Func<EventObserverErrorInfo, Task> IEventObserverErrorReporter.EventObserverErrorReporter => this.ReportObservableEventObserverError;

    /// <summary>
    /// Gets a value indicating whether this driver is disposed.
    /// Use this property to ensure thread-safe operations for checking disposal state.
    /// </summary>
    protected bool IsDisposed => Interlocked.CompareExchange(ref this.isDisposedFlag, 0, 0) == 1;

    /// <summary>
    /// Asynchronously starts the communication with the remote end of the WebDriver BiDi protocol.
    /// </summary>
    /// <param name="connectionString">The connection string used to connect to the remote end. Usually the URL to the WebSocket used to communicate with the remote end.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled.</param>
    /// <returns>The task object representing the asynchronous operation.</returns>
    /// <exception cref="WebDriverBiDiConnectionException">Thrown when the driver has already been started, or when the underlying <see cref="Connection"/> refuses to open.</exception>
    /// <exception cref="WebDriverBiDiTimeoutException">
    /// Thrown when the underlying <see cref="Connection"/> is not established within its
    /// <see cref="Connection.StartupTimeout"/>. The default WebSocket connection retries until that
    /// budget is exhausted before reporting the failure this way.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown by the default WebSocket connection when <paramref name="connectionString"/> is not valid
    /// for the connection type. For the default <see cref="WebSocketConnection"/>, this exception would
    /// be thrown when the connection string is not an absolute URI, or when its scheme is neither <c>ws</c>
    /// nor <c>wss</c>. A different <see cref="Connection"/> type, such as <see cref="PipeConnection"/>,
    /// validates its own connection string and may not throw this.
    /// </exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled, or when <see cref="StopAsync(CancellationToken)"/> is called before the driver has started.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when attempting to call this method after the driver is disposed.</exception>
    /// <remarks>
    /// Starting begins a new session and clears the errors the previous session accumulated under
    /// <see cref="TransportErrorBehavior.Collect"/>. Those errors are thrown only by
    /// <see cref="StopAsync(CancellationToken)"/>. After a remote disconnect the driver is already stopped
    /// (<see cref="IsStarted"/> is <see langword="false"/>), so this method proceeds; to observe the errors
    /// collected by the session that was lost, call <see cref="StopAsync(CancellationToken)"/>, which throws them,
    /// before starting again. Starting directly discards them.
    /// </remarks>
    public virtual async Task StartAsync(string connectionString, CancellationToken cancellationToken = default)
    {
        this.ThrowIfDisposed();

        // ConnectAsync publishes the transport's Connecting state before its first await and rolls it
        // back to Disconnected on failure, so the driver holds no start flag of its own: RegisterModule
        // and RegisterEvent reject once the transport leaves the Disconnected state, and a failed start
        // re-opens registration automatically.
        await this.transport.ConnectAsync(connectionString, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Asynchronously stops the communication with the remote end of the WebDriver BiDi protocol.
    /// </summary>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled.</param>
    /// <returns>The task object representing the asynchronous operation.</returns>
    /// <exception cref="AggregateException">
    /// Thrown when <see cref="TransportErrorBehavior.Collect"/> is configured
    /// for any error category and one or more errors were collected during
    /// the session. The aggregated exceptions describe the collected errors.
    /// </exception>
    /// <exception cref="WebDriverBiDiTimeoutException">Thrown when exclusive access to the transport's connection is not obtained within <see cref="ITransportConfiguration.ConnectionLockTimeout"/>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    /// <remarks>
    /// If the driver is still starting, that start is ended, and <see cref="StartAsync"/> throws
    /// <see cref="OperationCanceledException"/>.
    /// Canceling <paramref name="cancellationToken"/> before the driver begins to stop leaves it started. Canceling it
    /// later cuts short the wait for messages already received to be processed: the driver still stops, and this
    /// method then throws. Errors collected during the session are not lost; a further call throws them.
    /// If the session has already ended, because the connection was lost or an earlier call was canceled, this method
    /// waits, for at most <see cref="ITransportConfiguration.ShutdownTimeout"/>, for the messages already received to be
    /// processed, and then throws the errors collected. Called from an observer that is handling one of those messages,
    /// or the loss itself, it does not wait, and throws the errors collected so far.
    /// Otherwise, do not await this method, or disposal, in an event handler that runs synchronously. The stop waits for
    /// the handlers of the messages already received, so such a handler would wait for itself until
    /// <see cref="ITransportConfiguration.ShutdownTimeout"/> elapses. Signal the code that owns the driver instead.
    /// </remarks>
    public virtual Task StopAsync(CancellationToken cancellationToken = default)
    {
        // Registration legality is derived entirely from the transport's State (registration re-opens
        // once teardown returns the transport to Disconnected), so the driver keeps no flag to clear
        // here and simply delegates the teardown to the transport.
        return this.transport.DisconnectAsync(cancellationToken);
    }

    /// <summary>
    /// Asynchronously sends a command to the remote end of the WebDriver BiDi protocol and waits for a response.
    /// The result type is inferred from the command parameters.
    /// </summary>
    /// <typeparam name="T">The expected type of the result of the command.</typeparam>
    /// <param name="commandParameters">The object containing settings for the command, including parameters.</param>
    /// <param name="commandTimeout">
    /// The timeout to wait for the command to be sent and to complete, or <see langword="null"/> to use <see cref="DefaultCommandTimeout"/>.
    /// Must be non-negative and no greater than the maximum timer duration supported by the runtime, or
    /// <see cref="Timeout.InfiniteTimeSpan"/> to wait indefinitely.
    /// </param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Defaults to <see cref="CancellationToken.None"/>, if unspecified.</param>
    /// <returns>The task object representing the asynchronous operation.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="commandTimeout"/> is negative (other than <see cref="Timeout.InfiniteTimeSpan"/>) or exceeds the maximum supported timer duration.</exception>
    /// <exception cref="WebDriverBiDiCommandException">Thrown if an error occurs during the execution of the command.</exception>
    /// <exception cref="WebDriverBiDiSerializationException">Thrown if the command parameters cannot be serialized, or the response cannot be deserialized.</exception>
    /// <exception cref="WebDriverBiDiTimeoutException">Thrown if the command execution exceeds the specified timeout.</exception>
    /// <exception cref="WebDriverBiDiConnectionException">Thrown if the connection is interrupted during command execution.</exception>
    /// <exception cref="WebDriverBiDiException">Thrown if the command is cancelled, returns a null value, or does not return a result of the correct object type.</exception>
    /// <exception cref="AggregateException">Thrown when <see cref="WebDriverBiDi.Protocol.TransportErrorBehavior.Terminate"/> is in effect and two or more errors have been recorded during the session; a single recorded error is thrown as a <see cref="WebDriverBiDiException"/> whose <see cref="Exception.InnerException"/> is that error.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when attempting to call this method after the driver is disposed.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="commandParameters"/> is null.</exception>
    public virtual Task<T> ExecuteCommandAsync<T>(CommandParameters<T> commandParameters, TimeSpan? commandTimeout = null, CancellationToken cancellationToken = default)
        where T : CommandResult
    {
        return this.ExecuteCommandAsync<T>((CommandParameters)commandParameters, commandTimeout, cancellationToken);
    }

    /// <summary>
    /// Asynchronously sends a command to the remote end of the WebDriver BiDi protocol and waits for a response.
    /// </summary>
    /// <typeparam name="T">The expected type of the result of the command.</typeparam>
    /// <param name="commandParameters">The object containing settings for the command, including parameters.</param>
    /// <param name="commandTimeout">
    /// The timeout to wait for the command to be sent and to complete, or <see langword="null"/> to use <see cref="DefaultCommandTimeout"/>.
    /// Must be non-negative and no greater than the maximum timer duration supported by the runtime, or
    /// <see cref="Timeout.InfiniteTimeSpan"/> to wait indefinitely.
    /// </param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Defaults to <see cref="CancellationToken.None"/>, if unspecified.</param>
    /// <returns>The task object representing the asynchronous operation.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="commandTimeout"/> is negative (other than <see cref="Timeout.InfiniteTimeSpan"/>) or exceeds the maximum supported timer duration.</exception>
    /// <exception cref="WebDriverBiDiCommandException">Thrown if an error occurs during the execution of the command.</exception>
    /// <exception cref="WebDriverBiDiSerializationException">Thrown if the command parameters cannot be serialized, or the response cannot be deserialized.</exception>
    /// <exception cref="WebDriverBiDiTimeoutException">Thrown if the command execution exceeds the specified timeout.</exception>
    /// <exception cref="WebDriverBiDiConnectionException">Thrown if the connection is interrupted during command execution.</exception>
    /// <exception cref="WebDriverBiDiException">Thrown if the command is cancelled, returns a null value, or does not return a result of the correct object type.</exception>
    /// <exception cref="AggregateException">Thrown when <see cref="WebDriverBiDi.Protocol.TransportErrorBehavior.Terminate"/> is in effect and two or more errors have been recorded during the session; a single recorded error is thrown as a <see cref="WebDriverBiDiException"/> whose <see cref="Exception.InnerException"/> is that error.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when attempting to call this method after the driver is disposed.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="commandParameters"/> is null.</exception>
    public virtual async Task<T> ExecuteCommandAsync<T>(CommandParameters commandParameters, TimeSpan? commandTimeout = null, CancellationToken cancellationToken = default)
        where T : CommandResult
    {
        this.ThrowIfDisposed();
        if (commandParameters is null)
        {
            throw new ArgumentNullException(nameof(commandParameters), $"Command parameters may not be null; must be a parameters object expecting a result of type {typeof(T)}");
        }

        commandTimeout ??= this.DefaultCommandTimeout;
        if (!TimeoutUtilities.IsValidTimeout(commandTimeout.Value))
        {
            throw new ArgumentOutOfRangeException(nameof(commandTimeout), TimeoutUtilities.GetInvalidTimeoutMessage("Command timeout"));
        }

        // The timeout covers sending the command as well as waiting for its response.
        long startTimestamp = this.transport.TimeProvider.GetTimestamp();
        Command command = await this.SendCommandAsync(commandParameters, commandTimeout.Value, cancellationToken).ConfigureAwait(false);
        try
        {
            TimeSpan remainingTimeout = TimeoutUtilities.GetRemainingTimeout(commandTimeout.Value, this.transport.TimeProvider.GetElapsedTime(startTimestamp));
            bool commandCompleted = await command.WaitForCompletionAsync(remainingTimeout, cancellationToken).ConfigureAwait(false);
            if (!commandCompleted)
            {
                // The wait expired, but a response can land in the instant before the command is
                // canceled. CancelCommand reports whether the cancellation actually took effect; if
                // it did not, the command has already completed and its outcome is handled below
                // exactly like any other completion.
                if (this.transport.CancelCommand(command, CommandCancellationReason.TimedOut))
                {
                    WebDriverBiDiEventSource.RaiseEvent.CommandTimeout(this.transport.ConnectionId, command.SessionId, command.CommandId, commandParameters.MethodName, Convert.ToInt64(commandTimeout.Value.TotalMilliseconds));
                    throw new WebDriverBiDiTimeoutException($"Timed out executing command {commandParameters.MethodName} after {commandTimeout.Value.TotalMilliseconds} milliseconds");
                }
            }
        }
        catch (OperationCanceledException)
        {
            this.transport.CancelCommand(command, CommandCancellationReason.Canceled);
            throw;
        }

        if (!command.TryGetResult(out CommandResult? result))
        {
            // Some code coverage tools do not recognize full coverage when using
            // ExceptionDispatchInfo.Throw() to throw the exception; They see a
            // closing brace as unreachable. To work around this, we can omit the
            // braces for the single-line if statement. However, this runs afoul
            // of the coding style rules for this project, which require braces
            // for all control blocks. Therefore, we disable those style rules
            // for this block only.
#pragma warning disable IDE0011, SA1503
            if (command.ThrownException is not null)
                ExceptionDispatchInfo.Capture(command.ThrownException).Throw();
#pragma warning restore IDE0011, SA1503

            if (command.IsCanceled)
            {
                throw new WebDriverBiDiException($"Command {commandParameters.MethodName} with id {command.CommandId} was canceled before a result was received");
            }
        }

        // This is purely defensive. The transport should never complete a command
        // with a null result, but if it does, that's an error condition that we want
        // to report explicitly rather than having it manifest as a null reference
        // exception later in the code.
        if (result is null)
        {
            throw new WebDriverBiDiException($"Result for command {commandParameters.MethodName} with id {command.CommandId} is unexpectedly null");
        }

        if (result.IsError)
        {
            if (result is not ErrorResult errorResponse)
            {
                throw new WebDriverBiDiException($"Could not convert error response from transport for {nameof(this.ExecuteCommandAsync)} to ErrorResult");
            }

            throw new WebDriverBiDiCommandException($"Received {errorResponse.ErrorCode} '{errorResponse.ErrorType}' error executing command {commandParameters.MethodName}: {errorResponse.ErrorMessage}", errorResponse);
        }

        if (result is not T convertedResult)
        {
            throw new WebDriverBiDiException($"Could not convert response from transport for {nameof(this.ExecuteCommandAsync)} to {typeof(T)}");
        }

        return convertedResult;
    }

    /// <summary>
    /// Registers an event to be raised by the remote end of the WebDriver BiDi protocol.
    /// </summary>
    /// <typeparam name="T">The type of data that will be raised by the event.</typeparam>
    /// <param name="eventName">The name of the event to raise.</param>
    /// <param name="eventInvoker">The delegate taking a single parameter of type T used to invoke the event.</param>
    /// <exception cref="ArgumentException">Thrown when the specified event name is already registered with this driver, or when the event name is null or empty.</exception>
    /// <exception cref="ArgumentNullException">Thrown when the event invoker argument is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when attempting to call this method after the driver is disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown when attempting to call this method after the driver has been started.</exception>
    /// <remarks>
    /// The driver's constructor registers the events of the built-in modules without calling this method,
    /// so an override observes only registrations made after the driver has been constructed, such as
    /// those of a custom module passed to <see cref="RegisterModule(Module)"/>.
    /// </remarks>
    public virtual void RegisterEvent<T>(string eventName, Func<EventInfo<T>, Task> eventInvoker)
    {
        this.RegisterEventCore(eventName, eventInvoker);
    }

    /// <summary>
    /// Registers every event whose name begins with a prefix, for a family of events whose names are not known
    /// in advance. An event registered by its exact name with <see cref="RegisterEvent{T}(string, Func{EventInfo{T}, Task})"/>
    /// is raised through that registration instead.
    /// </summary>
    /// <typeparam name="T">The type of data that will be raised by the events.</typeparam>
    /// <param name="eventNamePrefix">The prefix of the names of the events to raise, which must end in a period.</param>
    /// <param name="eventInvoker">The delegate taking a single parameter of type T used to invoke the events.</param>
    /// <exception cref="ArgumentException">Thrown when the prefix is <see langword="null"/> or does not end in a period, or when it contains, or is contained by, a prefix already registered with its transport, by this driver or by another that shares the transport.</exception>
    /// <exception cref="ArgumentNullException">Thrown when the event invoker argument is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when attempting to call this method after the driver is disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown when attempting to call this method after the driver has been started.</exception>
    public virtual void RegisterEventPrefix<T>(string eventNamePrefix, Func<EventInfo<T>, Task> eventInvoker)
    {
        this.RegisterEventPrefixCore(eventNamePrefix, eventInvoker);
    }

    /// <summary>
    /// Registers a module for use with this driver.
    /// </summary>
    /// <param name="module">The module object.</param>
    /// <exception cref="ArgumentException">Thrown when attempting to register a module with a name that has already been registered.</exception>
    /// <exception cref="ArgumentNullException">Thrown when the module argument is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when attempting to call this method after the driver is disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown when attempting to call this method after the driver has been started.</exception>
    /// <remarks>
    /// <para>
    /// <strong>Critical timing restriction:</strong> Modules must be registered <em>before</em> calling
    /// <see cref="StartAsync(string, CancellationToken)"/>. Once the driver has started, module registration
    /// is locked to prevent race conditions with event handling.
    /// </para>
    /// <para>
    /// <strong>Thread safety:</strong> This method is thread-safe and can be safely called from multiple
    /// threads concurrently. Two locks cooperate to make that so. A registration lock serializes concurrent
    /// registrations with one another, and the transport tests its own lifecycle state and performs the
    /// registration under the same lock it uses to publish the start of a connect. A registration therefore
    /// either completes in full while the transport is still idle, or is rejected because it is not; it
    /// cannot land part-way through a <see cref="StartAsync(string, CancellationToken)"/> running on another
    /// thread. The check is against the transport's state, not <see cref="IsStarted"/>: registration is
    /// rejected once the transport has left <c>Disconnected</c>, which is as soon as a connect is in flight,
    /// and <see cref="IsStarted"/> is still false at that point.
    /// </para>
    /// <para>
    /// This method is used for registering custom modules that extend the WebDriver BiDi protocol.
    /// All standard modules (Browser, BrowsingContext, Script, Network, etc.) are registered automatically
    /// during driver construction and do not need explicit registration.
    /// </para>
    /// <para>
    /// The driver's constructor registers the built-in modules without calling this method,
    /// so an override observes only registrations made after the driver has been constructed.
    /// </para>
    /// <para>
    /// Example usage:
    /// <code>
    /// BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
    /// driver.RegisterModule(new CustomModule(driver));  // Must be before StartAsync
    /// await driver.StartAsync(webSocketUrl);
    /// </code>
    /// </para>
    /// </remarks>
    public virtual void RegisterModule(Module module)
    {
        this.RegisterModuleCore(module);
    }

    /// <summary>
    /// Gets a module from the set of registered modules for this driver.
    /// </summary>
    /// <typeparam name="T">A module object which is a subclass of <see cref="Module"/>.</typeparam>
    /// <param name="moduleName">The name of the module to return.</param>
    /// <returns>The protocol module object.</returns>
    /// <exception cref="ArgumentException">Thrown when the specified module name is not registered with this driver, or when the module name is null or empty.</exception>
    /// <exception cref="InvalidCastException">Thrown when the registered module object is not of the expected type.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when attempting to call this method after the driver is disposed.</exception>
    public virtual T GetModule<T>(string moduleName)
        where T : Module
    {
        this.ThrowIfDisposed();
        if (string.IsNullOrEmpty(moduleName))
        {
            throw new ArgumentException("Module name may not be null or empty", nameof(moduleName));
        }

        if (!this.modules.TryGetValue(moduleName, out Module? module))
        {
            throw new ArgumentException($"Module '{moduleName}' is not registered with this driver", nameof(moduleName));
        }

        if (module is not T)
        {
            throw new InvalidCastException($"Module '{moduleName}' is registered with this driver, but the module object is not of type {typeof(T)}");
        }

        return (T)module;
    }

    /// <summary>
    /// Registers an additional <see cref="IJsonTypeInfoResolver"/> for JSON serialization
    /// and deserialization. This allows custom types, such as those from user-defined modules,
    /// to be serialized in AOT scenarios where reflection-based serialization is unavailable.
    /// This method must be called while the driver is not started: before the first call to
    /// <see cref="StartAsync(string, CancellationToken)"/>, or after a call to
    /// <see cref="StopAsync(CancellationToken)"/>. Resolvers registered earlier remain in effect.
    /// </summary>
    /// <param name="resolver">The type info resolver to add. Registering the same instance again has no effect.</param>
    /// <exception cref="ArgumentNullException">Thrown when the resolver argument is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">Thrown if the driver has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown if the driver has already been started.</exception>
    public virtual void RegisterTypeInfoResolver(IJsonTypeInfoResolver resolver)
    {
        this.ThrowIfDisposed();
        if (resolver is null)
        {
            throw new ArgumentNullException(nameof(resolver), "Type info resolver may not be null");
        }

        // The transport will do the registration, and throw the proper exception if the
        // transport is already connected (and thus the driver is started).
        this.transport.RegisterTypeInfoResolver(resolver);
    }

    /// <summary>
    /// Asynchronously releases the resources used by this driver instance.
    /// </summary>
    /// <returns>A task that represents the asynchronous dispose operation.</returns>
    /// <remarks>
    /// If any <see cref="TransportErrorBehavior"/> is <see cref="TransportErrorBehavior.Collect"/>,
    /// the collected exceptions are thrown only by <see cref="StopAsync"/>. <see cref="DisposeAsync"/>
    /// catches and logs them at <see cref="WebDriverBiDiLogLevel.Warn"/> level and does not rethrow.
    /// Call <see cref="StopAsync"/> first to observe them.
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
    /// Gets a value indicating whether a message at the given level would be raised on
    /// <see cref="OnLogMessage"/>, so that a caller can avoid building a message that would be discarded.
    /// </summary>
    /// <param name="level">The <see cref="WebDriverBiDiLogLevel"/> of the message the caller would raise.</param>
    /// <returns><see langword="true"/> if such a message would be raised; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// A message is raised only when its level is at or above <see cref="ITransportConfiguration.LogLevel"/> and
    /// <see cref="OnLogMessage"/> has at least one observer.
    /// <see cref="Protocol.Connection.IsLogLevelEnabled"/> and
    /// <see cref="Protocol.Transport.IsLogLevelEnabled"/> answer the same question for their own layer.
    /// <see cref="WebDriverBiDiLogLevel.Off"/> is never enabled. It selects "no messages at all" when
    /// assigned to <see cref="ITransportConfiguration.LogLevel"/>, and is not a level a message can carry; without the explicit
    /// test it would compare as enabled against every setting, because it is the highest value.
    /// </remarks>
    public bool IsLogLevelEnabled(WebDriverBiDiLogLevel level)
    {
        return level != WebDriverBiDiLogLevel.Off && level >= this.transport.LogLevel && this.OnLogMessage.CurrentObserverCount > 0;
    }

    /// <summary>
    /// Asynchronously releases the resources used by this driver instance.
    /// Override this method in derived classes to add custom cleanup logic.
    /// </summary>
    /// <returns>A task that represents the asynchronous dispose operation.</returns>
    protected virtual async ValueTask DisposeAsyncCore()
    {
        // Otherwise an operation that has not finished holds the connection. A stop would wait for it, which the
        // transport's own disposal does not.
        if (await this.transport.BeginDisposalAsync().ConfigureAwait(false))
        {
            try
            {
                await this.StopAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                await this.LogAsync($"Unexpected exception during disposal: {ex.Message}", WebDriverBiDiLogLevel.Warn).ConfigureAwait(false);
            }
        }

        // After a connection loss, it is this disposal that waits for the messages received before the loss, so
        // the observers that forward them are removed only afterwards.
        await this.transport.DisposeAsync().ConfigureAwait(false);

        await this.transportEventReceivedObserver.DisposeAsync().ConfigureAwait(false);
        await this.transportErrorReceivedObserver.DisposeAsync().ConfigureAwait(false);
        await this.transportUnknownMessageReceivedObserver.DisposeAsync().ConfigureAwait(false);
        await this.transportLogMessageObserver.DisposeAsync().ConfigureAwait(false);
        await this.transportEventHandlerErrorOccurredObserver.DisposeAsync().ConfigureAwait(false);
        await this.transportConnectionLostObserver.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Asynchronously raises a logging event at the specified log level.
    /// </summary>
    /// <param name="message">The log message to raise in the event.</param>
    /// <param name="logLevel">The <see cref="WebDriverBiDiLogLevel"/> at which to raise the event.</param>
    /// <returns>The task object representing the asynchronous operation.</returns>
    /// <remarks>
    /// <para>
    /// A message below <see cref="ITransportConfiguration.LogLevel"/> is discarded rather than raised.
    /// </para>
    /// <para>
    /// This method never throws for a failure in an observer of <see cref="OnLogMessage"/>;
    /// such a failure is routed through the observer-error pipeline, where it is governed
    /// by <see cref="ITransportConfiguration.EventHandlerExceptionBehavior"/>.
    /// </para>
    /// </remarks>
    protected async Task LogAsync(string message, WebDriverBiDiLogLevel logLevel)
    {
        if (!this.IsLogLevelEnabled(logLevel))
        {
            return;
        }

        // A failing log observer is reported by the observer itself, through the event's reporter, so it
        // does not propagate into whatever operation happened to emit the log message; disposal in
        // particular is not interrupted.
        await this.logMessageEventSource.NotifyObserversAsync(new LogMessageEventArgs(message, logLevel, LoggerComponentName)).ConfigureAwait(false);
    }

    /// <summary>
    /// Marks this <see cref="BiDiDriver"/> as disposed. Use this method to ensure
    /// thread-safe operations for setting object being disposed.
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
    /// Sends a command, giving up when the timeout elapses or the caller cancels. A command whose message has not
    /// begun to be written is then never sent. One being written is left to finish in the background, because
    /// abandoning a message part-way would end the session for every other command.
    /// </summary>
    private async Task<Command> SendCommandAsync(CommandParameters commandParameters, TimeSpan commandTimeout, CancellationToken cancellationToken)
    {
        CancellationTokenSource sendCancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Task<Command> sendTask = this.transport.SendCommandAsync(commandParameters, sendCancellationTokenSource.Token);
        if (!sendTask.IsCompleted)
        {
            try
            {
                await TimeoutUtilities.WaitAsync(sendTask, this.transport.TimeProvider, commandTimeout, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception) when (sendTask.IsCompleted)
            {
                // The send's own outcome is observed below.
            }
            catch (TimeoutException)
            {
                _ = this.AbandonSendAsync(sendTask, sendCancellationTokenSource, commandParameters, commandTimeout, CommandCancellationReason.TimedOut);
                throw new WebDriverBiDiTimeoutException($"Timed out executing command {commandParameters.MethodName} after {commandTimeout.TotalMilliseconds} milliseconds, before it was sent. Either the remote end has stopped reading from the connection, or the command was issued from an observer invoked by an operation that must finish first; run such an observer asynchronously with ObservableEventHandlerOptions.RunHandlerAsynchronously.");
            }
            catch (OperationCanceledException)
            {
                _ = this.AbandonSendAsync(sendTask, sendCancellationTokenSource, commandParameters, commandTimeout, CommandCancellationReason.Canceled);
                throw;
            }
        }

        using (sendCancellationTokenSource)
        {
            try
            {
                return await sendTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
            {
                // Names the caller's token rather than the linked one, which the caller has never seen.
                throw new OperationCanceledException(ex.Message, ex, cancellationToken);
            }
        }
    }

    private async Task AbandonSendAsync(Task<Command> sendTask, CancellationTokenSource sendCancellationTokenSource, CommandParameters commandParameters, TimeSpan commandTimeout, CommandCancellationReason reason)
    {
        using (sendCancellationTokenSource)
        {
            await CancellationUtilities.CancelAsync(sendCancellationTokenSource, this.LogAsync).ConfigureAwait(false);
            try
            {
                // Cancel the command once it is sent, so that its response is recognized and discarded.
                Command command = await sendTask.ConfigureAwait(false);
                if (this.transport.CancelCommand(command, reason) && reason == CommandCancellationReason.TimedOut)
                {
                    WebDriverBiDiEventSource.RaiseEvent.CommandTimeout(this.transport.ConnectionId, command.SessionId, command.CommandId, commandParameters.MethodName, Convert.ToInt64(commandTimeout.TotalMilliseconds));
                }
            }
            catch (Exception)
            {
                // The command was not sent, and the caller has already been told that it did not complete.
            }
        }
    }

    private Task ReportObservableEventObserverError(EventObserverErrorInfo errorInfo)
    {
        // A failure in an observer of the driver's own OnEventHandlerErrorOccurred must not be
        // reported by raising the transport's error-occurred event: the driver forwards that
        // event back into its own OnEventHandlerErrorOccurred, which would re-invoke the same
        // failing observer in an unbounded feedback loop. Capture such a failure without
        // notifying. The transport applies the same guard for its own error-occurred event.
        bool notifyObservers = errorInfo.ObservableEventName != EventHandlerErrorOccurredEventName;
        return this.transport.ReportEventObserverErrorAsync(errorInfo, notifyObservers);
    }

    private ObservableEventSource<T> CreateEventSource<T>(string eventName)
        where T : WebDriverBiDiEventArgs
    {
        ObservableEventSource<T> eventSource = new(eventName);
        eventSource.SetObserverErrorReporter(this.ReportObservableEventObserverError);
        return eventSource;
    }

    private void RegisterModuleCore(Module module)
    {
        this.ThrowIfDisposed();
        if (module is null)
        {
            throw new ArgumentNullException(nameof(module), "Module object may not be null");
        }

        // Action for registering a module, executed under Transport's connection state lock
        // so that it can only be executed while the Transport is disconnected, and cannot
        // interleave with a call to Transport.ConnectAsync().
        void RegistrationAction()
        {
            if (!this.modules.TryAdd(module.ModuleName, module))
            {
                throw new ArgumentException($"A module with the name '{module.ModuleName}' has already been registered", nameof(module));
            }
        }

        lock (this.registrationLock)
        {
            // The transport owns the lifecycle state: registration is rejected once the transport has
            // left the Disconnected state (a connect is in flight or completed) and is legal again once
            // a teardown returns it to Disconnected.
            if (!this.transport.TryExecuteWhileDisconnected(RegistrationAction))
            {
                throw new InvalidOperationException("Cannot register a module after the driver has started");
            }

            if (this.isInitializationComplete)
            {
                WebDriverBiDiEventSource.RaiseEvent.CustomModuleRegistered(this.transport.ConnectionId, string.Empty, module.ModuleName);
            }
        }
    }

    private void RegisterEventCore<T>(string eventName, Func<EventInfo<T>, Task> eventInvoker)
    {
        this.ThrowIfDisposed();
        if (string.IsNullOrEmpty(eventName))
        {
            throw new ArgumentException("Event name may not be null or empty", nameof(eventName));
        }

        if (eventInvoker is null)
        {
            throw new ArgumentNullException(nameof(eventInvoker), "Event invoker may not be null");
        }

        void RegistrationAction()
        {
            if (!this.eventInvokers.TryAdd(eventName, new EventInvoker<T>(eventInvoker)))
            {
                throw new ArgumentException($"An event named '{eventName}' has already been registered.", nameof(eventName));
            }

            this.transport.RegisterEventMessage<T>(eventName);
        }

        this.ExecuteEventRegistration<T>(eventName, RegistrationAction);
    }

    private void RegisterEventPrefixCore<T>(string eventNamePrefix, Func<EventInfo<T>, Task> eventInvoker)
    {
        this.ThrowIfDisposed();
        if (eventInvoker is null)
        {
            throw new ArgumentNullException(nameof(eventInvoker), "Event invoker may not be null");
        }

        void RegistrationAction()
        {
            // The transport goes first because a prefix can be registered with it directly, and it rejects
            // an overlap; nothing is then left half registered here.
            this.transport.RegisterEventMessagePrefix<T>(eventNamePrefix);
            this.eventPrefixInvokers.Add(eventNamePrefix, new EventInvoker<T>(eventInvoker));
        }

        this.ExecuteEventRegistration<T>(eventNamePrefix, RegistrationAction);
    }

    private void ExecuteEventRegistration<T>(string registeredName, Action registrationAction)
    {
        lock (this.registrationLock)
        {
            // The transport owns the lifecycle state: registration is rejected once the transport has
            // left the Disconnected state (a connect is in flight or completed) and is legal again once
            // a teardown returns it to Disconnected. The action runs under the transport's connection
            // state lock, so it cannot interleave with a call to Transport.ConnectAsync().
            if (!this.transport.TryExecuteWhileDisconnected(registrationAction))
            {
                throw new InvalidOperationException("Cannot register an event after the driver has started");
            }

            if (this.isInitializationComplete)
            {
                WebDriverBiDiEventSource.RaiseEvent.CustomEventRegistered(this.transport.ConnectionId, string.Empty, registeredName, typeof(T).ToString());
            }
        }
    }

    private async Task OnTransportEventReceivedAsync(EventReceivedEventArgs e)
    {
        // The module-level dispatch (to typed events such as Log.OnEntryAdded) and the
        // driver-level OnEventReceived dispatch are independent. A failing observer of either is
        // reported by the observer itself, through its event's reporter, so neither stage throws
        // for an observer's failure. The module-level dispatch can still fail on its own account,
        // as when the event data is not of the registered type, or when a module's invoker throws;
        // such a failure must not prevent OnEventReceived observers from being notified, so it is
        // captured, the second stage is run, and the failure is rethrown afterwards, to be
        // reported through the transport like any other observer failure.
        Exception? invokerException = null;
        if (this.eventInvokers.TryGetValue(e.EventName, out EventInvoker? invoker) || this.eventPrefixInvokers.TryGetValue(e.EventName, out invoker))
        {
            try
            {
                await invoker.InvokeEventAsync(e.EventData, e.AdditionalData, e.AdditionalEventProperties).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                invokerException = ex;
            }
        }

        await this.eventReceivedEventSource.NotifyObserversAsync(e).ConfigureAwait(false);

#pragma warning disable IDE0011, SA1503
        if (invokerException is not null)
            ExceptionDispatchInfo.Capture(invokerException).Throw();
#pragma warning restore IDE0011, SA1503
    }

    private Task OnTransportErrorEventReceivedAsync(ErrorReceivedEventArgs e)
    {
        return this.errorReceivedEventSource.NotifyObserversAsync(e);
    }

    private Task OnTransportUnknownMessageReceivedAsync(UnknownMessageReceivedEventArgs e)
    {
        return this.unknownMessageReceivedEventSource.NotifyObserversAsync(e);
    }

    private Task OnTransportEventHandlerErrorOccurredAsync(EventHandlerErrorOccurredEventArgs e)
    {
        return this.eventHandlerErrorOccurredEventSource.NotifyObserversAsync(e);
    }

    private Task OnTransportLogMessageAsync(LogMessageEventArgs e)
    {
        return this.logMessageEventSource.NotifyObserversAsync(e);
    }

    private Task OnTransportConnectionLostAsync(ConnectionLostEventArgs e)
    {
        return this.connectionLostEventSource.NotifyObserversAsync(e);
    }

    /// <summary>
    /// The module host the driver constructs its built-in modules with. It registers their events
    /// without calling the virtual <see cref="BiDiDriver.RegisterEvent{T}(string, Func{EventInfo{T}, Task})"/>,
    /// so an override is never invoked from the driver's constructor, before the derived class's
    /// constructor has run. Every other member forwards to the driver, including its virtual members, so
    /// overrides still apply to the modules' commands.
    /// </summary>
    private sealed class BuiltInModuleExecutor : IBiDiModuleHost, IEventObserverErrorReporter
    {
        private readonly BiDiDriver driver;

        public BuiltInModuleExecutor(BiDiDriver driver)
        {
            this.driver = driver;
        }

        public Func<EventObserverErrorInfo, Task> EventObserverErrorReporter => ((IEventObserverErrorReporter)this.driver).EventObserverErrorReporter;

        public Task<T> ExecuteCommandAsync<T>(CommandParameters<T> commandParameters, TimeSpan? commandTimeout = null, CancellationToken cancellationToken = default)
            where T : CommandResult
        {
            return this.driver.ExecuteCommandAsync(commandParameters, commandTimeout, cancellationToken);
        }

        public Task<T> ExecuteCommandAsync<T>(CommandParameters commandParameters, TimeSpan? commandTimeout = null, CancellationToken cancellationToken = default)
            where T : CommandResult
        {
            return this.driver.ExecuteCommandAsync<T>(commandParameters, commandTimeout, cancellationToken);
        }

        public void RegisterEvent<T>(string eventName, Func<EventInfo<T>, Task> eventInvoker)
        {
            this.driver.RegisterEventCore(eventName, eventInvoker);
        }

        public void RegisterEventPrefix<T>(string eventNamePrefix, Func<EventInfo<T>, Task> eventInvoker)
        {
            this.driver.RegisterEventPrefixCore(eventNamePrefix, eventInvoker);
        }

        public void RegisterTypeInfoResolver(IJsonTypeInfoResolver resolver)
        {
            this.driver.transport.RegisterTypeInfoResolver(resolver);
        }
    }
}
