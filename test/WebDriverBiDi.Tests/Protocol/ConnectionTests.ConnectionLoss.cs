namespace WebDriverBiDi.Protocol;

using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests of reporting that a connection was lost.
/// </summary>
public partial class ConnectionTests
{
    [Fact]
    [Trait("Rule", "C-2")]
    public async Task TestConnectionErrorMakesOpenConnectionInactiveBeforeObserversAreNotified()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        await using TestReportingConnection connection = new();
        bool? isActiveWhenNotified = null;
        TaskCompletionSource notified = new(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.OnConnectionError.AddObserver(e =>
        {
            isActiveWhenNotified = connection.IsActive;
            notified.TrySetResult();
        });

        await connection.StartAsync(ConnectionString, testCancellationToken);
        Assert.True(connection.IsActive);

        connection.EndReceiveLoopWithConnectionError(new IOException("Simulated read failure"));
        await notified.Task.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);

        // The value captured inside the observer pins the ordering: the connection was already inactive when the
        // observer ran. The channel is still open, so the inactivity comes from the receive loop alone.
        Assert.False(isActiveWhenNotified);
        Assert.False(connection.IsActive);
        Assert.True(connection.IsOpen);
    }

    [Fact]
    [Trait("Rule", "C-2")]
    public async Task TestRemoteDisconnectMakesOpenConnectionInactiveBeforeObserversAreNotified()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        await using TestReportingConnection connection = new();
        bool? isActiveWhenNotified = null;
        TaskCompletionSource notified = new(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.OnRemoteDisconnected.AddObserver(e =>
        {
            isActiveWhenNotified = connection.IsActive;
            notified.TrySetResult();
        });

        await connection.StartAsync(ConnectionString, testCancellationToken);
        Assert.True(connection.IsActive);

        connection.EndReceiveLoopWithRemoteDisconnect();
        await notified.Task.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);

        Assert.False(isActiveWhenNotified);
        Assert.False(connection.IsActive);
        Assert.True(connection.IsOpen);
    }

    [Theory]
    [Trait("Rule", "C-30")]
    [Trait("Rule", "C-53")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestReceiveLoopFaultIsReportedAsConnectionErrorOnTheLoopsBehalf(bool isCancellation)
    {
        // A loop that lets an exception escape has ended without reporting it. The base class reports it, so the
        // connection is inactive and its owner hears of the failure instead of waiting on a connection nothing reads.
        // A cancellation that no stop requested is such a failure too, although it leaves the loop's task canceled
        // rather than faulted.
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        await using TestReportingConnection connection = new();
        Exception fault = isCancellation
            ? new OperationCanceledException("Simulated unrequested cancellation")
            : new InvalidOperationException("Simulated unhandled receive failure");
        bool? isActiveWhenNotified = null;
        TaskCompletionSource<Exception> notified = new(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.OnConnectionError.AddObserver(e =>
        {
            isActiveWhenNotified = connection.IsActive;
            notified.TrySetResult(e.Exception);
        });

        await connection.StartAsync(ConnectionString, testCancellationToken);
        Task receiveLoopTask = connection.ReceiveLoopTask!;
        connection.EndReceiveLoopWithUnreportedFault(fault);

        Assert.Same(fault, await notified.Task.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken));
        Assert.Equal(isCancellation, receiveLoopTask.IsCanceled);
        Assert.False(isActiveWhenNotified);
        Assert.False(connection.IsActive);
        Assert.True(connection.IsOpen);
    }

    [Theory]
    [Trait("Rule", "C-31")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestReceiveLoopFaultDuringStopIsNotReportedAsConnectionError(bool isCancellation)
    {
        // A loop that throws as it is canceled ends as part of the stop that canceled it; that is not the connection
        // failing, and reporting it would tear down an owner that is already shutting down.
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        await using TestReportingConnection connection = new()
        {
            FaultWhenStopped = isCancellation
                ? new OperationCanceledException("Simulated canceled read")
                : new ObjectDisposedException("Simulated read on a closed channel"),
        };
        int connectionErrorCount = 0;
        connection.OnConnectionError.AddObserver(e =>
        {
            Interlocked.Increment(ref connectionErrorCount);
        });

        await connection.StartAsync(ConnectionString, testCancellationToken);
        Task receiveLoopTask = connection.ReceiveLoopTask!;
        await connection.StopAsync(testCancellationToken);

        // The stop waits for the loop and for its report, so the count is settled.
        Assert.Equal(isCancellation, receiveLoopTask.IsCanceled);
        Assert.Equal(!isCancellation, receiveLoopTask.IsFaulted);
        Assert.Equal(0, connectionErrorCount);
        Assert.False(connection.IsActive);
    }

    [Fact]
    [Trait("Rule", "C-30")]
    public async Task TestReceiveLoopFaultAfterReportingItsEndIsNotReportedAgain()
    {
        // A loop that reports a connection error and then throws has already been heard; its owner is told once.
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        using TestEventListener listener = new();
        await using TestReportingConnection connection = new()
        {
            FaultAfterReporting = new ObjectDisposedException("Simulated read on a closed channel"),
        };
        int connectionErrorCount = 0;
        connection.OnConnectionError.AddObserver(e =>
        {
            Interlocked.Increment(ref connectionErrorCount);
        });

        await connection.StartAsync(ConnectionString, testCancellationToken);
        Task receiveLoopTask = connection.ReceiveLoopTask!;
        connection.EndReceiveLoopWithConnectionError(new IOException("Simulated read failure"));

        // The connection raises this once it has decided what to do about the fault. Stopping any earlier would
        // make the fault part of the stop, which is a different case.
        Assert.True(listener.WaitForEvent(
            e => e.EventName == "ConnectionError" && e.Payload![2]!.ToString()!.Contains("Simulated read on a closed channel"),
            TestTimeouts.SafetyBound));

        // The stop waits for any report about the loop, so the count is settled.
        await connection.StopAsync(testCancellationToken);

        Assert.True(receiveLoopTask.IsFaulted);
        Assert.Equal(1, connectionErrorCount);
    }

    [Fact]
    [Trait("Rule", "C-2")]
    [Trait("Rule", "C-30")]
    public async Task TestReceiveLoopThatEndsWithoutReportingMakesOpenConnectionInactive()
    {
        // The receive loop is the only reader; once it has returned, nothing can answer a send, whether or not
        // the loop reported why it ended.
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        await using TestReportingConnection connection = new();
        await connection.StartAsync(ConnectionString, testCancellationToken);
        Task receiveLoopTask = connection.ReceiveLoopTask!;

        connection.EndReceiveLoopWithoutReporting();
        await receiveLoopTask.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);

        Assert.True(connection.IsOpen);
        Assert.False(connection.IsActive);
    }

    [Fact]
    public async Task TestConnectionErrorIsReportedWhenLoggingTheErrorFails()
    {
        // A log observer that throws on the error message is reported through the connection's observer-error
        // reporter rather than thrown, so the error observers are notified, and the receive loop ends normally.
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        await using TestReportingConnection connection = new();
        connection.OnLogMessage.AddObserver(e =>
        {
            if (e.Level == WebDriverBiDiLogLevel.Error)
            {
                throw new InvalidOperationException("Simulated log observer failure");
            }
        });

        TaskCompletionSource notified = new(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.OnConnectionError.AddObserver(e =>
        {
            notified.TrySetResult();
        });

        await connection.StartAsync(ConnectionString, testCancellationToken);
        Task receiveLoopTask = connection.ReceiveLoopTask!;
        connection.EndReceiveLoopWithConnectionError(new IOException("Simulated read failure"));

        await notified.Task.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);
        await receiveLoopTask.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);
        Assert.False(connection.IsActive);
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
}
