namespace WebDriverBiDi.Protocol;

using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests that canceling a stop, or a command, reaches what it waits for, and leaves the session usable when the stop
/// had not begun to end it.
/// </summary>
public class StopCancellationTests
{
    private const string Url = "ws://localhost";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestCancelingAStopCancelsTheShutdownOfTheConnection(bool isSendInProgress)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        StoppableConnection connection = new();
        await using LockableTransport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        await driver.StartAsync(Url, cancellationToken);
        Task? sendTask = null;
        if (isSendInProgress)
        {
            // The stop first stops the connection to interrupt the send, and again once the send has ended.
            sendTask = transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken);
            await connection.SendStarted.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        }

        using CancellationTokenSource stopTokenSource = new();
        Task stopTask = driver.StopAsync(stopTokenSource.Token);
        CancellationToken observedToken = await connection.StopStarted.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        Assert.True(observedToken.CanBeCanceled);
        stopTokenSource.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await stopTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken));
        Assert.Equal(TransportState.Disconnected, transport.State);
        if (sendTask is not null)
        {
            await Assert.ThrowsAnyAsync<Exception>(async () => await sendTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken));
        }
    }

    [Fact]
    public async Task TestStopCanceledWhileItWaitsForTheLockLeavesTheSessionUsable()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestWebSocketConnection connection = new();
        await using LockableTransport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        await driver.StartAsync(Url, cancellationToken);
        await transport.LockAsync();
        try
        {
            using CancellationTokenSource stopTokenSource = new();
            Task stopTask = driver.StopAsync(stopTokenSource.Token);
            Assert.False(stopTask.IsCompleted);
            stopTokenSource.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await stopTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken));
        }
        finally
        {
            transport.Unlock();
        }

        await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken).WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        Assert.Contains("module.command", connection.DataSent);
        Assert.Equal(TransportState.Connected, transport.State);
        Assert.Equal(0, connection.StopCallCount);
    }

    [Fact]
    public async Task TestCommandWithACanceledTokenIsNotSent()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        await driver.StartAsync(Url, cancellationToken);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await driver.ExecuteCommandAsync<TestCommandResult>(new TestCommandParameters("module.command"), cancellationToken: new CancellationToken(true)));

        Assert.Null(connection.DataSent);
    }

    private sealed class LockableTransport(Connection connection) : Transport(connection)
    {
        public Task LockAsync() => this.AcquireConnectionLockAsync();

        public void Unlock() => this.ReleaseConnectionLock();
    }

    /// <summary>
    /// A connection whose sends last until its session ends, and whose stops last until they are canceled.
    /// </summary>
    private sealed class StoppableConnection : Connection
    {
        private readonly TaskCompletionSource sendStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<CancellationToken> stopStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private volatile bool isOpen;

        public override ConnectionKind ConnectionKind => ConnectionKind.WebSocket;

        public Task SendStarted => this.sendStarted.Task;

        /// <summary>
        /// Gets a task whose result is the token the first stop received.
        /// </summary>
        public Task<CancellationToken> StopStarted => this.stopStarted.Task;

        protected override bool IsConnectionOpen => this.isOpen;

        protected override Task StartConnectionAsync(CancellationToken cancellationToken)
        {
            this.isOpen = true;
            return Task.CompletedTask;
        }

        protected override async Task StopConnectionAsync(CancellationToken cancellationToken)
        {
            this.isOpen = false;
            this.stopStarted.TrySetResult(cancellationToken);
            if (cancellationToken.CanBeCanceled)
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
        }

        protected override Task SendConnectionDataAsync(ReadOnlyMemory<byte> messageBuffer, CancellationToken cancellationToken = default)
        {
            this.sendStarted.TrySetResult();
            return Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }

        protected override ValueTask DisposeAsyncCore() => default;

        protected override Task ReceiveDataAsync()
        {
            return Task.WhenAny(Task.Delay(Timeout.InfiniteTimeSpan, this.ConnectionCancellationToken));
        }
    }
}
