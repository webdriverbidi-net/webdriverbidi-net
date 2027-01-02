namespace WebDriverBiDi.Internal;

using WebDriverBiDi.Protocol;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests that a custom connection or transport whose cancellation callbacks throw does not interrupt the operation
/// that cancels, and that what they throw is logged.
/// </summary>
public class CancellationUtilitiesTests
{
    private const string Url = "ws://localhost";
    private const string CallbackFailure = "Simulated callback failure";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestConnectionLossIsReportedWhenTheCallbackOfASendThrows(bool isRemoteDisconnect)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        CallbackConnection connection = new() { ThrowsFromSend = true };
        await using Transport transport = new(connection);
        Task callbackFailureLogged = ObserveCallbackFailure(transport.OnLogMessage);
        TaskCompletionSource connectionLost = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.OnConnectionLost.AddObserver(_ =>
        {
            connectionLost.TrySetResult();
        });
        await transport.ConnectAsync(Url, cancellationToken);
        Task<Command> sendTask = transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken);
        await connection.SendStarted.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        connection.EndReceiveLoop(isRemoteDisconnect);

        await connectionLost.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        await callbackFailureLogged.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        Assert.Equal(TransportState.Disconnected, transport.State);
        await Assert.ThrowsAnyAsync<Exception>(async () => await sendTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken));
    }

    [Fact]
    public async Task TestStopWaitsForTheReceiveLoopWhenACallbackThrows()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using CallbackConnection connection = new() { ThrowsFromSession = true };
        Task callbackFailureLogged = ObserveCallbackFailure(connection.OnLogMessage);
        await connection.StartAsync(Url, cancellationToken);

        bool isLoopAwaited = await connection.ReleaseLoopOnceAwaitedAsync(() => connection.StopAsync(cancellationToken), cancellationToken);

        Assert.True(isLoopAwaited);
        Assert.Empty(connection.ConnectionString);
        await callbackFailureLogged.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
    }

    [Fact]
    public async Task TestDisposalOfAClosedConnectionWaitsForTheReceiveLoopWhenACallbackThrows()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        CallbackConnection connection = new() { ThrowsFromSession = true };
        Task callbackFailureLogged = ObserveCallbackFailure(connection.OnLogMessage);
        await connection.StartAsync(Url, cancellationToken);
        connection.CloseChannel();

        bool isLoopAwaited = await connection.ReleaseLoopOnceAwaitedAsync(() => connection.DisposeAsync().AsTask(), cancellationToken);

        Assert.True(isLoopAwaited);
        Assert.True(connection.WasReceiveLoopCompletedAtRelease);
        await callbackFailureLogged.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
    }

    [Fact]
    public async Task TestDisconnectEndsAnAttemptToConnectWhoseCallbackThrows()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        CallbackConnection connection = new() { ThrowsFromStart = true };
        await using Transport transport = new(connection);
        Task callbackFailureLogged = ObserveCallbackFailure(transport.OnLogMessage);
        Task connectTask = transport.ConnectAsync(Url, cancellationToken);
        await connection.StartStarted.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        await transport.DisconnectAsync(cancellationToken).WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        Assert.Equal(TransportState.Disconnected, transport.State);
        await callbackFailureLogged.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await connectTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken));
    }

    [Fact]
    public async Task TestDisposalDisposesAConnectionWhoseCallbackThrows()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        CallbackConnection connection = new() { ThrowsFromStart = true };
        Transport transport = new(connection);
        Task callbackFailureLogged = ObserveCallbackFailure(transport.OnLogMessage);
        Task connectTask = transport.ConnectAsync(Url, cancellationToken);
        await connection.StartStarted.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        await transport.DisposeAsync().AsTask().WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        Assert.NotNull(connection.WasReceiveLoopCompletedAtRelease);
        await callbackFailureLogged.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await connectTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken));
    }

    [Fact]
    public async Task TestCommandSentAfterItTimedOutIsCanceledWhenACallbackThrows()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestWebSocketConnection connection = new();
        await using CallbackTransport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        Task callbackFailureLogged = ObserveCallbackFailure(driver.OnLogMessage);
        await driver.StartAsync(Url, cancellationToken);

        await Assert.ThrowsAsync<WebDriverBiDiTimeoutException>(async () => await driver.ExecuteCommandAsync<TestCommandResult>(new TestCommandParameters("module.command"), TimeSpan.Zero, cancellationToken));
        transport.ReleaseSend();

        CommandCancellationReason reason = await transport.CommandCanceled.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        Assert.Equal(CommandCancellationReason.TimedOut, reason);
        await callbackFailureLogged.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
    }

    [Fact]
    public async Task TestNothingIsLoggedWhenNoCallbackThrows()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        int canceledCount = 0;
        ScriptedConnection connection = new();
        connection.OnSend = (_, token) =>
        {
            token.Register(() => Interlocked.Increment(ref canceledCount));
            return Task.CompletedTask;
        };
        LogRecorder warnings = new(connection.OnLogMessage, entry => entry.Level == WebDriverBiDiLogLevel.Warn);
        await connection.StartAsync(Url, cancellationToken);
        await connection.SendDataAsync("{}"u8.ToArray(), cancellationToken);

        await connection.ReportRemoteDisconnectAsync();

        Assert.Equal(1, canceledCount);
        await warnings.FlushAsync(connection.RaiseLogMessageEventAsync, cancellationToken);
        Assert.Empty(warnings);
        await connection.DisposeAsync();
    }

    private static Task ObserveCallbackFailure(ObservableEvent<LogMessageEventArgs> logEvent)
    {
        TaskCompletionSource failureLogged = new(TaskCreationOptions.RunContinuationsAsynchronously);
        logEvent.AddObserver(e =>
        {
            if (e.Level == WebDriverBiDiLogLevel.Warn && e.Message.Contains("cancellation callback") && e.Message.Contains(CallbackFailure))
            {
                failureLogged.TrySetResult();
            }
        });
        return failureLogged.Task;
    }

    private static void ThrowWhenCanceled(CancellationToken cancellationToken)
    {
        cancellationToken.Register(() => throw new InvalidOperationException(CallbackFailure));
    }

    private sealed class CallbackConnection : Connection
    {
        private readonly TaskCompletionSource startStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource sendStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<bool> loopEnd = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource canceledLoopRelease = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TestTimeProvider clock = new();
        private volatile bool isOpen;

        public CallbackConnection()
        {
            this.TimeProvider = this.clock;
        }

        public override ConnectionKind ConnectionKind => ConnectionKind.WebSocket;

        public bool ThrowsFromStart { get; init; }

        public bool ThrowsFromSession { get; init; }

        public bool ThrowsFromSend { get; init; }

        public Task StartStarted => this.startStarted.Task;

        public Task SendStarted => this.sendStarted.Task;

        public bool IsReceiveLoopCompleted => this.DataReceiveTask?.IsCompleted ?? true;

        /// <summary>
        /// Gets a value indicating whether the receive loop had ended when the connection released its resources, or
        /// <see langword="null"/> if it has not released them.
        /// </summary>
        public bool? WasReceiveLoopCompletedAtRelease { get; private set; }

        protected override bool IsConnectionOpen => this.isOpen;

        /// <summary>
        /// Holds the canceled receive loop until the operation waits for it, or completes without waiting.
        /// </summary>
        /// <returns><see langword="true"/> if the operation waited for the loop.</returns>
        public async Task<bool> ReleaseLoopOnceAwaitedAsync(Func<Task> operation, CancellationToken cancellationToken)
        {
            // Waiting for the unfinished loop is what sets a timer, for the shutdown timeout.
            Task waitStarted = this.clock.WaitForTimerCreatedAsync(this.clock.TimerCount);
            Task operationTask = operation();
            Task firstCompleted = await Task.WhenAny(waitStarted, operationTask).WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
            this.canceledLoopRelease.TrySetResult();
            await operationTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
            return firstCompleted == waitStarted;
        }

        public void CloseChannel() => this.isOpen = false;

        public void EndReceiveLoop(bool isRemoteDisconnect) => this.loopEnd.TrySetResult(isRemoteDisconnect);

        protected override async Task StartConnectionAsync(CancellationToken cancellationToken)
        {
            if (this.ThrowsFromStart)
            {
                ThrowWhenCanceled(cancellationToken);
                this.startStarted.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }

            if (this.ThrowsFromSession)
            {
                ThrowWhenCanceled(this.ConnectionCancellationToken);
            }

            this.isOpen = true;
        }

        protected override Task StopConnectionAsync(CancellationToken cancellationToken)
        {
            this.isOpen = false;
            return Task.CompletedTask;
        }

        protected override async Task SendConnectionDataAsync(ReadOnlyMemory<byte> messageBuffer, CancellationToken cancellationToken = default)
        {
            if (this.ThrowsFromSend)
            {
                ThrowWhenCanceled(cancellationToken);
                this.sendStarted.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
        }

        protected override async Task ReceiveDataAsync()
        {
            Task canceled = Task.Delay(Timeout.InfiniteTimeSpan, this.ConnectionCancellationToken);
            if (await Task.WhenAny(this.loopEnd.Task, canceled) == canceled)
            {
                if (this.ThrowsFromSession)
                {
                    await this.canceledLoopRelease.Task;
                }

                return;
            }

            if (await this.loopEnd.Task)
            {
                await this.NotifyRemoteDisconnectedObserversAsync();
            }
            else
            {
                await this.NotifyConnectionErrorObserversAsync("Simulated connection error", new IOException("Simulated connection error"));
            }
        }

        protected override ValueTask DisposeAsyncCore()
        {
            this.WasReceiveLoopCompletedAtRelease = this.IsReceiveLoopCompleted;
            return default;
        }
    }

    private sealed class CallbackTransport(Connection connection) : Transport(connection)
    {
        private readonly TaskCompletionSource sendReleased = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<CommandCancellationReason> commandCanceled = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<CommandCancellationReason> CommandCanceled => this.commandCanceled.Task;

        public void ReleaseSend() => this.sendReleased.TrySetResult();

        public override bool CancelCommand(Command command, CommandCancellationReason reason = CommandCancellationReason.Canceled)
        {
            this.commandCanceled.TrySetResult(reason);
            return base.CancelCommand(command, reason);
        }

        public override async Task<Command> SendCommandAsync(CommandParameters commandData, CancellationToken cancellationToken = default)
        {
            ThrowWhenCanceled(cancellationToken);
            await this.sendReleased.Task;
            return await base.SendCommandAsync(commandData, CancellationToken.None);
        }
    }
}
