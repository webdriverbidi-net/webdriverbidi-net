namespace WebDriverBiDi.Protocol;

using System.Net.WebSockets;
using System.Text;
using System.Threading;
using PinchHitter;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests of sending data.
/// </summary>
public partial class WebSocketConnectionTests
{
    [Fact]
    [Trait("Rule", "C-16")]
    public async Task TestConnectionCanSendData()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        await using WebSocketConnection connection = new();
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        this.WaitForServerToRegisterConnection();
        this.serverDataReceivedObserver = server.OnDataReceived.AddObserver(this.OnSocketDataReceived);

        await connection.SendDataAsync("Hello world"u8.ToArray(), TestContext.Current.CancellationToken);
        string dataReceivedByServer = this.WaitForServerToReceiveData();

        Assert.Equal("Hello world", dataReceivedByServer);
        await connection.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestCannotSendDataOnAConnectionNotYetStarted()
    {
        await using WebSocketConnection connection = new()
        {
            StartupTimeout = TimeSpan.FromSeconds(1),
            ShutdownTimeout = TimeSpan.FromSeconds(1),
        };
        Assert.StartsWith("The WebSocket connection is not active", (await Assert.ThrowsAnyAsync<WebDriverBiDiException>(async () => await connection.SendDataAsync("This send should fail"u8.ToArray(), TestContext.Current.CancellationToken))).Message);
    }

    [Fact]
    public async Task TestCannotSendDataOnAConnectionThatHasBeenClosed()
    {
        // The send guard fires on IsActive alone, which is false for a connection that was never started,
        // for one that has been closed, and for one whose receive loop has ended. It does not distinguish
        // them, so its message must describe all of them rather than telling a caller who did start the
        // connection that they forgot to.
        await using Server server = this.CreateServer();
        await server.StartAsync();

        await using WebSocketConnection connection = new();
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        this.WaitForServerToRegisterConnection();
        await connection.StopAsync(TestContext.Current.CancellationToken);

        WebDriverBiDiConnectionException exception = await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(async () => await connection.SendDataAsync("This send should fail"u8.ToArray(), TestContext.Current.CancellationToken));
        Assert.Contains("is not active", exception.Message);
        Assert.Contains("has not been started, it has already been closed, or its receive loop has ended", exception.Message);
    }

