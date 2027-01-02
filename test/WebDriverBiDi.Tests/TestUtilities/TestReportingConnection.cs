namespace WebDriverBiDi.TestUtilities;

using System.Buffers;
using WebDriverBiDi.Protocol;

/// <summary>
/// A minimal custom <see cref="Connection"/>, of the kind a consumer of the library writes, whose receive loop ends
/// only when a test tells it to, and which reports that end through the base class.
/// </summary>
/// <remarks>
/// Its channel stays open after the receive loop ends, until the connection is stopped. That is the situation
/// <see cref="Connection.IsActive"/> must report correctly without any help from the implementation: an open
/// connection that nothing reads.
/// </remarks>
public sealed class TestReportingConnection : Connection
{
    private TaskCompletionSource<ReceiveLoopExit> loopExitSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource resourcesReleased = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource stopEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int isOpenFlag;
    private int startConnectionCallCount;
    private int stopConnectionCallCount;
    private int disposeCoreCallCount;

    public TestReportingConnection(TimeProvider? timeProvider = null)
    {
        if (timeProvider is not null)
        {
            this.TimeProvider = timeProvider;
        }
    }

    public override ConnectionKind ConnectionKind => ConnectionKind.WebSocket;

    /// <summary>
    /// Gets a value indicating whether the connection's channel is open, which is what the connection reports as
    /// <see cref="IsConnectionOpen"/>.
    /// </summary>
    public bool IsOpen => Interlocked.CompareExchange(ref this.isOpenFlag, 0, 0) == 1;

    public int StartConnectionCallCount => Interlocked.CompareExchange(ref this.startConnectionCallCount, 0, 0);

    public int StopConnectionCallCount => Interlocked.CompareExchange(ref this.stopConnectionCallCount, 0, 0);

    public int DisposeCoreCallCount => Interlocked.CompareExchange(ref this.disposeCoreCallCount, 0, 0);

    /// <summary>
    /// Gets the task the current session's receive loop runs on, or <see langword="null"/> before the first start.
    /// </summary>
    public Task? ReceiveLoopTask => this.DataReceiveTask;

    /// <summary>
    /// Gets or sets a value indicating whether stopping leaves the channel open, as a socket does when the remote
    /// end never answers its close handshake.
    /// </summary>
    public bool KeepOpenWhenStopped { get; set; }

    /// <summary>
    /// Gets or sets the exception the receive loop throws when the connection is stopped, rather than returning.
    /// </summary>
    public Exception? FaultWhenStopped { get; set; }

    /// <summary>
    /// Gets or sets the exception the receive loop throws after it has reported a connection error.
    /// </summary>
    public Exception? FaultAfterReporting { get; set; }

    /// <summary>
    /// Gets or sets a task that a start waits for before it opens the channel. The start ignores cancellation, as
    /// a custom connection's can.
    /// </summary>
    public Task? StartBarrier { get; set; }

    /// <summary>
    /// Gets or sets a task that the first stop waits for before it returns, as a stop waits for a close handshake.
    /// </summary>
    public Task? FirstStopBarrier { get; set; }

    /// <summary>
    /// Gets a task that completes when <see cref="DisposeAsyncCore"/> is called.
    /// </summary>
    public Task ResourcesReleased => this.resourcesReleased.Task;

    /// <summary>
    /// Gets a task that completes when <see cref="StopConnectionAsync"/> is called.
    /// </summary>
    public Task StopEntered => this.stopEntered.Task;

    protected override bool IsConnectionOpen => this.IsOpen;

    /// <summary>
    /// Logs a message through the connection's own <c>LogAsync</c>.
    /// </summary>
    /// <param name="message">The message to log.</param>
    /// <param name="level">The level at which to log it.</param>
    /// <returns>The task object representing the asynchronous operation.</returns>
    public Task RaiseLogMessageEventAsync(string message, WebDriverBiDiLogLevel level) => this.LogAsync(message, level);

    /// <summary>
    /// Ends the current session's receive loop by reporting that the remote end closed the connection.
    /// </summary>
    public void EndReceiveLoopWithRemoteDisconnect()
    {
        this.EndReceiveLoop(new ReceiveLoopExit(ReceiveLoopExitKind.RemoteDisconnect, null));
    }

    /// <summary>
    /// Ends the current session's receive loop by reporting a connection error.
    /// </summary>
    /// <param name="exception">The error the loop reports.</param>
    public void EndReceiveLoopWithConnectionError(Exception exception)
    {
        this.EndReceiveLoop(new ReceiveLoopExit(ReceiveLoopExitKind.ConnectionError, exception));
    }

