namespace WebDriverBiDi.Protocol;

using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests of stopping and disposing a connection, and of the time limits of doing so.
/// </summary>
public partial class ConnectionTests
{
    [Fact]
    public async Task TestConnectionWhoseChannelStaysOpenAfterStopIsInactive()
    {
        // A stop whose close handshake the remote end never answers can leave the channel reporting itself open
        // after the receive loop has exited on the cancellation. The connection must report itself inactive, so
        // that a transport does not adopt it.
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        await using TestReportingConnection connection = new()
        {
            KeepOpenWhenStopped = true,
        };
        await connection.StartAsync(ConnectionString, testCancellationToken);
        await connection.StopAsync(testCancellationToken);

        Assert.True(connection.IsOpen);
        Assert.False(connection.IsActive);
    }

    [Fact]
    public async Task TestDisposeStopsConnectionWhoseReceiveLoopEndedWhileItIsStillOpen()
    {
        // Disposal stops a connection whose channel is open, even though it is inactive, so the channel is shut
        // down before the connection's resources are released.
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TestReportingConnection connection = new();
        TaskCompletionSource notified = new(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.OnConnectionError.AddObserver(e =>
        {
            notified.TrySetResult();
        });

        await connection.StartAsync(ConnectionString, testCancellationToken);
        connection.EndReceiveLoopWithConnectionError(new IOException("Simulated read failure"));
        await notified.Task.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);

        await connection.DisposeAsync();

        Assert.Equal(1, connection.StopConnectionCallCount);
        Assert.False(connection.IsOpen);
    }

    [Fact]
    public async Task TestStopAfterDisposeDoesNothing()
    {
        // Disposal has already stopped the connection and released its resources, so the public StopAsync must
        // refuse to run the stop sequence again.
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TestReportingConnection connection = new();
        await connection.StartAsync(ConnectionString, testCancellationToken);
        await connection.DisposeAsync();
        int stopCallsByDisposal = connection.StopConnectionCallCount;
        LogRecorder logMessages = new(connection.OnLogMessage);

        await connection.StopAsync(testCancellationToken);

        // The transport-specific stop ran once, for the disposal, and not again for the stop.
        Assert.Equal(1, stopCallsByDisposal);
        Assert.Equal(1, connection.StopConnectionCallCount);
        await logMessages.FlushAsync(connection.RaiseLogMessageEventAsync, testCancellationToken);
        Assert.Empty(logMessages);
        Assert.False(connection.IsActive);
    }

