namespace WebDriverBiDi.Protocol;

using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests of sending data.
/// </summary>
public partial class ConnectionTests
{
    [Fact]
    public async Task TestSendOnOpenConnectionWhoseReceiveLoopEndedFailsImmediately()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        await using TestReportingConnection connection = new();
        TaskCompletionSource notified = new(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.OnConnectionError.AddObserver(e =>
        {
            notified.TrySetResult();
        });

        await connection.StartAsync(ConnectionString, testCancellationToken);
        connection.EndReceiveLoopWithConnectionError(new IOException("Simulated read failure"));
        await notified.Task.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);

        // A send on a connection nothing reads could never be answered, so it is refused rather than written.
        WebDriverBiDiConnectionException exception = await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(async () => await connection.SendDataAsync("data"u8.ToArray(), testCancellationToken));
        Assert.Contains("its receive loop has ended", exception.Message);
    }

    [Fact]
    [Trait("Rule", "C-12")]
    [Trait("Rule", "C-16")]
    [Trait("Rule", "C-51")]
    public async Task TestConcurrentSendsAreMadeOneAtATime()
    {
        const int SendCount = 20;
        List<byte> sent = [];
        ScriptedConnection connection = new()
        {
            OnSend = async (data, _) =>
            {
                await Task.Yield();
                sent.AddRange(data.ToArray());
            },
        };
        await connection.StartAsync(Url, TestToken);

        await WithinBoundAsync(Task.WhenAll(Enumerable.Range(0, SendCount).Select(i => Task.Run(() => connection.SendDataAsync(new byte[] { (byte)i, (byte)i }, TestToken)))));

        Assert.False(connection.IsOverlapped);
        Assert.Equal(SendCount, sent.Chunk(2).Select(pair => Assert.Single(pair.Distinct())).Distinct().Count());
        await connection.DisposeAsync();
    }

    [Fact]
    [Trait("Rule", "C-13")]
    [Trait("Rule", "C-57")]
    public async Task TestASendWaitsForTheOneAheadOfItForAtMostDataTimeout()
    {
        TestTimeProvider timeProvider = new();
        Gate send = new();
        ScriptedConnection connection = new(timeProvider) { OnSend = (_, token) => send.PassAsync(token), DataTimeout = TimeSpan.FromSeconds(7) };
        await connection.StartAsync(Url, TestToken);
        Task firstSend = connection.SendDataAsync(Message, TestToken);
        await send.Reached;

        Task secondSend = connection.SendDataAsync(Message, TestToken);
        timeProvider.Advance(connection.DataTimeout - TimeSpan.FromMilliseconds(1));
        Assert.False(secondSend.IsCompleted);
        timeProvider.Advance(TimeSpan.FromMilliseconds(1));
        await Assert.ThrowsAsync<WebDriverBiDiTimeoutException>(() => WithinBoundAsync(secondSend));

        // The one ahead of it has no limit of its own.
        Assert.False(firstSend.IsCompleted);
        send.Open();
        await WithinBoundAsync(firstSend);
        Assert.Equal(["StartConnectionAsync", "SendConnectionDataAsync"], connection.Calls);
        await connection.SendDataAsync(Message, TestToken);
        await connection.DisposeAsync();
    }

    [Theory]
    [Trait("Rule", "C-14")]
    [Trait("Rule", "C-15")]
    [Trait("Rule", "C-58")]
    [InlineData(SessionEnd.Stop)]
    [InlineData(SessionEnd.Dispose)]
    [InlineData(SessionEnd.Error)]
    [InlineData(SessionEnd.RemoteDisconnect)]
    public async Task TestTheEndOfTheSessionInterruptsTheSendInProgressAndTheOneThatWaits(SessionEnd end)
    {
        TestTimeProvider timeProvider = new();
        Gate send = new();
        using CancellationTokenSource callerTokenSource = new();
        ScriptedConnection connection = new(timeProvider) { OnSend = (_, token) => send.PassAsync(token), DataTimeout = Timeout.InfiniteTimeSpan };
        await connection.StartAsync(Url, TestToken);
        Task sendInProgress = connection.SendDataAsync(Message, callerTokenSource.Token);
        await send.Reached;
        Task waitingSend = connection.SendDataAsync(Message, TestToken);
        callerTokenSource.Cancel();
        Assert.False(sendInProgress.IsCompleted);

        Task endTask = EndSessionAsync(connection, end);
        await timeProvider.AdvanceUntilCompletedAsync(endTask, connection.ShutdownTimeout, TestToken);
        await endTask;

        await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(() => WithinBoundAsync(sendInProgress));
        await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(() => WithinBoundAsync(waitingSend));
        await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(() => connection.SendDataAsync(Message, TestToken));
        Assert.Single(connection.Calls, "SendConnectionDataAsync");
        await connection.DisposeAsync();
    }

    [Theory]
    [Trait("Rule", "C-15")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestASendInProgressMayFinishWhileTheConnectionCloses(bool isDisposed)
    {
        // The clock never advances, so the close waits for the send.
        Gate send = new();
        ScriptedConnection connection = new(new TestTimeProvider()) { OnSend = (_, token) => send.PassAsync(token) };
        await connection.StartAsync(Url, TestToken);
        Task sendTask = connection.SendDataAsync(Message, TestToken);
        await send.Reached;

        Task endTask = EndSessionAsync(connection, isDisposed ? SessionEnd.Dispose : SessionEnd.Stop);
        await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(() => connection.SendDataAsync(Message, TestToken));
        Assert.False(endTask.IsCompleted);
        send.Open();
        await WithinBoundAsync(sendTask);
        await WithinBoundAsync(endTask);
    }

    [Fact]
    [Trait("Rule", "C-15")]
    public async Task TestASendBeforeTheStartIsRefused()
    {
        Gate start = new();
        await using ScriptedConnection connection = new() { OnStart = _ => start.PassAsync() };
        await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(() => connection.SendDataAsync(Message, TestToken));

        Task startTask = connection.StartAsync(Url, TestToken);
        await start.Reached;
        await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(() => connection.SendDataAsync(Message, TestToken));
        start.Open();
        await WithinBoundAsync(startTask);
        Assert.DoesNotContain("SendConnectionDataAsync", connection.Calls);
    }

    [Theory]
    [Trait("Rule", "C-25")]
    [InlineData(SessionEnd.Stop)]
    [InlineData(SessionEnd.Dispose)]
    public async Task TestACloseLetsTheSendInProgressFinish(SessionEnd end)
    {
        // The clock does not move, so the close has no reason to interrupt the send.
        Gate send = new();
        Gate stop = new();
        ScriptedConnection connection = new(new TestTimeProvider())
        {
            OnStop = _ => stop.PassAsync(),
            OnSend = async (_, token) =>
            {
                await send.PassAsync(token);

                // Gives a close that does not wait for the send the time to cancel it.
                for (int i = 0; i < 1000; i++)
                {
                    await Task.Yield();
                    token.ThrowIfCancellationRequested();
                }
            },
        };
        await connection.StartAsync(Url, TestToken);
        Task sendTask = connection.SendDataAsync(Message, TestToken);
        await send.Reached;
        Task endTask = EndSessionAsync(connection, end);
        await stop.Reached;
        stop.Open();
        send.Open();

        await WithinBoundAsync(sendTask);
        await WithinBoundAsync(endTask);
    }

    [Theory]
    [Trait("Rule", "C-25")]
    [InlineData(SessionEnd.Stop)]
    [InlineData(SessionEnd.Dispose)]
    [InlineData(SessionEnd.Error)]
    [InlineData(SessionEnd.RemoteDisconnect)]
    public async Task TestASendWaitingItsTurnFailsWhenTheSessionEnds(SessionEnd end)
    {
        Gate send = new();
        Gate stop = new();
        ScriptedConnection connection = new() { OnSend = (_, _) => send.PassAsync(), OnStop = _ => stop.PassAsync() };
        await connection.StartAsync(Url, TestToken);
        Task sendInProgress = connection.SendDataAsync(Message, TestToken);
        await send.Reached;
        Task waitingSend = connection.SendDataAsync(Message, TestToken);

        Task endTask = EndSessionAsync(connection, end);

        if (end is SessionEnd.Stop or SessionEnd.Dispose)
        {
            // A close lets the send in progress finish, but begins no other.
            send.Open();
        }

        await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(() => WithinBoundAsync(waitingSend));
        send.Open();
        stop.Open();
        await Record.ExceptionAsync(() => WithinBoundAsync(sendInProgress));
        await WithinBoundAsync(endTask);
        Assert.Single(connection.Calls, call => call == "SendConnectionDataAsync");
        await connection.DisposeAsync();
    }

    [Theory]
    [Trait("Rule", "C-53")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestAnExceptionFromASendFailsOnlyThatSend(bool isCancellation)
    {
        Exception failure = isCancellation ? new OperationCanceledException("send failure") : new InvalidOperationException("send failure");
        ScriptedConnection connection = new() { OnSend = (_, _) => throw failure };
        await connection.StartAsync(Url, TestToken);

        // A cancellation that nobody asked for would otherwise look like the caller's own.
        Exception? exception = await Record.ExceptionAsync(() => connection.SendDataAsync(Message, TestToken));
        Assert.Same(failure, isCancellation ? Assert.IsType<WebDriverBiDiConnectionException>(exception).InnerException : exception);
        connection.OnSend = null;
        await connection.SendDataAsync(Message, TestToken);
        Assert.True(connection.IsActive);
        await connection.DisposeAsync();
    }

    [Fact]
    [Trait("Rule", "C-13")]
    public async Task TestASendWithoutDataTimeoutDoesNotWaitForTheOneAheadOfIt()
    {
        Gate send = new();
        await using ScriptedConnection connection = new() { OnSend = (_, token) => send.PassAsync(token), DataTimeout = TimeSpan.Zero };
        await connection.StartAsync(Url, TestToken);
        Task firstSend = connection.SendDataAsync(Message, TestToken);
        await send.Reached;

        await Assert.ThrowsAsync<WebDriverBiDiTimeoutException>(() => WithinBoundAsync(connection.SendDataAsync(Message, TestToken)));

        send.Open();
        await WithinBoundAsync(firstSend);
        Assert.Equal(["StartConnectionAsync", "SendConnectionDataAsync"], connection.Calls);
        await connection.SendDataAsync(Message, TestToken);
    }

    [Fact]
    [Trait("Rule", "C-14")]
    public async Task TestACallerCanCancelASendThatWaitsItsTurn()
    {
        Gate send = new();
        using CancellationTokenSource callerTokenSource = new();
        await using ScriptedConnection connection = new() { OnSend = (_, token) => send.PassAsync(token) };
        await connection.StartAsync(Url, TestToken);
        Task sendInProgress = connection.SendDataAsync(Message, TestToken);
        await send.Reached;
        Task waitingSend = connection.SendDataAsync(Message, callerTokenSource.Token);

        callerTokenSource.Cancel();

        OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => WithinBoundAsync(waitingSend));
        Assert.Equal(callerTokenSource.Token, exception.CancellationToken);
        send.Open();
        await WithinBoundAsync(sendInProgress);
        Assert.Equal(["StartConnectionAsync", "SendConnectionDataAsync"], connection.Calls);
    }

    [Fact]
    [Trait("Rule", "C-15")]
    [Trait("Rule", "C-54")]
    public async Task TestASendThatIgnoresItsTokenIsGivenUpWhenTheConnectionIsLost()
    {
        TestTimeProvider timeProvider = new();
        Gate send = new();
        ScriptedConnection connection = new(timeProvider) { OnSend = (_, _) => send.PassAsync() };
        await connection.StartAsync(Url, TestToken);
        Task sendTask = connection.SendDataAsync(Message, TestToken);
        await send.Reached;

        await EndSessionAsync(connection, SessionEnd.RemoteDisconnect);
        await timeProvider.AdvanceUntilCompletedAsync(sendTask, connection.ShutdownTimeout, TestToken);

        // The call itself has not returned.
        await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(() => sendTask);
        send.Open();
        await WithinBoundAsync(connection.DisposeAsync().AsTask());
    }
}
