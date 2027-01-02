namespace WebDriverBiDi.TestUtilities;

using System.Buffers;
using System.Text.Json;
using System.Threading.Tasks;
using Protocol;
using WebDriverBiDi;

public class TestTransport : Transport
{
    private int deserializeThrowCount;

    public TestTransport(WebSocketConnection connection, TimeProvider? timeProvider = null) : base(connection)
    {
        if (timeProvider is not null)
        {
            this.TimeProvider = timeProvider;
        }
    }

    public long LastTestCommandId => this.LastCommandId;

    public int TestPendingCommandCount => this.PendingCommands.PendingCommandCount;

    /// <summary>
    /// Gets a value indicating whether the current pending command collection still accepts commands, which is
    /// what tells a session left standing from one whose collection a teardown has closed.
    /// </summary>
    public bool TestIsAcceptingCommands => this.PendingCommands.IsAcceptingCommands;

    /// <summary>
    /// Gets the number of canceled commands the current session's pending command collection remembers, so
    /// that a test can assert which value of <see cref="Transport.MaxTrackedCanceledCommands"/> the session
    /// was created with.
    /// </summary>
    public uint TestMaxTrackedCanceledCommands => this.PendingCommands.MaxTrackedCanceledCommands;

    public bool IsDisposed { get; private set; }

    /// <summary>
    /// Gets or sets the exception that releasing the resources of this transport fails with.
    /// </summary>
    public Exception? ReleaseFailure { get; set; }

    /// <summary>
    /// Gets or sets an action to run as a command is serialized, after it was found that the transport is connected.
    /// </summary>
    public Action? CommandSerializing { get; set; }

    public bool ReturnCustomValue { get; set; }

    public bool ShouldCancelCommand { get; set; }

    public bool ReturnUncompletedCommand { get; set; }

    /// <summary>
    /// Gets or sets the <see cref="TestCommand.CompletionBehavior"/> applied to the command returned
    /// when <see cref="ReturnUncompletedCommand"/> is set.
    /// </summary>
    public Func<TestCommand, bool>? UncompletedCommandBehavior { get; set; }

    public CommandResult? CustomReturnValue { get; set; }

    /// <summary>
    /// Gets or sets a function whose task holds up the processing of each message.
    /// </summary>
    public Func<Task>? MessageProcessingGate { get; set; }

    /// <summary>
    /// Gets or sets a callback invoked when the message-processing loop reaches the gate, before awaiting it.
    /// </summary>
    public Action? MessageProcessingStarted { get; set; }

    /// <summary>
    /// Gets or sets a callback invoked after an unhandled error is captured by the
    /// Transport unhandled error mechanism.
    /// Used for precise test synchronization.
    /// </summary>
    public Action? AfterUnhandledErrorCaptured { get; set; }

    private TaskCompletionSource unhandledErrorCapturedSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Gets or sets the number of remaining calls to <see cref="DeserializeMessage"/>
    /// that should throw an <see cref="InvalidOperationException"/> instead of
    /// deserializing normally. Each throwing call decrements the counter.
    /// </summary>
    public int DeserializeThrowCount { get => this.deserializeThrowCount; set => this.deserializeThrowCount = value; }

    public override async Task<Command> SendCommandAsync(CommandParameters commandParameters, CancellationToken cancellationToken = default)
    {
        if (this.ReturnUncompletedCommand)
        {
            return new TestCommand(this.LastCommandId, commandParameters) { CompletionBehavior = this.UncompletedCommandBehavior };
        }

        if (this.ShouldCancelCommand)
        {
            Command returnedCommand = new(this.LastCommandId, commandParameters, this.TimeProvider);
            returnedCommand.Cancel();
            return returnedCommand;
        }

        if (this.ReturnCustomValue)
        {
            Command returnedCommand = new(this.LastCommandId, commandParameters, this.TimeProvider);
            if (this.CustomReturnValue is null)
            {
                returnedCommand.SetResult(null!);
            }
            else
            {
                returnedCommand.SetResult(this.CustomReturnValue);
            }

            return returnedCommand;
        }

        return await base.SendCommandAsync(commandParameters, cancellationToken);
    }

    public Connection GetConnection()
    {
        return this.Connection;
    }

