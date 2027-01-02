namespace WebDriverBiDi.Protocol;

using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests that canceling a stop ends only its caller's wait, and that a canceled command is not sent.
/// </summary>
public class StopCancellationTests
{
    private const string Url = "ws://localhost";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Rule", "T-21")]
    public async Task TestCancelingAStopDoesNotShortenTheEnding(bool isSendInProgress)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestTimeProvider timeProvider = new();
        StoppableConnection connection = new(timeProvider);
        await using Transport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        await driver.StartAsync(Url, cancellationToken);
        Task? sendTask = null;
        if (isSendInProgress)
        {
            sendTask = transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken);
            await connection.SendStarted.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        }

        using CancellationTokenSource stopTokenSource = new();
        Task stopTask = driver.StopAsync(stopTokenSource.Token);
        CancellationToken observedToken = await connection.StopStarted.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        stopTokenSource.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await stopTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken));

        // Only the time limit of the connection ends its stop, and the session is over after that.
        Assert.False(observedToken.IsCancellationRequested);
        Assert.Equal(TransportState.Disconnecting, transport.State);
        Task secondStopTask = driver.StopAsync(cancellationToken);
        await timeProvider.AdvanceUntilCompletedAsync(secondStopTask, connection.ShutdownTimeout, cancellationToken);
        await secondStopTask;
        Assert.Equal(TransportState.Disconnected, transport.State);
        if (sendTask is not null)
        {
            await Assert.ThrowsAnyAsync<Exception>(async () => await sendTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken));
        }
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

    /// <summary>
    /// A connection whose sends last until its session ends, and whose stops last until they are canceled.
    /// </summary>
    private sealed class StoppableConnection : Connection
    {
        private readonly TaskCompletionSource sendStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<CancellationToken> stopStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private volatile bool isOpen;

        public StoppableConnection(TimeProvider timeProvider)
        {
            this.TimeProvider = timeProvider;
        }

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
