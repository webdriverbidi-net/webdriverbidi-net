namespace WebDriverBiDi.Protocol;

using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests the rules that hold for every kind of connection, whatever the author of a custom one does. Each test forces the
/// order of the operations it is about, and names the rules of the connection specification that it checks.
/// </summary>
public class ConnectionLifecycleTests
{
    private const string Url = "ws://localhost";

    private static readonly byte[] Message = "{}"u8.ToArray();

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Theory]
    [Trait("Rule", "C-3")]
    [Trait("Rule", "C-48")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestIsActiveNeverThrows(bool isThrowing)
    {
        ScriptedConnection connection = new();
        await connection.StartAsync(Url, TestToken);
        Assert.True(connection.IsActive);

        connection.OpenOverride = () => isThrowing ? throw new InvalidOperationException("Simulated failure") : false;
        Assert.False(connection.IsActive);
        await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(() => connection.SendDataAsync(Message, TestToken));
        await connection.DisposeAsync();
    }

    [Fact]
    [Trait("Rule", "C-3")]
    public async Task TestDiagnosticPropertiesCanBeReadInEveryState()
    {
        Gate start = new();
        Gate stop = new();
        ScriptedConnection connection = new() { OnStart = _ => start.PassAsync(), OnStop = _ => stop.PassAsync() };
        Assert.False(connection.IsActive);
        Assert.Empty(connection.ConnectionString);

        Task startTask = connection.StartAsync(Url, TestToken);
        await start.Reached;
        Assert.False(connection.IsActive);
        Assert.Equal(Url, connection.ConnectionString);
        start.Open();
        await startTask;
        Assert.True(connection.IsActive);

        Task stopTask = connection.StopAsync(TestToken);
        await stop.Reached;
        Assert.False(connection.IsActive);
        Assert.Equal(Url, connection.ConnectionString);
        stop.Open();
        await stopTask;
        Assert.False(connection.IsActive);
        Assert.Empty(connection.ConnectionString);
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

    [Theory]
    [Trait("Rule", "C-6")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestEndingTheTransportAsItAdoptsAnOpenConnectionFailsTheConnect(bool isDisposed)
    {
        ScriptedConnection connection = new();
        Transport transport = new(connection);
        await connection.StartAsync(Url, TestToken);
        Task? endTask = null;
        connection.OpenOverride = () =>
        {
            // The transport is asking whether the connection is already open.
            connection.OpenOverride = null;
            endTask = isDisposed ? transport.DisposeAsync().AsTask() : transport.DisconnectAsync(TestToken);
            return true;
        };

        Exception? exception = await Record.ExceptionAsync(() => WithinBoundAsync(transport.ConnectAsync(Url, TestToken)));

        Assert.IsType(isDisposed ? typeof(ObjectDisposedException) : typeof(OperationCanceledException), exception);
        Assert.NotNull(endTask);
        await WithinBoundAsync(endTask);
        Assert.Equal(TransportState.Disconnected, transport.State);
        Assert.False(connection.IsActive);
        await transport.DisposeAsync();
    }

    [Fact]
    [Trait("Rule", "C-29")]
    public async Task TestAMessageDuringTheCloseAfterACanceledDisconnectIsReleased()
    {
        Gate stop = new();
        ScriptedConnection connection = new() { OnStop = _ => stop.PassAsync() };
        Transport transport = new(connection);
        await transport.ConnectAsync(Url, TestToken);
        using CancellationTokenSource callerTokenSource = new();
        Task disconnectTask = transport.DisconnectAsync(callerTokenSource.Token);
        await stop.Reached;
        callerTokenSource.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => WithinBoundAsync(disconnectTask));

        TrackingMemoryOwner late = new(Message);
        await connection.DeliverAsync(late, late.Length);

        Assert.True(late.IsDisposed);
        stop.Open();
        await WithinBoundAsync(transport.DisposeAsync().AsTask());
    }

    [Theory]
    [Trait("Rule", "C-8")]
    [Trait("Rule", "C-9")]
    [Trait("Rule", "C-56")]
    [InlineData(StartEnd.Canceled)]
    [InlineData(StartEnd.TimedOut)]
    [InlineData(StartEnd.Failed)]
    public async Task TestAStartWhoseChannelNeverOpenedCanBeTriedAgain(StartEnd end)
    {
        TestTimeProvider timeProvider = new();
        Gate start = new();
        InvalidOperationException failure = new("Simulated failure");
        using CancellationTokenSource callerTokenSource = new();
        ScriptedConnection connection = new(timeProvider)
        {
            OnStart = async token =>
            {
                await start.PassAsync(token);
                throw failure;
            },
        };
        Task startTask = connection.StartAsync(Url, callerTokenSource.Token);
        await start.Reached;
        switch (end)
        {
            case StartEnd.Canceled:
                callerTokenSource.Cancel();
                OperationCanceledException canceled = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => WithinBoundAsync(startTask));
                Assert.Equal(callerTokenSource.Token, canceled.CancellationToken);
                break;
            case StartEnd.TimedOut:
                timeProvider.Advance(connection.StartupTimeout);
                await Assert.ThrowsAsync<WebDriverBiDiTimeoutException>(() => WithinBoundAsync(startTask));
                break;
            default:
                start.Open();
                Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => WithinBoundAsync(startTask)));
                break;
        }

        Assert.Empty(connection.ConnectionString);
        connection.OnStart = null;
        await connection.StartAsync(Url, TestToken);
        Assert.True(connection.IsActive);
        await connection.DisposeAsync();
        Assert.Equal(["StartConnectionAsync", "StartConnectionAsync", "StopConnectionAsync", "DisposeAsyncCore"], connection.Calls);
    }

    [Theory]
    [Trait("Rule", "C-10")]
    [Trait("Rule", "C-11")]
    [InlineData(StartEnd.Canceled)]
    [InlineData(StartEnd.TimedOut)]
    [InlineData(StartEnd.Stopped)]
    [InlineData(StartEnd.Disposed)]
    public async Task TestAChannelThatOpensAlthoughItsStartWasCanceledIsClosed(StartEnd end)
    {
        TestTimeProvider timeProvider = new();
        Gate start = new();
        using CancellationTokenSource callerTokenSource = new();
        ScriptedConnection connection = new(timeProvider) { OnStart = _ => start.PassAsync() };
        bool wasActive = false;
        connection.OnLogMessage.AddObserver(_ => wasActive |= connection.IsActive);
        Task startTask = connection.StartAsync(Url, callerTokenSource.Token);
        await start.Reached;
        Task endTask = Task.CompletedTask;
        switch (end)
        {
            case StartEnd.Canceled:
                callerTokenSource.Cancel();
                break;
            case StartEnd.TimedOut:
                timeProvider.Advance(connection.StartupTimeout);
                break;
            case StartEnd.Stopped:
                endTask = connection.StopAsync(TestToken);
                break;
            default:
                endTask = connection.DisposeAsync().AsTask();
                break;
        }

        start.Open();
        Exception? exception = await Record.ExceptionAsync(() => WithinBoundAsync(startTask));
        await WithinBoundAsync(endTask);
        Assert.IsType(
            end switch
            {
                StartEnd.TimedOut => typeof(WebDriverBiDiTimeoutException),
                StartEnd.Disposed => typeof(ObjectDisposedException),
                _ => typeof(OperationCanceledException),
            },
            exception);
        Assert.False(connection.IsChannelOpen);
        Assert.False(wasActive);
        Assert.Equal(["StartConnectionAsync", "StopConnectionAsync", "DisposeAsyncCore"], connection.Calls);
        await connection.DisposeAsync();
    }

    [Theory]
    [Trait("Rule", "C-27")]
    [Trait("Rule", "C-54")]
    [Trait("Rule", "C-64")]
    [InlineData(StartEnd.Canceled, false)]
    [InlineData(StartEnd.Canceled, true)]
    [InlineData(StartEnd.TimedOut, false)]
    [InlineData(StartEnd.TimedOut, true)]
    public async Task TestAStartThatIgnoresItsTokenIsGivenUp(StartEnd end, bool isThreadBlocked)
    {
        TestTimeProvider timeProvider = new();
        Gate start = new();
        using CancellationTokenSource callerTokenSource = new();
        ScriptedConnection connection = new(timeProvider) { OnStart = _ => start.PassAsync(isThreadBlocked) };
        LogRecorder warnings = new(connection.OnLogMessage, e => e.Level == WebDriverBiDiLogLevel.Warn);
        Task startTask = connection.StartAsync(Url, callerTokenSource.Token);
        await start.Reached;
        int timerCount = timeProvider.TimerCount;
        if (end == StartEnd.Canceled)
        {
            callerTokenSource.Cancel();
        }
        else
        {
            timeProvider.Advance(connection.StartupTimeout);
        }

        await WithinBoundAsync(timeProvider.WaitForTimerCreatedAsync(timerCount));
        Assert.False(startTask.IsCompleted);
        timeProvider.Advance(connection.ShutdownTimeout);
        await (end == StartEnd.Canceled
            ? Assert.ThrowsAsync<OperationCanceledException>(() => WithinBoundAsync(startTask))
            : Assert.ThrowsAsync<WebDriverBiDiTimeoutException>(() => WithinBoundAsync(startTask)) as Task);
        await warnings.FlushAsync(connection.RaiseLogMessageEventAsync, TestToken);
        Assert.Equal("Timed out waiting for WebSocket connection start to end after it was canceled; StartConnectionAsync was given up", Assert.Single(warnings.Messages));

        // The call may still open the channel, so the connection can't be started again.
        await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(() => connection.StartAsync(Url, TestToken));
        Assert.False(connection.Released.IsCompleted);
        start.Open();
        await WithinBoundAsync(connection.Released);
        Assert.False(connection.IsChannelOpen);
        Assert.Equal(["StartConnectionAsync", "StopConnectionAsync", "DisposeAsyncCore"], connection.Calls);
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
    [Trait("Rule", "C-23")]
    [Trait("Rule", "C-24")]
    [InlineData(SessionEnd.Stop)]
    [InlineData(SessionEnd.Dispose)]
    [InlineData(SessionEnd.Error)]
    [InlineData(SessionEnd.RemoteDisconnect)]
    public async Task TestAMessageAfterTheEndOfTheSessionIsReleasedRatherThanDelivered(SessionEnd end)
    {
        ScriptedConnection connection = new();
        int deliveryCount = 0;
        connection.OnDataReceived.AddObserver(e =>
        {
            deliveryCount++;
            e.BufferOwner.Dispose();
        });
        LogRecorder warnings = new(connection.OnLogMessage, e => e.Level == WebDriverBiDiLogLevel.Warn);
        await connection.StartAsync(Url, TestToken);
        TrackingMemoryOwner delivered = new(Message);
        await connection.DeliverAsync(delivered, delivered.Length);
        await EndSessionAsync(connection, end);

        TrackingMemoryOwner late = new(Message);
        await connection.DeliverAsync(late, late.Length);

        Assert.Equal(1, deliveryCount);
        Assert.True(late.IsDisposed);
        await warnings.FlushAsync(connection.RaiseLogMessageEventAsync, TestToken);
        Assert.Equal("Discarded a message that arrived after the WebSocket connection was closed or lost", Assert.Single(warnings.Messages));
        await connection.DisposeAsync();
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
    [Trait("Rule", "C-20")]
    [Trait("Rule", "C-23")]
    [InlineData(0)]
    [InlineData(2)]
    public async Task TestAnEmptyMessageIsReleasedAndSkipped(int memoryLength)
    {
        await using ScriptedConnection connection = new();
        int deliveryCount = 0;
        connection.OnDataReceived.AddObserver(_ =>
        {
            deliveryCount++;
        });
        await connection.StartAsync(Url, TestToken);
        TrackingMemoryOwner owner = new(new byte[memoryLength]);

        await connection.DeliverAsync(owner, 0);

        Assert.True(owner.IsDisposed);
        Assert.Equal(0, deliveryCount);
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
    [Trait("Rule", "C-2")]
    [Trait("Rule", "C-30")]
    [Trait("Rule", "C-32")]
    [InlineData(SessionEnd.Error, SessionEnd.Error)]
    [InlineData(SessionEnd.Error, SessionEnd.RemoteDisconnect)]
    [InlineData(SessionEnd.RemoteDisconnect, SessionEnd.Error)]
    [InlineData(SessionEnd.RemoteDisconnect, SessionEnd.RemoteDisconnect)]
    public async Task TestOnlyTheFirstReportOfALossIsPassedOn(SessionEnd first, SessionEnd second)
    {
        // The second report comes while the first is being passed on.
        Gate report = new();
        List<string> events = [];
        ScriptedConnection connection = new();
        connection.OnDataReceived.AddObserver(e =>
        {
            e.BufferOwner.Dispose();
            events.Add("Message");
        });
        connection.OnConnectionError.AddObserver(async _ =>
        {
            events.Add($"Error, active: {connection.IsActive}");
            await report.PassAsync();
        });
        connection.OnRemoteDisconnected.AddObserver(async _ =>
        {
            events.Add($"RemoteDisconnect, active: {connection.IsActive}");
            await report.PassAsync();
        });
        await connection.StartAsync(Url, TestToken);
        TrackingMemoryOwner owner = new(Message);
        await connection.DeliverAsync(owner, owner.Length);

        Task firstTask = EndSessionAsync(connection, first);
        await report.Reached;
        await WithinBoundAsync(EndSessionAsync(connection, second));
        report.Open();
        await WithinBoundAsync(firstTask);
        await connection.StopAsync(TestToken);

        Assert.Equal(["Message", $"{first}, active: False"], events);
        Assert.Equal(["StartConnectionAsync", "StopConnectionAsync", "DisposeAsyncCore"], connection.Calls);
    }

    [Theory]
    [Trait("Rule", "C-31")]
    [InlineData(SessionEnd.Stop, SessionEnd.Error)]
    [InlineData(SessionEnd.Stop, SessionEnd.RemoteDisconnect)]
    [InlineData(SessionEnd.Dispose, SessionEnd.Error)]
    [InlineData(SessionEnd.Dispose, SessionEnd.RemoteDisconnect)]
    public async Task TestALossDuringACloseIsNotReported(SessionEnd close, SessionEnd loss)
    {
        Gate stop = new();
        int lossCount = 0;
        ScriptedConnection connection = new() { OnStop = _ => stop.PassAsync() };
        connection.OnConnectionError.AddObserver(_ =>
        {
            lossCount++;
        });
        connection.OnRemoteDisconnected.AddObserver(_ =>
        {
            lossCount++;
        });
        await connection.StartAsync(Url, TestToken);

        Task closeTask = EndSessionAsync(connection, close);
        await stop.Reached;
        await EndSessionAsync(connection, loss);
        stop.Open();
        await WithinBoundAsync(closeTask);
        await EndSessionAsync(connection, loss);
        Assert.Equal(0, lossCount);
    }

    [Theory]
    [Trait("Rule", "C-31")]
    [InlineData(SessionEnd.Error, SessionEnd.Stop)]
    [InlineData(SessionEnd.Error, SessionEnd.Dispose)]
    [InlineData(SessionEnd.RemoteDisconnect, SessionEnd.Stop)]
    [InlineData(SessionEnd.RemoteDisconnect, SessionEnd.Dispose)]
    public async Task TestALossThatBeganBeforeACloseIsReported(SessionEnd loss, SessionEnd close)
    {
        Gate report = new();
        List<SessionEnd> losses = [];
        ScriptedConnection connection = new();
        connection.OnConnectionError.AddObserver(async _ =>
        {
            await report.PassAsync();
            losses.Add(SessionEnd.Error);
        });
        connection.OnRemoteDisconnected.AddObserver(async _ =>
        {
            await report.PassAsync();
            losses.Add(SessionEnd.RemoteDisconnect);
        });
        await connection.StartAsync(Url, TestToken);

        Task lossTask = EndSessionAsync(connection, loss);
        await report.Reached;
        await WithinBoundAsync(EndSessionAsync(connection, close));
        report.Open();
        await WithinBoundAsync(lossTask);
        Assert.Equal(loss, Assert.Single(losses));
    }

    [Theory]
    [Trait("Rule", "C-30")]
    [Trait("Rule", "C-47")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestALossReportedWhileOpeningCountsOnceTheChannelIsOpen(bool isStartFailing)
    {
        Gate start = new();
        List<Exception> errors = [];
        ScriptedConnection connection = new()
        {
            OnStart = async _ =>
            {
                await start.PassAsync();
                if (isStartFailing)
                {
                    throw new InvalidOperationException("start failure");
                }
            },
        };
        connection.OnConnectionError.AddObserver(e => errors.Add(e.Exception));
        InvalidOperationException loss = new("loss");
        Task startTask = connection.StartAsync(Url, TestToken);
        await start.Reached;
        await connection.ReportErrorAsync(loss);
        await connection.ReportErrorAsync(new InvalidOperationException("second loss"));
        start.Open();
        Exception? startException = await Record.ExceptionAsync(() => WithinBoundAsync(startTask));
        Assert.Same(loss, Assert.Single(errors));
        Assert.False(connection.IsActive);

        if (isStartFailing)
        {
            // The loss belongs to the attempt that failed.
            Assert.Equal("start failure", startException?.Message);
            connection.OnStart = null;
            await connection.StartAsync(Url, TestToken);
            Assert.True(connection.IsActive);
        }

        await connection.DisposeAsync();
    }

    [Fact]
    [Trait("Rule", "C-50")]
    [Trait("Rule", "C-52")]
    public async Task TestAStopWaitsForTheStartItCancels()
    {
        Gate start = new();
        ScriptedConnection connection = new() { OnStart = _ => start.PassAsync() };
        Task startTask = connection.StartAsync(Url, TestToken);
        await start.Reached;
        WebDriverBiDiConnectionException exception = await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(() => connection.StartAsync(Url, TestToken));
        Assert.Contains("is already being started", exception.Message);

        Task stopTask = connection.StopAsync(TestToken);
        Task disposeTask = connection.DisposeAsync().AsTask();
        await WithinBoundAsync(WhenCanceledAsync(connection.Token));
        Assert.Equal(["StartConnectionAsync"], connection.Calls);
        start.Open();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => WithinBoundAsync(startTask));
        await WithinBoundAsync(Task.WhenAll(stopTask, disposeTask));
        Assert.False(connection.IsOverlapped);
        Assert.Equal(["StartConnectionAsync", "StopConnectionAsync", "DisposeAsyncCore"], connection.Calls);
    }

    [Fact]
    [Trait("Rule", "C-30")]
    [Trait("Rule", "C-53")]
    public async Task TestAReceiveLoopThatEndsWithoutAReportIsReportedAsALoss()
    {
        Gate receive = new();
        ScriptedConnection connection = new() { OnReceive = _ => receive.PassAsync() };
        TaskCompletionSource<Exception> reported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.OnConnectionError.AddObserver(e => reported.TrySetResult(e.Exception));
        await connection.StartAsync(Url, TestToken);
        receive.Open();

        Exception exception = await WithinBoundAsync(reported.Task);

        Assert.IsType<WebDriverBiDiConnectionException>(exception);
        Assert.Equal("The WebSocket connection receive loop ended without reporting why", exception.Message);
        Assert.False(connection.IsActive);
        await connection.DisposeAsync();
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

    private static Task EndSessionAsync(ScriptedConnection connection, SessionEnd end)
    {
        return end switch
        {
            SessionEnd.Stop => connection.StopAsync(TestToken),
            SessionEnd.Dispose => connection.DisposeAsync().AsTask(),
            SessionEnd.Error => connection.ReportErrorAsync(new InvalidOperationException("loss")),
            _ => connection.ReportRemoteDisconnectAsync(),
        };
    }

    private static Task WithinBoundAsync(Task task) => task.WaitAsync(TestTimeouts.SafetyBound, TestToken);

    private static Task<T> WithinBoundAsync<T>(Task<T> task) => task.WaitAsync(TestTimeouts.SafetyBound, TestToken);

    private static Task WhenCanceledAsync(CancellationToken cancellationToken)
    {
        TaskCompletionSource canceled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        cancellationToken.Register(() => canceled.TrySetResult());
        return canceled.Task;
    }

    public enum StartEnd
    {
        Canceled,
        TimedOut,
        Failed,
        Stopped,
        Disposed,
    }

    public enum SessionEnd
    {
        Stop,
        Dispose,
        Error,
        RemoteDisconnect,
    }

    /// <summary>
    /// Holds each call that passes it until it is opened, and tells when the first has arrived.
    /// </summary>
    private sealed class Gate
    {
        private readonly TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource opened = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Reached => WithinBoundAsync(this.reached.Task);

        public void Open() => this.opened.TrySetResult();

        public Task PassAsync(CancellationToken cancellationToken)
        {
            this.reached.TrySetResult();
            return this.opened.Task.WaitAsync(cancellationToken);
        }

        public Task PassAsync(bool isThreadBlocked = false)
        {
            this.reached.TrySetResult();
            if (isThreadBlocked)
            {
                this.opened.Task.GetAwaiter().GetResult();
            }

            return this.opened.Task;
        }
    }
}