    /// <summary>
    /// Ends the current session's receive loop by letting an exception escape it, without reporting anything, as a
    /// loop that does not catch every exception does.
    /// </summary>
    /// <param name="exception">The exception that escapes the loop.</param>
    public void EndReceiveLoopWithUnreportedFault(Exception exception)
    {
        this.EndReceiveLoop(new ReceiveLoopExit(ReceiveLoopExitKind.UnreportedFault, exception));
    }

    /// <summary>
    /// Ends the current session's receive loop by returning from it without reporting anything.
    /// </summary>
    public void EndReceiveLoopWithoutReporting()
    {
        this.EndReceiveLoop(new ReceiveLoopExit(ReceiveLoopExitKind.Unreported, null));
    }

    /// <summary>
    /// Delivers a message held in pooled memory, as a receive loop that already holds a complete message would.
    /// </summary>
    /// <param name="messageOwner">The owner of the memory holding the message.</param>
    /// <param name="messageLength">The length of the message within that memory.</param>
    /// <returns>The task object representing the asynchronous operation.</returns>
    public Task DeliverMessageAsync(IMemoryOwner<byte> messageOwner, int messageLength)
    {
        return this.NotifyDataReceivedObserverAsync(messageOwner, messageLength);
    }

    /// <summary>
    /// Delivers a message accumulated in a <see cref="MessageBuffer"/>, as a receive loop that assembles messages
    /// piece by piece would.
    /// </summary>
    /// <param name="messageBuffer">The buffer holding the accumulated message.</param>
    /// <returns>The task object representing the asynchronous operation.</returns>
    public Task DeliverMessageBufferAsync(MessageBuffer messageBuffer)
    {
        return this.NotifyDataReceivedObserverAsync(messageBuffer);
    }

    protected override async Task StartConnectionAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref this.startConnectionCallCount);
        if (this.StartBarrier is not null)
        {
            await this.StartBarrier.ConfigureAwait(false);
        }

        Interlocked.Exchange(ref this.loopExitSignal, new TaskCompletionSource<ReceiveLoopExit>(TaskCreationOptions.RunContinuationsAsynchronously));
        Interlocked.Exchange(ref this.isOpenFlag, 1);
    }

    protected override async Task StopConnectionAsync(CancellationToken cancellationToken)
    {
        int callCount = Interlocked.Increment(ref this.stopConnectionCallCount);
        this.stopEntered.TrySetResult();
        if (!this.KeepOpenWhenStopped)
        {
            Interlocked.Exchange(ref this.isOpenFlag, 0);
        }

        if (callCount == 1 && this.FirstStopBarrier is not null)
        {
            await this.FirstStopBarrier.ConfigureAwait(false);
        }
    }

    protected override Task SendConnectionDataAsync(ReadOnlyMemory<byte> messageBuffer, CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }

    protected override async Task ReceiveDataAsync()
    {
        CancellationToken connectionCancellationToken = this.ConnectionCancellationToken;
        Task<ReceiveLoopExit> exitTask = Interlocked.CompareExchange(ref this.loopExitSignal, null!, null!).Task;
        Task cancellationTask = Task.Delay(Timeout.InfiniteTimeSpan, connectionCancellationToken);
        if (await Task.WhenAny(exitTask, cancellationTask).ConfigureAwait(false) != exitTask)
        {
            // Stopped locally, which ends the loop without reporting anything.
            if (this.FaultWhenStopped is not null)
            {
                throw this.FaultWhenStopped;
            }

            return;
        }

        ReceiveLoopExit exit = await exitTask.ConfigureAwait(false);
        switch (exit.Kind)
        {
            case ReceiveLoopExitKind.RemoteDisconnect:
                await this.NotifyRemoteDisconnectedObserversAsync().ConfigureAwait(false);
                break;
            case ReceiveLoopExitKind.ConnectionError:
                await this.NotifyConnectionErrorObserversAsync($"Unexpected error during receive of data: {exit.Exception!.Message}", exit.Exception).ConfigureAwait(false);
                if (this.FaultAfterReporting is not null)
                {
                    throw this.FaultAfterReporting;
                }

                break;
            case ReceiveLoopExitKind.UnreportedFault:
                throw exit.Exception!;
        }
    }

    protected override ValueTask DisposeAsyncCore()
    {
        Interlocked.Increment(ref this.disposeCoreCallCount);
        this.resourcesReleased.TrySetResult();
        return default;
    }

    private void EndReceiveLoop(ReceiveLoopExit exit)
    {
        Interlocked.CompareExchange(ref this.loopExitSignal, null!, null!).TrySetResult(exit);
    }

    private enum ReceiveLoopExitKind
    {
        RemoteDisconnect,
        ConnectionError,
        UnreportedFault,
        Unreported,
    }

    private sealed class ReceiveLoopExit(ReceiveLoopExitKind kind, Exception? exception)
    {
        public ReceiveLoopExitKind Kind { get; } = kind;

        public Exception? Exception { get; } = exception;
    }
}