    [Fact]
    [Trait("Rule", "C-12")]
    public async Task TestDataSendOperationsAreSynchronized()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        TaskCompletionSource sendBarrier = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new(timeProvider)
        {
            BypassStart = false,
            BypassDataSend = false,
            SendBarrier = sendBarrier,
            DataTimeout = TimeSpan.FromSeconds(10),
        };
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);

        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.OnDataSendStarting.AddObserver(e => taskCompletionSource.TrySetResult());

        string registeredConnectionId = this.WaitForServerToRegisterConnection();
        Task firstSendTask = Task.Run(() => connection.SendDataAsync("first data"u8.ToArray(), TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);

        // Wait until the first send has acquired the semaphore and is blocked on the barrier,
        // then attempt a second send which must time out before the barrier releases.
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        // The data timeout is elapsed on the virtual clock as soon as the second send arms it.
        Task secondSendTask = connection.SendDataAsync("second data"u8.ToArray(), TestContext.Current.CancellationToken);
        await timeProvider.AdvanceUntilCompletedAsync(secondSendTask, connection.DataTimeout + TimeSpan.FromMilliseconds(1), TestContext.Current.CancellationToken);
        Assert.Equal("Timed out waiting to access connection for sending; only one send operation is permitted at a time.", (await Assert.ThrowsAnyAsync<WebDriverBiDiTimeoutException>(async () => await secondSendTask)).Message);
        sendBarrier.SetResult();

        // The stop's own shutdown wait is also on the virtual clock, so elapse it the same way should
        // the receive loop not end promptly.
        Task stopTask = connection.StopAsync(TestContext.Current.CancellationToken);
        await timeProvider.AdvanceUntilCompletedAsync(stopTask, connection.ShutdownTimeout + TimeSpan.FromMilliseconds(1), TestContext.Current.CancellationToken);
        await stopTask;

        // The first send may fault with a WebDriverBiDiConnectionException if StopAsync aborted
        // the WebSocket before the send completed. Observe the exception to prevent
        // UnobservedTaskException from being raised when the task is garbage-collected.
        try
        {
            await firstSendTask;
        }
        catch (WebDriverBiDiConnectionException)
        {
        }
        catch (OperationCanceledException)
        {
        }
    }

    [Fact]
    public async Task TestSendDataThrowsWhenConnectionBecomesInactiveAfterSemaphoreAcquired()
    {
        int isActiveCallCount = 0;
        await using TestWebSocketConnection connection = new();
        await connection.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        connection.BypassStart = false;

        // Installed after the connection is started, because Connection.StartAsync refuses to start a
        // connection that already reports itself as active.
        connection.IsConnectionOpenOverride = () =>
        {
            int count = Interlocked.Increment(ref isActiveCallCount);
            return count <= 1;
        };

        WebDriverBiDiConnectionException exception = await Assert.ThrowsAnyAsync<WebDriverBiDiConnectionException>(async () => await connection.SendDataAsync("data"u8.ToArray(), TestContext.Current.CancellationToken));
        Assert.Equal("The WebSocket connection was closed before the send could be completed", exception.Message);
    }

    [Fact]
    public async Task TestSendDataWrapsWebSocketExceptionInConnectionException()
    {
        await using TestWebSocketConnection connection = new()
        {
            ThrowWebSocketExceptionOnSend = true,
            BypassDataSend = false,
        };
        await connection.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        connection.BypassStart = false;
        connection.IsConnectionOpenOverride = () => true;

        WebDriverBiDiConnectionException exception = await Assert.ThrowsAnyAsync<WebDriverBiDiConnectionException>(async () => await connection.SendDataAsync("data"u8.ToArray(), TestContext.Current.CancellationToken));
        Assert.Contains("Simulated WebSocket failure", exception.Message);
        Assert.IsType<WebSocketException>(exception.InnerException);
    }

    [Fact]
    public async Task TestSendDataThrowsWhenCancellationTokenIsCanceled()
    {
        await using TestWebSocketConnection connection = new();
        await connection.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        using CancellationTokenSource cts = new();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await connection.SendDataAsync(Encoding.UTF8.GetBytes("test"), cts.Token));
    }

    [Fact]
    public async Task TestCancelingSendThatWaitsForAnotherSendReportsTheTokenOfTheCaller()
    {
        TestTimeProvider timeProvider = new();
        TaskCompletionSource sendBarrier = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using TestWebSocketConnection connection = new(timeProvider)
        {
            SendBarrier = sendBarrier,
        };
        await connection.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        // The first send holds the connection until the barrier is released, and the second arms its timeout just
        // before it waits for the first.
        Task firstSendTask = connection.SendDataAsync(Encoding.UTF8.GetBytes("first"), TestContext.Current.CancellationToken);
        using CancellationTokenSource cancellationTokenSource = new();
        int observedTimerCount = timeProvider.TimerCount;
        Task secondSendTask = connection.SendDataAsync(Encoding.UTF8.GetBytes("second"), cancellationTokenSource.Token);
        await timeProvider.WaitForTimerCreatedAsync(observedTimerCount).WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        cancellationTokenSource.Cancel();

        OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await secondSendTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));
        Assert.Equal(cancellationTokenSource.Token, exception.CancellationToken);

        sendBarrier.SetResult();
        await firstSendTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Equal("first", connection.DataSent);
    }

    [Fact]
    public async Task TestSendDataWithDefaultCancellationTokenUsesConnectionToken()
    {
        await using TestWebSocketConnection connection = new();
        await connection.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        connection.BypassStart = false;
        connection.IsConnectionOpenOverride = () => true;

        byte[] payload = """{"id":1,"method":"session.new","params":{}}"""u8.ToArray();
#pragma warning disable xUnit1051 // intentionally omits token to exercise the CancellationToken.None branch
        await connection.SendDataAsync(payload);
#pragma warning restore xUnit1051
        Assert.Equal("""{"id":1,"method":"session.new","params":{}}""", connection.DataSent);

        // The name of this test is a claim about which token the send used, so assert it: with no
        // caller token, stopping the connection is what cancels the token passed down.
        Assert.False(connection.LastSendCancellationToken.IsCancellationRequested);
        await connection.StopAsync(TestContext.Current.CancellationToken);
        Assert.True(connection.ObservedConnectionCancellationToken.IsCancellationRequested);
        Assert.True(connection.LastSendCancellationToken.IsCancellationRequested);
    }

    [Fact]
    [Trait("Rule", "C-14")]
    public async Task TestSendDataWithCallerTokenDoesNotCancelWriteInProgress()
    {
        // A caller's token is honored only until the write begins. Canceling a WebSocket send aborts the socket,
        // which would end the session for every command using it, so a caller who gives up once the write has
        // begun leaves the write to complete. The write is held open so that its token can be inspected while the
        // send is still under way.
        TaskCompletionSource writeEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseWrite = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using TestWebSocketConnection connection = new()
        {
            SendWebSocketDataOverride = async data =>
            {
                writeEntered.TrySetResult();
                await releaseWrite.Task;
            },
        };
        await connection.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        connection.BypassStart = false;
        connection.IsConnectionOpenOverride = () => true;

        using CancellationTokenSource callerTokenSource = new();
        Task sendTask = connection.SendDataAsync("test"u8.ToArray(), callerTokenSource.Token);
        await writeEntered.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        CancellationToken writeToken = connection.LastSendCancellationToken;
        try
        {
            callerTokenSource.Cancel();
            Assert.False(writeToken.IsCancellationRequested, "Canceling the caller's token canceled the send in progress.");
        }
        finally
        {
            releaseWrite.TrySetResult();
        }

        // The send completes, and the connection remains usable.
        await sendTask;
        Assert.True(connection.IsActive);
        await connection.SendDataAsync("next"u8.ToArray(), TestContext.Current.CancellationToken);
    }

    [Fact]
    [Trait("Rule", "C-15")]
    [Trait("Rule", "C-29")]
    public async Task TestDisposeDuringSendLeavesTheSendAbleToFinish()
    {
        // Disposing the connection cancels a send in progress, but the send may still be unwinding when
        // disposal finishes. The send semaphore is never disposed, so the send still releases it cleanly,
        // rather than throwing ObjectDisposedException.
        TaskCompletionSource writeEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseWrite = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new(timeProvider)
        {
            SendWebSocketDataOverride = async data =>
            {
                writeEntered.TrySetResult();
                await releaseWrite.Task;
            },
        };
        await connection.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        connection.BypassStart = false;
        connection.IsConnectionOpenOverride = () => true;

        Task sendTask = connection.SendDataAsync("test"u8.ToArray(), TestContext.Current.CancellationToken);
        await writeEntered.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Task disposeTask = connection.DisposeAsync().AsTask();
        await timeProvider.AdvanceUntilCompletedAsync(disposeTask, connection.ShutdownTimeout, TestContext.Current.CancellationToken);
        await disposeTask;
        Assert.True(connection.Disposed);

        await timeProvider.AdvanceUntilCompletedAsync(sendTask, connection.ShutdownTimeout, TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(() => sendTask);
        releaseWrite.SetResult();
        await connection.ResourcesReleased.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
    }

    [Fact]
    [Trait("Rule", "C-14")]
    [Trait("Rule", "C-15")]
    public async Task TestSendDataWithCallerTokenIsCanceledWhenConnectionIsStopped()
    {
        // Stopping the connection is the one thing that interrupts a send in progress, even though its caller
        // supplied a token of its own, which is never canceled here.
        TaskCompletionSource writeEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseWrite = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestTimeProvider timeProvider = new();
        await using TestWebSocketConnection connection = new(timeProvider)
        {
            SendWebSocketDataOverride = async data =>
            {
                writeEntered.TrySetResult();
                await releaseWrite.Task;
            },
        };
        await connection.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        connection.BypassStart = false;
        connection.IsConnectionOpenOverride = () => true;

        using CancellationTokenSource callerTokenSource = new();
        Task sendTask = connection.SendDataAsync("test"u8.ToArray(), callerTokenSource.Token);
        await writeEntered.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        CancellationToken writeToken = connection.LastSendCancellationToken;
        try
        {
            Assert.False(writeToken.IsCancellationRequested);
            Task stopTask = connection.StopAsync(TestContext.Current.CancellationToken);
            await timeProvider.AdvanceUntilCompletedAsync(stopTask, connection.ShutdownTimeout, TestContext.Current.CancellationToken);
            await stopTask;
            Assert.False(callerTokenSource.IsCancellationRequested);
            await timeProvider.AdvanceUntilCompletedAsync(sendTask, connection.ShutdownTimeout, TestContext.Current.CancellationToken);
            await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(() => sendTask);
            Assert.True(writeToken.IsCancellationRequested, "Stopping the connection did not cancel the send in progress.");
        }
        finally
        {
            releaseWrite.TrySetResult();
        }
    }
}