    /// <summary>
    /// Registers an arbitrary type for an event name, bypassing the normal
    /// EventMessage&lt;T&gt; wrapping. Used to test deserialization failure paths
    /// where the deserialized type is not an EventMessage.
    /// </summary>
    public void RegisterInvalidEventMessageType(string eventName, Type type)
    {
        this.AddEventMessageType(eventName, type);
    }

    /// <summary>
    /// Waits until the late-fault continuation has recorded an exception into the transport's
    /// collected-error store for the given behavior. Waiting only for the handler body to complete is not
    /// sufficient, because the capture happens on a continuation after the handler returns.
    /// </summary>
    /// <param name="timeout">A safety bound. The wait ends when the error is captured, not when this elapses.</param>
    /// <param name="errorBehavior">The behavior whose collected errors are of interest.</param>
    /// <returns><see langword="true"/> if an error was captured for that behavior.</returns>
    /// <remarks>
    /// Each capture completes the current signal and installs a fresh one, so a wait resumes on the next
    /// capture rather than on a timer. The signal is snapshotted <em>before</em> the predicate is tested: a
    /// capture landing between the two would otherwise complete a signal this loop has already replaced,
    /// and the wait would hang until the safety bound even though the condition it wanted had been met.
    /// </remarks>
    public async Task<bool> WaitForCollectedEventHandlerExceptionAsync(TimeSpan timeout, TransportErrorBehavior errorBehavior)
    {
        UnhandledErrorCollection unhandledErrors = this.UnhandledErrors;
        using CancellationTokenSource safetyBound = new(timeout);
        while (true)
        {
            Task nextCapture = Volatile.Read(ref this.unhandledErrorCapturedSignal).Task;
            if (unhandledErrors.HasUnhandledErrors(errorBehavior))
            {
                return true;
            }

            try
            {
                await nextCapture.WaitAsync(safetyBound.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return unhandledErrors.HasUnhandledErrors(errorBehavior);
            }
        }
    }

    protected override IncomingMessage CreateIncomingMessage(IMemoryOwner<byte> owner, int length)
    {
        bool throwOnDeserialization = Interlocked.Decrement(ref this.deserializeThrowCount) >= 0;
        return new TestIncomingMessage(owner, length, throwOnDeserialization);
    }

    protected override byte[] SerializeCommand(Command command)
    {
        this.CommandSerializing?.Invoke();
        return base.SerializeCommand(command);
    }

    protected override async Task ProcessMessageAsync(IncomingMessage packet, PendingCommandCollection pendingCommands)
    {
        if (this.MessageProcessingGate is not null)
        {
            // Hold the message-processing loop deterministically, without a timed delay, so a test can
            // observe the transport's behavior while a message is still in flight.
            this.MessageProcessingStarted?.Invoke();
            await this.MessageProcessingGate().ConfigureAwait(false);
        }

        await base.ProcessMessageAsync(packet, pendingCommands).ConfigureAwait(false);
    }

    protected override async ValueTask DisposeAsyncCore()
    {
        this.IsDisposed = true;
        await base.DisposeAsyncCore().ConfigureAwait(false);
        if (this.ReleaseFailure is not null)
        {
            throw this.ReleaseFailure;
        }
    }

    /// <summary>
    /// Gets or sets the exception that the override of <see cref="CaptureUnhandledError"/> throws.
    /// </summary>
    public Exception? CaptureFailure { get; set; }

    /// <summary>
    /// Captures an error as the failure of an event handler.
    /// </summary>
    /// <param name="exception">The error to capture.</param>
    public void CaptureEventHandlerError(Exception exception)
    {
        this.CaptureUnhandledError(UnhandledErrorKind.EventHandlerException, exception, "Simulated failure of an event handler");
    }

    protected override void CaptureUnhandledError(UnhandledErrorKind errorType, Exception ex, string terminalReason)
    {
        if (this.CaptureFailure is not null)
        {
            throw this.CaptureFailure;
        }

        base.CaptureUnhandledError(errorType, ex, terminalReason);

        // Release anyone waiting on the previous signal and arm a fresh one, so a later capture can be
        // awaited too. Exchanging before completing means a waiter that snapshotted the old signal is
        // woken, while one arriving afterwards waits on the new one.
        TaskCompletionSource capturedSignal = Interlocked.Exchange(
            ref this.unhandledErrorCapturedSignal,
            new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
        capturedSignal.TrySetResult();

        this.AfterUnhandledErrorCaptured?.Invoke();
    }
}