    [Theory]
    [Trait("Rule", "C-28")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestStopInProgressCompletesWhenConnectionIsDisposed(bool isOpenDuringStop)
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource releaseStop = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestReportingConnection connection = new()
        {
            KeepOpenWhenStopped = isOpenDuringStop,
            FirstStopBarrier = releaseStop.Task,
        };
        await connection.StartAsync(ConnectionString, testCancellationToken);
        Task stopTask = connection.StopAsync(testCancellationToken);
        Task disposeTask = connection.DisposeAsync().AsTask();
        Assert.False(stopTask.IsCompleted);
        Assert.False(disposeTask.IsCompleted);

        // The disposal joins the stop, and both return once the connection is closed.
        releaseStop.SetResult();
        await Task.WhenAll(stopTask, disposeTask).WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);
        Assert.True(connection.ReceiveLoopTask!.IsCompleted);
        Assert.Equal(1, connection.StopConnectionCallCount);
        Assert.Equal(1, connection.DisposeCoreCallCount);
    }

    [Fact]
    public async Task TestStopOfADisposedConnectionDoesNothing()
    {
        // The disposal closed the connection, and a connection closes once.
        TestReportingConnection connection = new();
        LogRecorder logMessages = new(connection.OnLogMessage);
        await connection.DisposeAsync();
        await logMessages.FlushAsync(connection.RaiseLogMessageEventAsync, TestContext.Current.CancellationToken);
        int messageCount = logMessages.Messages.Count;

        await connection.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, connection.StopConnectionCallCount);
        await logMessages.FlushAsync(connection.RaiseLogMessageEventAsync, TestContext.Current.CancellationToken);
        Assert.Equal(messageCount, logMessages.Messages.Count);
    }

    [Theory]
    [Trait("Rule", "C-24")]
    [InlineData(SessionEnd.Stop)]
    [InlineData(SessionEnd.Dispose)]
    public async Task TestAStopReturnsOnlyOnceTheDeliveryInProgressHasEnded(SessionEnd end)
    {
        // The message is delivered from outside the receive loop, and the clock never advances.
        Gate delivery = new();
        ScriptedConnection connection = new(new TestTimeProvider());
        connection.OnDataReceived.AddObserver(async e =>
        {
            await delivery.PassAsync();
            e.BufferOwner.Dispose();
        });
        await connection.StartAsync(Url, TestToken);
        TrackingMemoryOwner owner = new(Message);
        Task deliveryTask = connection.DeliverAsync(owner, owner.Length);
        await delivery.Reached;

        Task endTask = EndSessionAsync(connection, end);
        await WithinBoundAsync(WhenCanceledAsync(connection.Token));
        Assert.False(endTask.IsCompleted);
        Assert.False(connection.Released.IsCompleted);
        delivery.Open();
        await WithinBoundAsync(deliveryTask);
        await WithinBoundAsync(endTask);
        Assert.True(owner.IsDisposed);
    }

    [Theory]
    [Trait("Rule", "C-25")]
    [Trait("Rule", "C-53")]
    [InlineData(SessionEnd.Stop, false)]
    [InlineData(SessionEnd.Stop, true)]
    [InlineData(SessionEnd.Dispose, false)]
    [InlineData(SessionEnd.Dispose, true)]
    public async Task TestACloseWhoseStepsFailDoesTheRestAndLogsEachFailure(SessionEnd end, bool isThrownAtOnce)
    {
        ScriptedConnection connection = new()
        {
            OnStop = _ => isThrownAtOnce ? throw new InvalidOperationException("stop failure") : Task.FromException(new InvalidOperationException("stop failure")),
            OnRelease = () => isThrownAtOnce ? throw new InvalidOperationException("release failure") : Task.FromException(new InvalidOperationException("release failure")),
        };
        LogRecorder warnings = new(connection.OnLogMessage, e => e.Level == WebDriverBiDiLogLevel.Warn);
        await connection.StartAsync(Url, TestToken);
        using CancellationTokenRegistration registration = connection.Token.Register(() => throw new InvalidOperationException("callback failure"));

        await WithinBoundAsync(EndSessionAsync(connection, end));

        Assert.True(connection.Token.IsCancellationRequested);
        Assert.True(connection.Released.IsCompleted);
        await warnings.FlushAsync(connection.RaiseLogMessageEventAsync, TestToken);
        Assert.Equal(3, warnings.Messages.Count());
        Assert.Contains("Unexpected exception closing the WebSocket connection: stop failure", warnings.Messages);
        Assert.Contains("Unexpected exception releasing the resources of the WebSocket connection: release failure", warnings.Messages);
        Assert.Single(warnings.Messages, message => message.Contains("callback failure"));
    }

    [Theory]
    [Trait("Rule", "C-26")]
    [Trait("Rule", "C-27")]
    [Trait("Rule", "C-29")]
    [Trait("Rule", "C-54")]
    [Trait("Rule", "C-59")]
    [Trait("Rule", "C-60")]
    [InlineData("StopConnectionAsync", false)]
    [InlineData("StopConnectionAsync", true)]
    [InlineData("SendConnectionDataAsync", false)]
    [InlineData("ReceiveDataAsync", false)]
    [InlineData("ReceiveDataAsync", true)]
    [InlineData("OnDataReceived", false)]
    [InlineData("ConnectionCancellationToken", true)]
    [InlineData("DisposeAsyncCore", false)]
    [InlineData("DisposeAsyncCore", true)]
    public async Task TestACloseTakesAtMostTwoPeriodsWhateverDoesNotEnd(string stuckMember, bool isThreadBlocked)
    {
        TestTimeProvider timeProvider = new();
        Gate stuck = new();
        ScriptedConnection connection = new(timeProvider);
        Task PassAsync(string member) => member == stuckMember ? stuck.PassAsync(isThreadBlocked) : Task.CompletedTask;
        connection.OnStop = _ => PassAsync("StopConnectionAsync");
        connection.OnSend = (_, _) => PassAsync("SendConnectionDataAsync");
        connection.OnRelease = () => PassAsync("DisposeAsyncCore");
        connection.OnReceive = async token =>
        {
            await PassAsync("ReceiveDataAsync");
            await Task.WhenAny(Task.Delay(Timeout.InfiniteTimeSpan, token));
        };
        connection.OnDataReceived.AddObserver(async e =>
        {
            e.BufferOwner.Dispose();
            await PassAsync("OnDataReceived");
        });
        LogRecorder warnings = new(connection.OnLogMessage, e => e.Level == WebDriverBiDiLogLevel.Warn);
        await connection.StartAsync(Url, TestToken);
        using CancellationTokenRegistration registration = connection.Token.Register(() => PassAsync("ConnectionCancellationToken").GetAwaiter().GetResult());
        TrackingMemoryOwner owner = new(Message);
        Task deliveryTask = connection.DeliverAsync(owner, owner.Length);
        Task sendTask = connection.SendDataAsync(Message, TestToken);

        // Each part of the close arms one timer as it begins, before anything of that part can arm another. Only the first two
        // members hold up the first part.
        int timerCount = timeProvider.TimerCount;
        Task stopTask = connection.StopAsync(TestToken);
        if (stuckMember is "StopConnectionAsync" or "SendConnectionDataAsync")
        {
            await WithinBoundAsync(timeProvider.WaitForTimerCreatedAsync(timerCount));
            timeProvider.Advance(connection.ShutdownTimeout);
        }

        await WithinBoundAsync(timeProvider.WaitForTimerCreatedAsync(timerCount + 1));
        await stuck.Reached;
        timeProvider.Advance(connection.ShutdownTimeout);
        await WithinBoundAsync(stopTask);

        await warnings.FlushAsync(connection.RaiseLogMessageEventAsync, TestToken);
        Assert.Single(warnings.Messages, message => message.EndsWith($"{stuckMember} was given up", StringComparison.Ordinal));
        Assert.False(connection.IsActive);

        // What was given up may still use the resources.
        Assert.Equal(stuckMember == "DisposeAsyncCore", connection.Released.IsCompleted);
        stuck.Open();
        await WithinBoundAsync(connection.Released);
        await WithinBoundAsync(deliveryTask);
        await WithinBoundAsync(Record.ExceptionAsync(() => sendTask).AsTask());
        Assert.Equal("DisposeAsyncCore", connection.Calls[^1]);
    }

    [Theory]
    [Trait("Rule", "C-28")]
    [Trait("Rule", "C-52")]
    [InlineData(SessionEnd.Stop, SessionEnd.Stop)]
    [InlineData(SessionEnd.Stop, SessionEnd.Dispose)]
    [InlineData(SessionEnd.Dispose, SessionEnd.Stop)]
    [InlineData(SessionEnd.Dispose, SessionEnd.Dispose)]
    public async Task TestACloseInProgressIsJoined(SessionEnd first, SessionEnd second)
    {
        Gate stop = new();
        ScriptedConnection connection = new() { OnStop = _ => stop.PassAsync() };
        await connection.StartAsync(Url, TestToken);

        Task firstTask = EndSessionAsync(connection, first);
        await stop.Reached;
        Task secondTask = EndSessionAsync(connection, second);
        Assert.False(firstTask.IsCompleted);
        Assert.False(secondTask.IsCompleted);
        stop.Open();
        await WithinBoundAsync(Task.WhenAll(firstTask, secondTask));
        Assert.True(connection.Released.IsCompleted);

        // One that comes after the close returns at once.
        Assert.True(connection.StopAsync(TestToken).IsCompletedSuccessfully);
        Assert.True(connection.DisposeAsync().IsCompletedSuccessfully);
        Assert.Equal(["StartConnectionAsync", "StopConnectionAsync", "DisposeAsyncCore"], connection.Calls);
    }

    [Theory]
    [Trait("Rule", "C-29")]
    [InlineData(SessionEnd.Stop)]
    [InlineData(SessionEnd.Dispose)]
    public async Task TestAConnectionThatWasNeverStartedCanBeClosed(SessionEnd end)
    {
        ScriptedConnection connection = new();
        await WithinBoundAsync(EndSessionAsync(connection, end));
        Assert.Equal(["StopConnectionAsync", "DisposeAsyncCore"], connection.Calls);
        await (end == SessionEnd.Stop
            ? Assert.ThrowsAsync<WebDriverBiDiConnectionException>(() => connection.StartAsync(Url, TestToken))
            : Assert.ThrowsAsync<ObjectDisposedException>(() => connection.StartAsync(Url, TestToken)) as Task);
    }

    [Fact]
    [Trait("Rule", "C-29")]
    public async Task TestCancelingAStopEndsOnlyTheWaitOfItsCaller()
    {
        Gate stop = new();
        ScriptedConnection connection = new() { OnStop = _ => stop.PassAsync() };
        await connection.StartAsync(Url, TestToken);

        // Canceled beforehand, a stop changes nothing.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connection.StopAsync(new CancellationToken(true)));
        Assert.True(connection.IsActive);

        using CancellationTokenSource callerTokenSource = new();
        Task canceledStop = connection.StopAsync(callerTokenSource.Token);
        await stop.Reached;
        Task otherStop = connection.StopAsync(TestToken);
        callerTokenSource.Cancel();
        OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => WithinBoundAsync(canceledStop));
        Assert.Equal(callerTokenSource.Token, exception.CancellationToken);
        Assert.False(connection.IsActive);
        Assert.False(otherStop.IsCompleted);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connection.StopAsync(callerTokenSource.Token));

        stop.Open();
        await WithinBoundAsync(otherStop);
        Assert.True(connection.Released.IsCompleted);
    }

    [Theory]
    [Trait("Rule", "C-6")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestStopBySomeoneElseEndsTheSessionOfTheTransport(bool isDisposed)
    {
        ScriptedConnection connection = new();
        await using Transport transport = new(connection);
        TaskCompletionSource<ConnectionLostEventArgs> lost = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.OnConnectionLost.AddObserver(e => lost.TrySetResult(e));
        await transport.ConnectAsync(Url, TestToken);
        Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestToken);

        await (isDisposed ? connection.DisposeAsync().AsTask() : connection.StopAsync(TestToken));

        ConnectionLostEventArgs loss = await WithinBoundAsync(lost.Task);
        Assert.Contains("stopped by something other than its transport", loss.Exception.Message);
        await command.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestToken);
        Assert.IsType<WebDriverBiDiConnectionException>(command.ThrownException);
        Assert.Equal(TransportState.Disconnected, transport.State);
    }

    [Theory]
    [Trait("Rule", "C-6")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestStopByTheTransportIsNotALoss(bool isDisposed)
    {
        ScriptedConnection connection = new();
        Transport transport = new(connection);
        int lossCount = 0;
        transport.OnConnectionLost.AddObserver(_ => Interlocked.Increment(ref lossCount));
        await transport.ConnectAsync(Url, TestToken);

        await (isDisposed ? transport.DisposeAsync().AsTask() : transport.DisconnectAsync(TestToken));

        Assert.Equal(0, lossCount);
        await transport.DisposeAsync();
    }
}
