namespace WebDriverBiDi.Protocol;

using System.Text;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests of what every <see cref="Connection"/> gets from the base class, exercised through a minimal custom
/// connection rather than one of the connections the library ships, so that no transport-specific behavior can
/// supply what the base class is meant to guarantee.
/// </summary>
public class ConnectionTests
{
    private const string ConnectionString = "custom://remote";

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
    public async Task TestThrowingLogObserverDoesNotDisruptTheConnectionLifecycle()
    {
        // A connection used without a transport reports a failing observer through its default reporter, which
        // records it rather than throwing it. A log observer that throws on every message therefore cannot keep
        // StartAsync from completing, StopAsync from canceling the connection and waiting for its receive loop,
        // or DisposeAsync from releasing the connection's resources.
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TestReportingConnection connection = new();
        connection.OnLogMessage.AddObserver(e => throw new InvalidOperationException("Simulated log observer failure"));

        await connection.StartAsync(ConnectionString, testCancellationToken);
        Assert.True(connection.IsActive);
        Task receiveLoopTask = connection.ReceiveLoopTask!;

        await connection.StopAsync(testCancellationToken);
        Assert.Equal(1, connection.StopConnectionCallCount);
        Assert.True(receiveLoopTask.IsCompleted);
        Assert.False(connection.IsActive);

        await connection.DisposeAsync();
        Assert.Equal(1, connection.DisposeCoreCallCount);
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

    [Fact]
    [Trait("Rule", "C-23")]
    public async Task TestDeliveringPooledMemoryPassesOwnershipToTheObserverAndLogsTheMessage()
    {
        await using TestReportingConnection connection = new()
        {
            LogLevel = WebDriverBiDiLogLevel.Trace,
        };
        LogRecorder logMessages = new(connection.OnLogMessage);
        ConnectionDataReceivedEventArgs? delivered = null;
        connection.OnDataReceived.AddObserver(e => delivered = e);

        using TrackingMemoryOwner owner = new(Encoding.UTF8.GetBytes("Hello"));
        await connection.DeliverMessageAsync(owner, owner.Length);

        // The observer received the very memory the connection was handed, so no copy was made, and it now owns it.
        Assert.NotNull(delivered);
        Assert.Same(owner, delivered.BufferOwner);
        Assert.Equal(owner.Length, delivered.DataLength);
        Assert.False(owner.IsDisposed);
        await logMessages.FlushAsync(connection.RaiseLogMessageEventAsync, TestContext.Current.CancellationToken);
        Assert.Equal(["RECV <<< Hello"], logMessages.Messages);
    }

    [Fact]
    [Trait("Rule", "C-23")]
    public async Task TestDeliveringPooledMemoryWithNoObserverReturnsTheMemoryWithoutLogging()
    {
        await using TestReportingConnection connection = new()
        {
            LogLevel = WebDriverBiDiLogLevel.Trace,
        };
        LogRecorder logMessages = new(connection.OnLogMessage);

        TrackingMemoryOwner owner = new(Encoding.UTF8.GetBytes("Hello"));
        await connection.DeliverMessageAsync(owner, owner.Length);

        Assert.True(owner.IsDisposed);
        await logMessages.FlushAsync(connection.RaiseLogMessageEventAsync, TestContext.Current.CancellationToken);
        Assert.Empty(logMessages);
    }

    [Fact]
    public async Task TestDeliveringAMessageSucceedsWhenLoggingTheMessageFails()
    {
        // The message is logged before it is delivered. A log observer that throws is reported rather than
        // thrown, so the message is still delivered.
        await using TestReportingConnection connection = new()
        {
            LogLevel = WebDriverBiDiLogLevel.Trace,
        };
        connection.OnLogMessage.AddObserver(e => throw new InvalidOperationException("Simulated log observer failure"));
        int deliveredCount = 0;
        connection.OnDataReceived.AddObserver(e => Interlocked.Increment(ref deliveredCount));

        TrackingMemoryOwner owner = new(Encoding.UTF8.GetBytes("Hello"));
        await connection.DeliverMessageAsync(owner, owner.Length);

        Assert.Equal(1, deliveredCount);
    }

    [Fact]
    [Trait("Rule", "C-23")]
    public async Task TestDeliveringAMessageReturnsTheMemoryWhenTheObserverLeavesMeanwhile()
    {
        await using TestReportingConnection connection = new();
        int deliveredCount = 0;
        EventObserver<ConnectionDataReceivedEventArgs> dataObserver = connection.OnDataReceived.AddObserver(e => Interlocked.Increment(ref deliveredCount));

        // The memory is read once to check the length, before the connection looks for an observer, and again after it.
        int readCount = 0;
        TrackingMemoryOwner owner = new(Encoding.UTF8.GetBytes("Hello"));
        owner.MemoryRead = () =>
        {
            readCount++;
            if (readCount == 2)
            {
                dataObserver.Unobserve();
            }
        };
        await connection.DeliverMessageAsync(owner, owner.Length);

        Assert.Equal(2, readCount);
        Assert.Equal(0, deliveredCount);
        Assert.True(owner.IsDisposed);
    }

    [Fact]
    public async Task TestDeliveringNullPooledMemoryThrows()
    {
        await using TestReportingConnection connection = new();

        ArgumentNullException exception = await Assert.ThrowsAsync<ArgumentNullException>(async () => await connection.DeliverMessageAsync(null!, 0));
        Assert.Equal("messageOwner", exception.ParamName);
    }

    [Fact]
    public async Task TestDeliveringNullMessageBufferThrows()
    {
        await using TestReportingConnection connection = new();

        ArgumentNullException exception = await Assert.ThrowsAsync<ArgumentNullException>(async () => await connection.DeliverMessageBufferAsync(null!));
        Assert.Equal("messageBuffer", exception.ParamName);
    }

    [Theory]
    [Trait("Rule", "C-23")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestDeliveringPooledMemoryWithLengthOutsideTheMemoryThrowsAndReturnsTheMemory(bool isLengthPastTheEnd)
    {
        await using TestReportingConnection connection = new();
        int deliveredCount = 0;
        connection.OnDataReceived.AddObserver(e => Interlocked.Increment(ref deliveredCount));

        TrackingMemoryOwner owner = new(Encoding.UTF8.GetBytes("Hello"));
        int messageLength = isLengthPastTheEnd ? owner.Memory.Length + 1 : -1;
        ArgumentOutOfRangeException exception = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await connection.DeliverMessageAsync(owner, messageLength));

        Assert.Equal("messageLength", exception.ParamName);
        Assert.True(owner.IsDisposed);
        Assert.Equal(0, deliveredCount);
    }
}
