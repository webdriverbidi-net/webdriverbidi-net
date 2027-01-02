namespace WebDriverBiDi.Protocol;

using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests of starting a connection, and of ending a start in progress.
/// </summary>
public partial class ConnectionTests
{
    public enum StartEnd
    {
        Canceled,
        TimedOut,
        Failed,
        Stopped,
        Disposed,
    }

    [Fact]
    public async Task TestStartAfterReceiveLoopEndedIsRefusedThoughTheChannelIsStillOpen()
    {
        // The connection is inactive but its channel is still open. The refusal must not say that it is connected.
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
        Assert.False(connection.IsActive);

        WebDriverBiDiConnectionException exception = await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(async () => await connection.StartAsync(ConnectionString, testCancellationToken));
        Assert.Contains("has already been closed; a connection serves one session", exception.Message);
        Assert.Equal(1, connection.StartConnectionCallCount);
    }

    [Fact]
    [Trait("Rule", "C-11")]
    public async Task TestDisposeDuringStartClosesWhatTheStartOpened()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource releaseStart = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestReportingConnection connection = new() { StartBarrier = releaseStart.Task };
        Task startTask = connection.StartAsync(ConnectionString, testCancellationToken);

        // The disposal waits for the start, so that it releases the resources after the start has used them.
        Task disposeTask = connection.DisposeAsync().AsTask();
        Assert.False(disposeTask.IsCompleted);
        Assert.Equal(0, connection.DisposeCoreCallCount);

        releaseStart.SetResult();
        ObjectDisposedException exception = await Assert.ThrowsAsync<ObjectDisposedException>(async () => await startTask);
        Assert.Contains("disposed while it was connecting", exception.Message);
        await disposeTask.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);
        Assert.False(connection.IsOpen);
        Assert.Null(connection.ReceiveLoopTask);
        Assert.Equal(1, connection.DisposeCoreCallCount);
    }

    [Fact]
    [Trait("Rule", "C-29")]
    [Trait("Rule", "C-64")]
    public async Task TestStartThatOutlivesDisposalReleasesResources()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource releaseStart = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestTimeProvider timeProvider = new();
        TestReportingConnection connection = new(timeProvider) { StartBarrier = releaseStart.Task };
        LogRecorder warnings = new(connection.OnLogMessage, e => e.Level == WebDriverBiDiLogLevel.Warn);
        Task startTask = connection.StartAsync(ConnectionString, testCancellationToken);

        Task disposeTask = connection.DisposeAsync().AsTask();
        await timeProvider.AdvanceUntilCompletedAsync(disposeTask, connection.ShutdownTimeout + TimeSpan.FromMilliseconds(1), testCancellationToken);
        await disposeTask;
        await timeProvider.AdvanceUntilCompletedAsync(startTask, connection.ShutdownTimeout + TimeSpan.FromMilliseconds(1), testCancellationToken);
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await startTask);
        await warnings.FlushAsync(connection.RaiseLogMessageEventAsync, testCancellationToken);
        Assert.Single(warnings.Messages, message => message.Contains("StartConnectionAsync was given up"));
        Assert.Equal(0, connection.DisposeCoreCallCount);

        releaseStart.SetResult();
        await connection.ResourcesReleased.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);
        Assert.False(connection.IsOpen);
        Assert.Equal(1, connection.DisposeCoreCallCount);
    }

    [Fact]
    [Trait("Rule", "C-11")]
    public async Task TestStopDuringStartClosesWhatTheStartOpened()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource releaseStart = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using TestReportingConnection connection = new() { StartBarrier = releaseStart.Task };
        Task startTask = connection.StartAsync(ConnectionString, testCancellationToken);
        Task stopTask = connection.StopAsync(testCancellationToken);
        Assert.False(stopTask.IsCompleted);

        releaseStart.SetResult();
        await stopTask.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await startTask);
        Assert.False(connection.IsOpen);
        Assert.Null(connection.ReceiveLoopTask);

        // The channel had opened, so the one session the connection serves is over.
        WebDriverBiDiConnectionException exception = await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(async () => await connection.StartAsync(ConnectionString, testCancellationToken));
        Assert.Contains("has already been closed; a connection serves one session", exception.Message);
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
    [Trait("Rule", "C-11")]
    public async Task TestStopDuringAStartThatFailsClosesTheConnectionForGood()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource endStart = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestReportingConnection connection = new() { StartBarrier = endStart.Task };

        Task startTask = connection.StartAsync(Url, cancellationToken);
        Task stopTask = connection.StopAsync(cancellationToken);
        endStart.SetException(new InvalidOperationException("Simulated start failure"));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => startTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken));
        await stopTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        Assert.False(connection.IsOpen);
        connection.StartBarrier = null;
        WebDriverBiDiConnectionException exception = await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(() => connection.StartAsync(Url, cancellationToken));
        Assert.Contains("has already been closed", exception.Message);
        Assert.Equal(1, connection.StartConnectionCallCount);
    }

    [Fact]
    [Trait("Rule", "C-1")]
    public async Task TestAnActiveConnectionCannotBeStartedAgain()
    {
        await using ScriptedConnection connection = new();
        await connection.StartAsync(Url, TestToken);

        WebDriverBiDiConnectionException exception = await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(() => connection.StartAsync("ws://elsewhere", TestToken));

        Assert.Contains($"is already connected to {Url}", exception.Message);
        Assert.True(connection.IsActive);
        Assert.Equal(["StartConnectionAsync"], connection.Calls);
    }

    [Fact]
    [Trait("Rule", "C-9")]
    public async Task TestAStartCanceledBeforehandCanBeTriedAgain()
    {
        await using ScriptedConnection connection = new();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connection.StartAsync(Url, new CancellationToken(true)));

        Assert.Empty(connection.Calls);
        await connection.StartAsync(Url, TestToken);
        Assert.True(connection.IsActive);
    }

    [Fact]
    [Trait("Rule", "C-8")]
    public async Task TestAStartThatTimesOutNamesItsLastFailure()
    {
        // The last attempt is canceled when the time is up, and fails in its own way.
        TestTimeProvider timeProvider = new();
        Gate start = new();
        InvalidOperationException failure = new("last failure");
        await using ScriptedConnection connection = new(timeProvider)
        {
            OnStart = async token =>
            {
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => start.PassAsync(token));
                throw failure;
            },
        };
        Task startTask = connection.StartAsync(Url, TestToken);
        await start.Reached;

        timeProvider.Advance(connection.StartupTimeout);

        WebDriverBiDiTimeoutException exception = await Assert.ThrowsAsync<WebDriverBiDiTimeoutException>(() => WithinBoundAsync(startTask));
        Assert.Same(failure, exception.InnerException);
        Assert.Contains("last failure", exception.Message);
    }

    [Fact]
    [Trait("Rule", "C-9")]
    public async Task TestATransportCanConnectAgainWhenItsConnectionFailedToOpen()
    {
        ScriptedConnection connection = new() { OnStart = _ => throw new InvalidOperationException("Simulated failure") };
        await using Transport transport = new(connection);
        await Assert.ThrowsAsync<InvalidOperationException>(() => transport.ConnectAsync(Url, TestToken));

        connection.OnStart = null;
        await transport.ConnectAsync(Url, TestToken);

        Assert.True(connection.IsActive);
        Assert.Equal(TransportState.Connected, transport.State);
    }
}
