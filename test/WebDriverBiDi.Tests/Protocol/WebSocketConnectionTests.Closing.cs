namespace WebDriverBiDi.Protocol;

using System.Net.WebSockets;
using System.Threading;
using PinchHitter;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests of closing the WebSocket, whichever end begins it.
/// </summary>
public partial class WebSocketConnectionTests
{
    [Fact]
    public async Task TestStopWithoutStart()
    {
        await using WebSocketConnection connection = new();
        Assert.False(connection.IsActive);
        await connection.StopAsync(TestContext.Current.CancellationToken);
        Assert.False(connection.IsActive);
    }

    [Fact]
    public async Task TestStopWithoutStartLogsClientStateNone()
    {
        await using WebSocketConnection connection = new();
        // This test asserts on Debug or Trace messages, which the default minimum level excludes.
        connection.LogLevel = WebDriverBiDiLogLevel.Trace;
        LogRecorder connectionLog = new(connection.OnLogMessage);
        await connection.StopAsync(TestContext.Current.CancellationToken);

        List<string> expectedLogEntries =
        [
            "Closing WebSocket connection",
            "Client state is None",
            "WebSocket connection closed"
        ];
        await connectionLog.WaitForAsync("WebSocket connection closed", TestContext.Current.CancellationToken);
        Assert.Equal(expectedLogEntries, connectionLog.Messages);
    }

    [Fact]
    public async Task TestStopForcesCancellationOfDataReceiveTask()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        await using TestWebSocketConnection connection = new()
        {
            BypassStart = false,
            BypassStop = false,
        };
        Assert.False(connection.IsActive);
        connection.OnDataReceived.AddObserver(this.OnConnectionDataReceivedAsync);
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        string registeredConnectionId = this.WaitForServerToRegisterConnection();
        Assert.True(connection.IsActive);

        // Send data to the connection, which should force the receive data
        // task to enter a waiting state after receiving the first message.
        await server.SendWebSocketDataAsync(registeredConnectionId, "Hello back");
        byte[] dataReceivedByConnection = this.WaitForConnectionToReceiveData();
        await connection.StopAsync(TestContext.Current.CancellationToken);
        Assert.False(connection.IsActive);
    }

    [Fact]
    public async Task TestConnectionStopCanBeCalledMultipleTimes()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        await using WebSocketConnection connection = new();
        // This test asserts on Debug or Trace messages, which the default minimum level excludes.
        connection.LogLevel = WebDriverBiDiLogLevel.Trace;
        LogRecorder connectionLog = new(connection.OnLogMessage);
        connection.OnDataReceived.AddObserver(this.OnConnectionDataReceivedAsync);
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        this.WaitForServerToRegisterConnection();
        await connection.StopAsync(TestContext.Current.CancellationToken);
        await connection.StopAsync(TestContext.Current.CancellationToken);

        // The connection closes once: the second call finds it closed, and logs nothing.
        await connectionLog.WaitForAsync("WebSocket connection closed", TestContext.Current.CancellationToken);
        Assert.Single(connectionLog.Messages, item => item == "Closing WebSocket connection");
        Assert.Single(connectionLog.Messages, item => item == "Client state is Closed");
        await connectionLog.WaitForAsync("Ending processing loop in state Closed", TestContext.Current.CancellationToken);
    }

    [Fact]
    [Trait("Rule", "C-33")]
    public async Task TestConnectionHandlesUnexpectedRemoteEndStop()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        List<string> expectedLogEntries =
        [
            $"Opening WebSocket connection to ws://127.0.0.1:{server.Port}",
            "WebSocket connection opened",

            // The remote end stops without a close handshake, so the receive loop faults and ends
            // before this test calls StopAsync; the closing entries follow, not precede, those two.
            "Unexpected error during receive of data: The remote party closed the WebSocket connection without completing the close handshake.",
            "Ending processing loop in state Aborted",
            "Closing WebSocket connection",
            "Client state is Aborted",
            "WebSocket connection closed"
        ];

        await using WebSocketConnection connection = new()
        {
            ShutdownTimeout = TimeSpan.FromSeconds(1),
        };
        // This test asserts on Debug or Trace messages, which the default minimum level excludes.
        connection.LogLevel = WebDriverBiDiLogLevel.Trace;
        LogRecorder connectionLog = new(connection.OnLogMessage);
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        this.WaitForServerToRegisterConnection();
        await server.StopAsync();

        // Wait for the receive loop to fully exit with the socket in the Aborted state before calling
        // StopAsync. Waiting only for OnConnectionError is not enough: the error is reported before the
        // socket has definitively transitioned to Aborted, so StopAsync could observe State == Open,
        // take the close path instead of the early-exit path, and never log "Client state is Aborted".
        // The receive loop logs "Ending processing loop in state Aborted" only once client.State is
        // Aborted (a terminal state), so gating on it guarantees StopAsync sees Aborted.
        await connectionLog.WaitForAsync("Ending processing loop in state Aborted", TestContext.Current.CancellationToken);

        await connection.StopAsync(TestContext.Current.CancellationToken);

        await connectionLog.WaitForAsync("WebSocket connection closed", TestContext.Current.CancellationToken);
        Assert.Equal(expectedLogEntries, connectionLog.Messages);

        // The sequence assertion above compares message text only. A failure that ends the receive
        // loop is an error, not information, so that one entry's level is pinned separately: a
        // consumer filtering at Warn or above must still see the message carrying the socket-level
        // detail.
        Assert.Contains(connectionLog, log => log.Message.StartsWith("Unexpected error during receive of data", StringComparison.Ordinal) && log.Level == WebDriverBiDiLogLevel.Error);
    }

    [Fact]
    [Trait("Rule", "C-38")]
    [Trait("Rule", "C-59")]
    public async Task TestConnectionStopWhileReceiveBlocked()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        // This test deterministically exercises the path where StopAsync is called while the
        // socket is still Open, so the close handshake runs (not the early-exit path).
        // The ReceiveHandler blocks until cancellation, keeping client.State == Open, and so the
        // loop never reads the server's answer to the close handshake: the handshake wait can end
        // only when ShutdownTimeout elapses.
        List<string> expectedLogEntries =
        [
            $"Opening WebSocket connection to ws://127.0.0.1:{server.Port}",
            "WebSocket connection opened",
            "Closing WebSocket connection",
            "Timed out waiting for the WebSocket connection to close by agreement with the remote end",
            "Ending processing loop in state Aborted",
            "WebSocket connection closed"
        ];

        TestTimeProvider timeProvider = new();
        TaskCompletionSource closeFrameSent = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new(timeProvider)
        {
            BypassStart = false,
            BypassStop = false,
            ShutdownTimeout = TimeSpan.FromSeconds(1),
            CloseFrameSentSignal = closeFrameSent,
            ReceiveHandler = async (buffer, cancellationToken, callCount) =>
            {
                // Block until StopAsync cancels the token. Keeps client.State == Open.
                // Note that the return value is unreachable because the cancellation
                // will cause the receive loop to exit before processing the return,
                // but it satisfies the delegate signature.
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                return new(0, WebSocketMessageType.Text, true);
            }
        };

        LogRecorder connectionLog = new(connection.OnLogMessage);

        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        this.WaitForServerToRegisterConnection();

        // Receive loop is blocked in ReceiveHandler; client.State is still Open.
        Task stopTask = connection.StopAsync(TestContext.Current.CancellationToken);

        // The handshake arms its ShutdownTimeout before it sends the Close frame, so elapsing the timeout as soon
        // as it is armed could cancel the send itself. Elapse it only once the frame has been sent; the handshake
        // wait then ends on the virtual clock, with no wall-clock delay. The later wait for the receive loop arms a
        // timer of its own, which is never elapsed: the loop ends as soon as the stop cancels it.
        await closeFrameSent.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        timeProvider.Advance(connection.ShutdownTimeout);
        await stopTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        await connectionLog.WaitForAsync("WebSocket connection closed", TestContext.Current.CancellationToken);

        // The canceled handshake and the canceled receive loop end on their own, so the state that the handshake logs, and when,
        // depends on which ends first.
        List<string> messages = [.. connectionLog.Messages];
        Assert.Single(messages, message => message is "Client state is CloseSent" or "Client state is Aborted");
        Assert.Equal(expectedLogEntries, messages.Where(message => !message.StartsWith("Client state is ", StringComparison.Ordinal)));
    }

    /// <summary>
    /// A stop must close the socket even when the receive loop, busy delivering a message, cannot see the remote
    /// end's answer to the close handshake.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestStopClosesTheSocketWhileAMessageIsBeingDelivered(bool isStopCanceled)
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        await using Server server = this.CreateServer();
        await server.StartAsync();
        TaskCompletionSource closeFrameSent = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource deliveryEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseDelivery = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource closeByAgreementEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestTimeProvider timeProvider = new();
        await using TestWebSocketConnection connection = new(timeProvider)
        {
            BypassStart = false,
            BypassStop = false,
            CloseFrameSentSignal = closeFrameSent,
            StopReturning = () =>
            {
                closeByAgreementEnded.TrySetResult();
                return Task.CompletedTask;
            },
        };
        connection.OnDataReceived.AddObserver(async e =>
        {
            e.BufferOwner.Dispose();
            deliveryEntered.TrySetResult();
            await releaseDelivery.Task;
        });
        string url = $"ws://127.0.0.1:{server.Port}";
        await connection.StartAsync(url, testCancellationToken);
        string registeredConnectionId = this.WaitForServerToRegisterConnection();
        await server.SendWebSocketDataAsync(registeredConnectionId, "message");
        await deliveryEntered.Task.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);

        using CancellationTokenSource stopTokenSource = new();
        Task stopTask = connection.StopAsync(stopTokenSource.Token);
        await closeFrameSent.Task.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);
        if (isStopCanceled)
        {
            // Canceling ends only the wait of this caller. The connection goes on closing.
            stopTokenSource.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stopTask);
            stopTask = connection.StopAsync(testCancellationToken);
        }

        await timeProvider.AdvanceUntilCompletedAsync(stopTask, connection.ShutdownTimeout + TimeSpan.FromMilliseconds(1), testCancellationToken);
        await stopTask;
        await closeByAgreementEnded.Task.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);

        // The message is still being delivered, so the stop itself has closed the socket.
        WebSocketState stoppedState = connection.CreatedClientWebSockets[0].State;
        bool isActiveAfterStop = connection.IsActive;
        releaseDelivery.TrySetResult();
        Assert.Equal(WebSocketState.Aborted, stoppedState);
        Assert.False(isActiveAfterStop);
    }

    [Fact]
    public async Task TestRemoteCloseThatCannotBeAcknowledgedIsReportedAsARemoteDisconnect()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        await using Server server = this.CreateServer();
        await server.StartAsync();
        TaskCompletionSource<string> endReported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new() { BypassStart = false };
        connection.ReceiveHandler = async (buffer, cancellationToken, callCount) =>
        {
            // The socket sends one Close frame only, so the answer to this one fails.
            await connection.CreatedClientWebSockets[0].CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "Closing", cancellationToken);
            return new WebSocketReceiveResult(0, WebSocketMessageType.Close, true);
        };
        connection.OnConnectionError.AddObserver(_ => endReported.TrySetResult("error"));
        connection.OnRemoteDisconnected.AddObserver(_ => endReported.TrySetResult("remote disconnect"));

        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", testCancellationToken);

        Assert.Equal("remote disconnect", await endReported.Task.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken));
        await connection.DisposeAsync();
    }

    [Theory]
    [Trait("Rule", "C-31")]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task TestReadThatFailsDuringAStopIsNotReportedAsAnError(bool isCloseHandshakeSkipped, bool isWebSocketException)
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        await using Server server = this.CreateServer();
        await server.StartAsync();
        TaskCompletionSource closeFrameSent = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource readEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int errorCount = 0;
        await using TestWebSocketConnection connection = new()
        {
            BypassStart = false,
            BypassStop = isCloseHandshakeSkipped,
            CloseFrameSentSignal = closeFrameSent,
            ReceiveHandler = async (buffer, cancellationToken, callCount) =>
            {
                readEntered.TrySetResult();
                await Task.WhenAny(closeFrameSent.Task, Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken));
                throw isWebSocketException ? new WebSocketException("read failure") : new InvalidOperationException("read failure");
            },
        };
        connection.OnConnectionError.AddObserver(_ =>
        {
            Interlocked.Increment(ref errorCount);
        });
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", testCancellationToken);
        await readEntered.Task.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);

        await connection.StopAsync(testCancellationToken);

        Assert.Equal(0, errorCount);
    }

    /// <summary>
    /// A stop that finds the connection not yet open must still leave it closed when the connect completes before
    /// the stop cancels it.
    /// </summary>
    [Fact]
    public async Task TestStopClosesTheSocketWhenTheReceiveLoopEndsBeforeItsCancellationCallbacksHaveRun()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        await using Server server = this.CreateServer();
        await server.StartAsync();
        TaskCompletionSource receiveEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource receiveEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool hasLoopEndedFirst = false;
        await using TestWebSocketConnection connection = new() { BypassStart = false };
        connection.ReceiveHandler = async (buffer, cancellationToken, callCount) =>
        {
            // The callback registered last runs first. It holds up the others until the loop has ended. Its registration is
            // not disposed, as that would wait for the callback.
            _ = cancellationToken.Register(() =>
            {
                receiveEnded.TrySetResult();
                hasLoopEndedFirst = connection.ReceiveLoopTask!.Wait(TestTimeouts.SafetyBound, CancellationToken.None);
            });
            receiveEntered.TrySetResult();
            await receiveEnded.Task;
            return new(0, WebSocketMessageType.Text, true);
        };
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", testCancellationToken);
        await receiveEntered.Task.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);

        await connection.StopAsync(testCancellationToken).WaitAsync(TestTimeouts.SafetyBound + TestTimeouts.SafetyBound, testCancellationToken);

        Assert.True(hasLoopEndedFirst);
        Assert.Equal(WebSocketState.Aborted, connection.CreatedClientWebSockets[0].State);
    }

    [Fact]
    [Trait("Rule", "C-10")]
    [Trait("Rule", "C-11")]
    public async Task TestStopClosesTheSocketOfAConnectThatCompletesDuringIt()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        await using Server server = this.CreateServer();
        await server.StartAsync();
        TaskCompletionSource connectStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseConnect = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using TestWebSocketConnection connection = new()
        {
            BypassStart = false,
            BypassStop = false,

            // Ends when the stop cancels it, without a read of the socket whose cancellation would close it.
            ReceiveHandler = async (buffer, cancellationToken, callCount) =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                return new(0, WebSocketMessageType.Text, true);
            },
        };

        // Connects although the stop has canceled the attempt.
        connection.ConnectWebSocketOverride = async (uri, token) =>
        {
            connectStarted.TrySetResult();
            await releaseConnect.Task;
            await connection.CreatedClientWebSockets[0].ConnectAsync(uri, testCancellationToken);
        };
        string url = $"ws://127.0.0.1:{server.Port}";
        Task startTask = connection.StartAsync(url, testCancellationToken);
        await connectStarted.Task.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);
        Task stopTask = connection.StopAsync(testCancellationToken);
        releaseConnect.TrySetResult();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => startTask.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken));
        await stopTask.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);

        Assert.Equal(WebSocketState.Aborted, connection.CreatedClientWebSockets[0].State);
        Assert.False(connection.IsActive);
    }

    [Fact]
    [Trait("Rule", "C-60")]
    public async Task TestConnectionStopBoundsWaitForUnresponsiveReceiveLoop()
    {
        // Regression guard for the receive-loop wait in StopAsync being bounded by ShutdownTimeout.
        // Unlike TestConnectionStopWhileReceiveBlocked, whose ReceiveHandler unblocks on cancellation,
        // this handler blocks on a test-controlled signal and ignores the connection's cancellation
        // token, so the receive loop does not finish when StopAsync cancels it. An unbounded
        // "await this.DataReceiveTask" would hang; a bounded wait returns after ShutdownTimeout and
        // logs a warning, leaving the receive task to finish on its own later.
        await using Server server = this.CreateServer();
        await server.StartAsync();

        TaskCompletionSource<WebSocketReceiveResult> receiveLoopBlock = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource receiveHandlerEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new(timeProvider)
        {
            BypassStart = false,
            ShutdownTimeout = TimeSpan.FromSeconds(10),
            ReceiveHandler = (buffer, cancellationToken, callCount) =>
            {
                // Deliberately ignore the cancellation token so the receive loop stays blocked even
                // after StopAsync cancels the connection.
                receiveHandlerEntered.TrySetResult();
                return receiveLoopBlock.Task;
            },
        };

        LogRecorder connectionLog = new(connection.OnLogMessage);

        try
        {
            await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
            this.WaitForServerToRegisterConnection();

            // Ensure the receive loop is actually parked in the (uncancellable) handler before
            // stopping, so the wait deterministically reaches the ShutdownTimeout bound.
            await receiveHandlerEntered.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

            // The shutdown timeout is elapsed on the virtual clock as soon as the stop arms it; a
            // stop whose wait was not bounded by ShutdownTimeout would hang here until the
            // guard inside AdvanceUntilCompletedAsync fired.
            Task stopTask = connection.StopAsync(TestContext.Current.CancellationToken);
            await timeProvider.AdvanceUntilCompletedAsync(stopTask, connection.ShutdownTimeout + TimeSpan.FromMilliseconds(1), TestContext.Current.CancellationToken);
            await stopTask;


            await connectionLog.WaitForAsync("Timed out waiting for WebSocket connection receive loop to complete during shutdown; ReceiveDataAsync was given up", TestContext.Current.CancellationToken);

            // The double skips the close handshake, but the connection has been stopped all the same.
            Assert.False(connection.IsActive);
        }
        finally
        {
            // Release the receive loop so it can complete and not leak past the test.
            receiveLoopBlock.TrySetResult(new WebSocketReceiveResult(0, WebSocketMessageType.Close, true));
            await connection.DisposeAsync();
        }
    }

    [Fact]
    [Trait("Rule", "C-37")]
    public async Task TestConnectionInitiateWebSocketClose()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        List<string> expectedLogEntries =
        [
            $"Opening WebSocket connection to ws://127.0.0.1:{server.Port}",
            "WebSocket connection opened",
            "Closing WebSocket connection",
            "Ending processing loop in state Closed",
            "Client state is Closed",
            "WebSocket connection closed"
        ];

        Exception? connectionError = null;
        await using WebSocketConnection connection = new();
        LogRecorder connectionLog = new(connection.OnLogMessage);
        connection.OnConnectionError.AddObserver(e =>
        {
            connectionError = e.Exception;
        });
        connection.OnDataReceived.AddObserver(this.OnConnectionDataReceivedAsync);
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        this.WaitForServerToRegisterConnection();
        await connection.StopAsync(TestContext.Current.CancellationToken);

        // Checked first so that a failure names its cause: the log comparison below truncates the error's
        // message, and says nothing of where in the close the error was raised.
        Assert.True(connectionError is null, $"The connection reported an error during a clean local close: {connectionError}");
        await connectionLog.WaitForAsync("WebSocket connection closed", TestContext.Current.CancellationToken);
        Assert.Equal(expectedLogEntries, connectionLog.Messages);
    }

    [Fact]
    [Trait("Rule", "C-37")]
    public async Task TestConnectionHandlesDisconnectInitiatedByRemoteEnd()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        List<string> expectedLogEntries =
        [
            $"Opening WebSocket connection to ws://127.0.0.1:{server.Port}",
            "WebSocket connection opened",
            "Acknowledging Close frame received from server (client state: CloseReceived)",
            "Ending processing loop in state Closed",
            "Closing WebSocket connection",
            "Client state is Closed",
            "WebSocket connection closed"
        ];

        await using WebSocketConnection connection = new()
        {
            ShutdownTimeout = TimeSpan.FromSeconds(1),
        };
        // This test asserts on Debug or Trace messages, which the default minimum level excludes.
        connection.LogLevel = WebDriverBiDiLogLevel.Trace;
        LogRecorder connectionLog = new(connection.OnLogMessage);

        // This test has failed intermittently in CI with nothing but a timeout to go on, which cannot
        // distinguish a Close frame the server never sent (for instance, to a connection other than the
        // one the client is using) from one the client never read or whose receive faulted. The server
        // log records each connection and the byte count of each send, and the connection reports any
        // fault as an error, so both are read back in the failure message.
        Exception? connectionError = null;
        connection.OnConnectionError.AddObserver(e =>
        {
            connectionError = e.Exception;
            return Task.CompletedTask;
        });

        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        string registeredConnectionId = this.WaitForServerToRegisterConnection();

        // Gate on the receive loop's own final log rather than on OnRemoteDisconnected. The loop
        // raises that event from inside its try block and logs "Ending processing loop" afterwards in
        // its finally, so waiting on the event would let StopAsync log ahead of that entry.
        await server.DisconnectAsync(registeredConnectionId);
        try
        {
            await connectionLog.WaitForAsync(entry => entry.Message.StartsWith("Ending processing loop", StringComparison.Ordinal), TestContext.Current.CancellationToken);
        }
        catch (TimeoutException ex)
        {
            IReadOnlyList<string> serverLog = server.Log;
            string serverLogText = serverLog.Count == 0 ? "(none)" : string.Join(" | ", serverLog);
            Assert.Fail($"The server disconnected connection {registeredConnectionId} but the receive loop never ended. Connection error: {connectionError?.GetType().Name ?? "(none)"}: {connectionError?.Message ?? string.Empty}. {ex.Message}. Server log: {serverLogText}");
        }

        await connection.StopAsync(TestContext.Current.CancellationToken);

        await connectionLog.WaitForAsync("WebSocket connection closed", TestContext.Current.CancellationToken);
        Assert.Equal(expectedLogEntries, connectionLog.Messages);
    }

    [Fact]
    [Trait("Rule", "C-38")]
    public async Task TestConnectionHandlesHungRemoteEnd()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        List<string> expectedLogEntries =
        [
            $"Opening WebSocket connection to ws://127.0.0.1:{server.Port}",
            "WebSocket connection opened",
            "Closing WebSocket connection",
            "Ending processing loop in state Aborted",
            "Client state is Aborted",
            "WebSocket connection closed"
        ];

        await using WebSocketConnection connection = new();
        LogRecorder connectionLog = new(connection.OnLogMessage);

        IReadOnlyList<string> serverLog = server.Log;
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        string registeredConnectionId = this.WaitForServerToRegisterConnection();
        server.IgnoreCloseConnectionRequest(registeredConnectionId, true);
        await connection.StopAsync(TestContext.Current.CancellationToken);
        await connectionLog.WaitForAsync("WebSocket connection closed", TestContext.Current.CancellationToken);
        Assert.Equal(expectedLogEntries, connectionLog.Messages);
    }

    [Fact]
    [Trait("Rule", "C-31")]
    public async Task TestRemoteEndDroppingConnectionDuringLocalCloseIsNotReportedAsError()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        Exception? connectionError = null;
        await using WebSocketConnection connection = new()
        {
            ShutdownTimeout = TestTimeouts.SafetyBound,
        };
        connection.OnConnectionError.AddObserver(e => connectionError = e.Exception);

        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        this.WaitForServerToRegisterConnection();
        server.IgnoreCloseConnectionRequest(this.connectionId, true);

        // The stop waits for the receive loop, so an error would have been reported by the time it returns.
        await connection.StopAsync(TestContext.Current.CancellationToken);

        Assert.Null(connectionError);
    }

    [Fact]
    [Trait("Rule", "C-38")]
    public async Task TestStopCompletesWhenRemoteEndIgnoresTheCloseRequest()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        await using WebSocketConnection connection = new()
        {
            ShutdownTimeout = TimeSpan.FromSeconds(1),
        };
        connection.OnDataReceived.AddObserver(this.OnConnectionDataReceivedAsync);

        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        string registeredConnectionId = this.WaitForServerToRegisterConnection();
        ServerEventObserver<ServerDataReceivedEventArgs> observer = server.OnDataReceived.AddObserver(this.OnSocketDataReceived);

        await connection.SendDataAsync("Hello"u8.ToArray(), TestContext.Current.CancellationToken);
        string serverReceivedData = this.WaitForServerToReceiveData();
        observer.Unobserve();
        Assert.Equal("Hello", serverReceivedData);

        await server.SendWebSocketDataAsync(registeredConnectionId, "Acknowledged");
        byte[] receivedData = this.WaitForConnectionToReceiveData();
        server.IgnoreCloseConnectionRequest(registeredConnectionId, true);
        await connection.StopAsync(TestContext.Current.CancellationToken);
        Assert.Equal("Acknowledged"u8.ToArray(), receivedData);

        Assert.False(connection.IsActive);
    }

    [Fact]
    public async Task TestStopAfterDisposeDoesNothing()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        TestWebSocketConnection connection = new() { BypassStart = false, BypassStop = false };
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        await connection.DisposeAsync();
        LogRecorder logMessages = new(connection.OnLogMessage);

        // Disposal has already stopped the connection, so a stop after it neither throws nor raises the
        // "Closing" log message.
        await connection.StopAsync(TestContext.Current.CancellationToken);

        await logMessages.FlushAsync(connection.RaiseLogMessageEventAsync, TestContext.Current.CancellationToken);
        Assert.Empty(logMessages);
        Assert.False(connection.IsActive);
    }

    [Fact]
    public async Task TestStopWithZeroShutdownTimeoutWaitsForNeitherHandshakeNorReceiveLoop()
    {
        // A zero ShutdownTimeout means no wait at all, not an unbounded one. The clock is never advanced, so the stop
        // can return only if neither the close handshake nor the wait for the receive loop waits on it. The receive
        // loop ignores cancellation and nothing shows it the server's answer, so either wait would otherwise last for
        // good, and the wait for the loop is certain to give up and say so.
        await using Server server = this.CreateServer();
        await server.StartAsync();

        TaskCompletionSource<WebSocketReceiveResult> receiveLoopBlock = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource receiveHandlerEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new(timeProvider)
        {
            BypassStart = false,
            BypassStop = false,
            ShutdownTimeout = TimeSpan.Zero,
            ReceiveHandler = (buffer, cancellationToken, callCount) =>
            {
                receiveHandlerEntered.TrySetResult();
                return receiveLoopBlock.Task;
            },
        };

        LogRecorder connectionLog = new(connection.OnLogMessage);

        try
        {
            await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
            this.WaitForServerToRegisterConnection();
            await receiveHandlerEntered.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

            await connection.StopAsync(TestContext.Current.CancellationToken).WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
            await connectionLog.WaitForAsync("Timed out waiting for WebSocket connection receive loop to complete during shutdown; ReceiveDataAsync was given up", TestContext.Current.CancellationToken);
        }
        finally
        {
            // Release the receive loop so it can complete and not leak past the test.
            receiveLoopBlock.TrySetResult(new WebSocketReceiveResult(0, WebSocketMessageType.Close, true));
            await connection.DisposeAsync();
        }
    }

    [Fact]
    public async Task TestCanDisposeAsyncWithoutStarting()
    {
        WebSocketConnection connection = new();
        await connection.DisposeAsync();
    }

    [Fact]
    public async Task TestDoubleDisposeAsyncDoesNotThrow()
    {
        WebSocketConnection connection = new();
        await connection.DisposeAsync();
        await connection.DisposeAsync();
    }

    [Fact]
    public async Task TestDoubleDisposeAsyncAfterStartDoesNotThrow()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        WebSocketConnection connection = new();
        connection.OnDataReceived.AddObserver(this.OnConnectionDataReceivedAsync);
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        this.WaitForServerToRegisterConnection();
        await connection.DisposeAsync();
        await connection.DisposeAsync();
    }

    [Fact]
    public async Task TestIsDisposedPropertyIsSetAfterDispose()
    {
        TestWebSocketConnection connection = new();
        Assert.False(connection.Disposed);
        await connection.DisposeAsync();
        Assert.True(connection.Disposed);
    }

    [Fact]
    public async Task TestCanDisposeAsyncAfterStop()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        WebSocketConnection connection = new();
        connection.OnDataReceived.AddObserver(this.OnConnectionDataReceivedAsync);
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        this.WaitForServerToRegisterConnection();
        await connection.StopAsync(TestContext.Current.CancellationToken);
        await connection.DisposeAsync();
    }

    [Fact]
    public async Task TestCanDisposeAsyncWithoutStoping()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        WebSocketConnection connection = new();
        connection.OnDataReceived.AddObserver(this.OnConnectionDataReceivedAsync);
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        this.WaitForServerToRegisterConnection();
        await connection.DisposeAsync();
        Assert.False(connection.IsActive);
    }

    [Fact]
    public async Task TestDisposeLogsExceptionFromStop()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        TestWebSocketConnection connection = new();
        LogRecorder logs = new(connection.OnLogMessage);
        // TestWebSocketConnection bypasses the real connect by default, so there is no client
        // connection for the server to register and nothing to wait for here.
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        connection.ThrowOnStop = true;
        connection.BypassStop = false;
        await connection.DisposeAsync();
        await logs.WaitForAsync(log => log.Message.Contains("Unexpected exception closing the WebSocket connection")
                   && log.Message.Contains("Simulated stop failure")
                   && log.Level == WebDriverBiDiLogLevel.Warn
                   && log.ComponentName == Connection.LoggerComponentName, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestCanDisposeAsyncStartedConnectionAfterStop()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        WebSocketConnection connection = new();
        connection.OnDataReceived.AddObserver(this.OnConnectionDataReceivedAsync);
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        string registeredConnectionId = this.WaitForServerToRegisterConnection();
        this.serverDataReceivedObserver = server.OnDataReceived.AddObserver(this.OnSocketDataReceived);

        await connection.SendDataAsync("Hello world"u8.ToArray(), TestContext.Current.CancellationToken);
        this.WaitForServerToReceiveData();

        await connection.StopAsync(TestContext.Current.CancellationToken);
        await connection.DisposeAsync();
    }

    [Fact]
    [Trait("Rule", "C-30")]
    [Trait("Rule", "C-33")]
    public async Task TestConnectionRaisesOnRemoteDisconnectedWhenServerGracefullyCloses()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using WebSocketConnection connection = new()
        {
            ShutdownTimeout = TimeSpan.FromSeconds(1),
        };

        // This test has failed intermittently in CI with nothing but a timeout to go on, which cannot
        // distinguish a close frame that never arrived from one whose receive faulted. Both leave the
        // event unraised, and only the second reports an error, so the connection's own account of what
        // happened is collected here and read back in the failure message.
        Exception? connectionError = null;
        connection.LogLevel = WebDriverBiDiLogLevel.Trace;
        LogRecorder connectionLog = new(connection.OnLogMessage);
        connection.OnConnectionError.AddObserver(e =>
        {
            connectionError = e.Exception;
            return Task.CompletedTask;
        });

        ConnectionDisconnectedEventArgs? receivedEventArgs = null;
        connection.OnRemoteDisconnected.AddObserver(e =>
        {
            receivedEventArgs = e with { };
            taskCompletionSource.TrySetResult();
            return Task.CompletedTask;
        });

        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        string registeredConnectionId = this.WaitForServerToRegisterConnection();
        this.clientDisconnectedObserver = server.OnClientDisconnected.AddObserver(_ => { });

        await server.DisconnectAsync(registeredConnectionId);

        try
        {
            await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        }
        catch (TimeoutException)
        {
            string log;
            log = connectionLog.Messages.Count == 0 ? "(none)" : string.Join(" | ", connectionLog.Messages);

            Assert.Fail(
                $"The server closed the connection but OnRemoteDisconnected was never raised. Connection error: {connectionError?.GetType().Name ?? "(none)"}: {connectionError?.Message ?? string.Empty}. Connection log: {log}");
        }

        Assert.NotNull(receivedEventArgs);
        await connection.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestConnectionRaisesOnRemoteDisconnectedWhenCloseAcknowledgementLeavesSocketOpen()
    {
        // The remote end sends a Close frame while the socket itself has not seen one, so acknowledging it
        // leaves the socket in CloseSent rather than Closed. The remote end has gracefully closed all the
        // same, and a loop that waited for Closed would go on receiving on a connection the remote end has
        // already finished with, never reporting the disconnection at all.
        await using Server server = this.CreateServer();
        await server.StartAsync();

        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ConnectionDisconnectedEventArgs? receivedEventArgs = null;
        TestWebSocketConnection connection = new()
        {
            BypassStart = false,
            BypassStop = false,
            ShutdownTimeout = TimeSpan.FromSeconds(1),
            ReceiveHandler = async (buffer, cancellationToken, callCount) =>
            {
                if (callCount == 1)
                {
                    return new WebSocketReceiveResult(0, WebSocketMessageType.Close, true);
                }

                // Reached only if the Close frame failed to end the loop, in which case the wait below
                // fails rather than hanging on a handler that never returns.
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                throw new OperationCanceledException(cancellationToken);
            },
        };
        connection.OnRemoteDisconnected.AddObserver(e =>
        {
            receivedEventArgs = e with { };
            taskCompletionSource.TrySetResult();
            return Task.CompletedTask;
        });

        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        this.WaitForServerToRegisterConnection();

        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.NotNull(receivedEventArgs);
        await connection.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    [Trait("Rule", "C-31")]
    public async Task TestConnectionDoesNotRaiseOnRemoteDisconnectedWhenLocallyClosed()
    {
        // A local close is completed by the server answering the close handshake, which ends the receive
        // loop exactly as a server-initiated close does. The event must still not be raised: the remote end
        // did not disconnect us.
        await using Server server = this.CreateServer();
        await server.StartAsync();

        int remoteDisconnectedCount = 0;
        await using WebSocketConnection connection = new()
        {
            ShutdownTimeout = TimeSpan.FromSeconds(5),
        };
        connection.OnRemoteDisconnected.AddObserver(e =>
        {
            Interlocked.Increment(ref remoteDisconnectedCount);
            return Task.CompletedTask;
        });

        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        this.WaitForServerToRegisterConnection();

        // StopAsync waits for the receive loop to finish, so by the time it returns the loop has passed
        // its graceful-exit check and would already have raised the event if it were going to.
        await connection.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(0, Interlocked.CompareExchange(ref remoteDisconnectedCount, 0, 0));
    }

    [Fact]
    [Trait("Rule", "C-31")]
    [Trait("Rule", "C-37")]
    public async Task TestLocalCloseAnsweredWhileSocketIsCloseSentIsNeitherAcknowledgedNorReportedAsRemoteDisconnect()
    {
        // This end has already sent its Close frame, so the socket is CloseSent, when the loop receives the
        // remote end's Close frame. The frame must not be acknowledged: a Close frame has already gone out, and
        // a socket in CloseSent refuses a second one, which would end the loop with a connection error instead
        // of a clean close. And because the close was started here, its completion is not a remote disconnect.
        //
        // The order is fixed rather than raced. The connection records that this end is closing before the
        // handshake begins, and the handshake sends the Close frame on the real socket, which leaves the socket
        // CloseSent: nothing reads the real socket, so the remote end's answer is never seen by it. Only once the
        // frame has gone out is the receive loop handed a Close result. The clock is never advanced, so the
        // handshake's wait for the loop can end only because the loop ends, never on its timeout.
        await using Server server = this.CreateServer();
        await server.StartAsync();

        TaskCompletionSource closeFrameSent = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource closeFrameReleased = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int remoteDisconnectedCount = 0;
        Exception? connectionError = null;
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new(timeProvider)
        {
            BypassStart = false,
            BypassStop = false,
            LogLevel = WebDriverBiDiLogLevel.Debug,
            CloseFrameSentSignal = closeFrameSent,
            ReceiveHandler = async (buffer, cancellationToken, callCount) =>
            {
                if (callCount == 1)
                {
                    await closeFrameReleased.Task.WaitAsync(cancellationToken);
                    return new WebSocketReceiveResult(0, WebSocketMessageType.Close, true);
                }

                // Reached only if the Close frame failed to end the loop; the stop's cancellation then ends it.
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                throw new OperationCanceledException(cancellationToken);
            },
        };
        connection.OnRemoteDisconnected.AddObserver(e =>
        {
            Interlocked.Increment(ref remoteDisconnectedCount);
        });
        connection.OnConnectionError.AddObserver(e =>
        {
            connectionError = e.Exception;
        });
        LogRecorder logs = new(connection.OnLogMessage);

        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        Task stopTask = connection.StopAsync(TestContext.Current.CancellationToken);
        await closeFrameSent.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        WebSocketState stateWhenCloseFrameDelivered;
        lock (connection.CreatedClientWebSockets)
        {
            stateWhenCloseFrameDelivered = connection.CreatedClientWebSockets[^1].State;
        }

        closeFrameReleased.TrySetResult();
        await stopTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // The precondition the test depends on: the Close result reached the loop while the socket was CloseSent.
        Assert.Equal(WebSocketState.CloseSent, stateWhenCloseFrameDelivered);
        Assert.True(connection.ReceiveLoopTask?.IsCompleted, "The receive loop did not end before the stop returned.");

        Assert.Null(connectionError);
        Assert.Equal(0, Interlocked.CompareExchange(ref remoteDisconnectedCount, 0, 0));
        await logs.WaitForAsync("Ending processing loop in state CloseSent", TestContext.Current.CancellationToken);
        Assert.DoesNotContain(logs, log => log.Message.StartsWith("Acknowledging Close frame", StringComparison.Ordinal));

        await connection.DisposeAsync();
    }

    [Fact]
    public async Task TestReceiveCanceledWithoutAStopRaisesErrorEvent()
    {
        // The socket cancels a pending receive when it aborts itself, as it does when a keep-alive goes unanswered.
        // No stop asked for that, so the connection has been lost and must say so.
        await using Server server = this.CreateServer();
        await server.StartAsync();

        OperationCanceledException cancellation = new("Simulated unrequested cancellation");
        TaskCompletionSource<Exception> errorRaised = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using TestWebSocketConnection connection = new()
        {
            BypassStart = false,
            BypassStop = false,
            ReceiveHandler = (buffer, cancellationToken, callCount) => throw cancellation,
        };
        connection.OnConnectionError.AddObserver(e =>
        {
            errorRaised.TrySetResult(e.Exception);
        });

        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);

        Assert.Same(cancellation, await errorRaised.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));
        Assert.False(connection.IsActive);
    }

    [Fact]
    [Trait("Rule", "C-31")]
    public async Task TestReceiveCanceledDuringLocalCloseIsNotReportedAsConnectionError()
    {
        // The close handshake runs before the stop cancels the session, so a receive canceled while this end waits
        // for the remote end's answer is part of the stop even though the session's token is not yet canceled.
        await using Server server = this.CreateServer();
        await server.StartAsync();

        TaskCompletionSource closeFrameSent = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool? isSessionCanceledWhenReceiveEnds = null;
        Exception? connectionError = null;

        // The handshake timeout is on a clock that never advances, so only the end of the loop lets the stop go on.
        await using TestWebSocketConnection connection = new(new TestTimeProvider())
        {
            BypassStart = false,
            BypassStop = false,
            CloseFrameSentSignal = closeFrameSent,
            ReceiveHandler = async (buffer, cancellationToken, callCount) =>
            {
                await closeFrameSent.Task;
                isSessionCanceledWhenReceiveEnds = cancellationToken.IsCancellationRequested;
                throw new OperationCanceledException("Simulated unrequested cancellation");
            },
        };
        connection.OnConnectionError.AddObserver(e =>
        {
            connectionError = e.Exception;
        });

        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        await connection.StopAsync(TestContext.Current.CancellationToken).WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.False(isSessionCanceledWhenReceiveEnds);
        Assert.Null(connectionError);
    }

    [Fact]
    [Trait("Rule", "C-37")]
    public async Task TestLocalCloseAnsweredBeforeCloseFrameSendReturnsIsNotAcknowledged()
    {
        // The socket records that it has sent a Close frame only once the send has returned. If the thread
        // sending this end's Close frame is preempted after the bytes have left, the remote end's answer is read
        // while the socket still reports CloseReceived, which is also what it reports when the remote end starts
        // a close. The receive loop must not take that state for a remote close and acknowledge it: that sends a
        // second Close frame concurrently with the first, and when the first completes the handshake and
        // disposes the socket's stream, the second fails and a clean local close is reported as a connection
        // error. This failed intermittently in CI before the loop stopped deciding by the socket's state.
        //
        // The order is fixed rather than raced. The write of this end's Close frame is held after its bytes have
        // left, so the real remote end answers while the real socket has not yet recorded the send. The write is
        // released only once the receive loop has decided what to do with the answer, which it announces with a
        // log message either way, so the decision is always made against CloseReceived. Keep-alive is disabled
        // so that the held write can only be the Close frame.
        await using Server server = this.CreateServer();
        await server.StartAsync();

        HeldWriteStream? transportStream = null;
        WebSocketState? stateWhenAnswerDelivered = null;
        int remoteDisconnectedCount = 0;
        Exception? connectionError = null;
        List<ClientWebSocket> sockets = [];
        TestWebSocketConnection connection = new()
        {
            BypassStart = false,
            BypassStop = false,
            LogLevel = WebDriverBiDiLogLevel.Debug,
            ConfigureClientWebSocket = socket =>
            {
                socket.Options.KeepAliveInterval = Timeout.InfiniteTimeSpan;
                sockets.Add(socket);
            },
            NetworkStreamWrapper = stream => transportStream = new HeldWriteStream(stream),
            ReceiveCompletedObserver = result =>
            {
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    stateWhenAnswerDelivered = sockets[^1].State;
                }
            },
        };
        connection.OnRemoteDisconnected.AddObserver(e => Interlocked.Increment(ref remoteDisconnectedCount));
        connection.OnConnectionError.AddObserver(e => connectionError = e.Exception);
        LogRecorder logs = new(connection.OnLogMessage);
        connection.OnLogMessage.AddObserver(e =>
        {
            if (e.Message.StartsWith("Close frame received from server responding to close initiated by this end", StringComparison.Ordinal) || e.Message.StartsWith("Acknowledging Close frame", StringComparison.Ordinal))
            {
                transportStream!.ReleaseHeldWrite();
            }
        });
        connection.OnDataReceived.AddObserver(this.OnConnectionDataReceivedAsync);

        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        this.WaitForServerToRegisterConnection();
        Assert.NotNull(transportStream);
        transportStream.HoldNextWrite();
        await connection.StopAsync(TestContext.Current.CancellationToken).WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // The precondition the test depends on: the answer reached the loop before the socket recorded the send.
        Assert.True(transportStream.HeldWriteSent.IsCompleted, "The Close frame write was never held.");
        Assert.Equal(WebSocketState.CloseReceived, stateWhenAnswerDelivered);

        Assert.True(connectionError is null, $"The connection reported an error during a clean local close: {connectionError}");
        Assert.Equal(0, Interlocked.CompareExchange(ref remoteDisconnectedCount, 0, 0));

        // The loop ends only once the send has been recorded, so it ends Closed exactly as it does when the
        // send returns before the answer arrives.
        await logs.WaitForAsync("Ending processing loop in state Closed", TestContext.Current.CancellationToken);
        await logs.WaitForAsync("Client state is Closed", TestContext.Current.CancellationToken);
        Assert.DoesNotContain(logs, log => log.Message.StartsWith("Acknowledging Close frame", StringComparison.Ordinal));

        await connection.DisposeAsync();
    }

    [Fact]
    public async Task TestRemoteCloseDuringBlockedSendIsReportedWhenItCannotBeAcknowledged()
    {
        // A send the remote end is not reading holds the socket, so the answer to the remote end's Close frame
        // cannot be sent. Holding the write stands in for the full network buffer.
        await using Server server = this.CreateServer();
        await server.StartAsync();

        HeldWriteStream? transportStream = null;
        TaskCompletionSource remoteDisconnected = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new(timeProvider)
        {
            BypassStart = false,
            BypassStop = false,
            ConfigureClientWebSocket = socket => socket.Options.KeepAliveInterval = Timeout.InfiniteTimeSpan,
            NetworkStreamWrapper = stream => transportStream = new HeldWriteStream(stream),
            BypassDataSend = false,
        };
        connection.OnRemoteDisconnected.AddObserver(e => remoteDisconnected.TrySetResult());
        LogRecorder warnings = new(connection.OnLogMessage, e => e.Level == WebDriverBiDiLogLevel.Warn);

        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        string registeredConnectionId = this.WaitForServerToRegisterConnection();
        Assert.NotNull(transportStream);
        transportStream.HoldNextWrite();
        Task sendTask = connection.SendDataAsync("unread"u8.ToArray(), TestContext.Current.CancellationToken);
        await transportStream.HeldWriteSent.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        await server.DisconnectAsync(registeredConnectionId);
        await timeProvider.AdvanceUntilCompletedAsync(remoteDisconnected.Task, connection.ShutdownTimeout, TestContext.Current.CancellationToken);

        Assert.False(connection.IsActive);
        await warnings.FlushAsync(connection.RaiseLogMessageEventAsync, TestContext.Current.CancellationToken);
        Assert.StartsWith("Could not acknowledge the Close frame", Assert.Single(warnings).Message, StringComparison.Ordinal);

        transportStream.ReleaseHeldWrite();
        await Record.ExceptionAsync(async () => await sendTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));
        await connection.DisposeAsync();
    }

    [Fact]
    public async Task TestStopCompletesWhenTheCloseFrameCannotBeSent()
    {
        // The Close frame fails to send when the remote end has gone before the receive loop has noticed. The close
        // is best-effort: the stop logs the failure and completes, rather than throwing the socket's exception.
        await using Server server = this.CreateServer();
        await server.StartAsync();
        TaskCompletionSource clientDisconnected = new(TaskCreationOptions.RunContinuationsAsynchronously);
        server.OnClientDisconnected.AddObserver(_ => clientDisconnected.TrySetResult());

        TestWebSocketConnection connection = new()
        {
            BypassStart = false,
            BypassStop = false,
            BypassDataSend = false,
            CloseFrameFailure = new WebSocketException("Simulated close frame failure"),

            // Ends when the stop cancels it, without a read of the socket whose cancellation would close it.
            ReceiveHandler = async (buffer, cancellationToken, callCount) =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                return new(0, WebSocketMessageType.Text, true);
            },
        };
        LogRecorder warnings = new(connection.OnLogMessage, e => e.Level == WebDriverBiDiLogLevel.Warn);

        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        this.WaitForServerToRegisterConnection();
        await connection.StopAsync(TestContext.Current.CancellationToken);

        Assert.False(connection.IsActive);
        await warnings.WaitForAsync(warning => warning.Message.StartsWith("Could not send the Close frame", StringComparison.Ordinal) && warning.Message.Contains("Simulated close frame failure"), TestContext.Current.CancellationToken);

        // The socket is closed by the stop itself, rather than left open until the connection is disposed.
        await clientDisconnected.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        await connection.DisposeAsync();
    }

    [Fact]
    [Trait("Rule", "C-25")]
    public async Task TestStopClosesTheSocketWhenSendingTheCloseFrameIsCanceled()
    {
        // The Close frame can be stuck behind a send the remote end is not reading, until the time limit cancels it.
        await using Server server = this.CreateServer();
        await server.StartAsync();
        TaskCompletionSource clientDisconnected = new(TaskCreationOptions.RunContinuationsAsynchronously);
        server.OnClientDisconnected.AddObserver(_ => clientDisconnected.TrySetResult());
        TestWebSocketConnection connection = new()
        {
            BypassStart = false,
            BypassStop = false,
            BypassDataSend = false,
            CloseFrameFailure = new OperationCanceledException("Simulated cancellation"),
            ReceiveHandler = async (buffer, cancellationToken, callCount) =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                return new(0, WebSocketMessageType.Text, true);
            },
        };
        LogRecorder warnings = new(connection.OnLogMessage, e => e.Level == WebDriverBiDiLogLevel.Warn);
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        this.WaitForServerToRegisterConnection();

        await connection.StopAsync(TestContext.Current.CancellationToken);

        await clientDisconnected.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        await warnings.FlushAsync(connection.RaiseLogMessageEventAsync, TestContext.Current.CancellationToken);
        Assert.Empty(warnings.Messages);
    }

    [Fact]
    [Trait("Rule", "C-37")]
    public async Task TestStopWhileReceiveLoopIsAnsweringRemoteCloseSendsNoSecondCloseFrame()
    {
        // The closes of the two ends can cross: the receive loop has read the remote end's Close frame and is
        // about to answer it when a stop finds the socket still Open. Whichever claims the close first sends this
        // end's one Close frame. Here the loop has, so the stop must not begin a handshake of its own, which the
        // socket would refuse once the loop's answer had gone out, failing the stop with a WebSocketException.
        // Nor may the stop cancel the connection while the loop is still answering, which would abort the answer
        // and leave the remote end with an abnormal closure: it waits for the loop to finish first.
        //
        // The order is fixed rather than raced. The loop is handed a Close result while the real socket is Open,
        // and is held in the write of its answer, after it has claimed the close and before the socket records
        // that it sent anything. The stop runs while it is held there, and the loop is let go only once the stop
        // has found the close claimed and is about to wait for the loop.
        await using Server server = this.CreateServer();
        await server.StartAsync();

        TaskCompletionSource closeFrameSent = new(TaskCreationOptions.RunContinuationsAsynchronously);
        HeldWriteStream? transportStream = null;
        Exception? connectionError = null;
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new(timeProvider)
        {
            BypassStart = false,
            BypassStop = false,
            LogLevel = WebDriverBiDiLogLevel.Debug,
            CloseFrameSentSignal = closeFrameSent,
            ConfigureClientWebSocket = socket => socket.Options.KeepAliveInterval = Timeout.InfiniteTimeSpan,
            NetworkStreamWrapper = stream => transportStream = new HeldWriteStream(stream),
            ReceiveHandler = async (buffer, cancellationToken, callCount) =>
            {
                if (callCount == 1)
                {
                    transportStream!.HoldNextWrite();
                    return new WebSocketReceiveResult(0, WebSocketMessageType.Close, true);
                }

                // Reached only if the Close frame failed to end the loop; the stop's cancellation then ends it.
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                throw new OperationCanceledException(cancellationToken);
            },
        };
        connection.OnConnectionError.AddObserver(e => connectionError = e.Exception);
        LogRecorder logs = new(connection.OnLogMessage);

        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        Assert.NotNull(transportStream);
        await transportStream.HeldWriteSent.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        bool? isLoopEndedWhenCanceled = null;
        using CancellationTokenRegistration markCancellation = connection.ObservedConnectionCancellationToken.Register(() => isLoopEndedWhenCanceled = connection.ReceiveLoopTask?.IsCompleted);
        Task stopTask = connection.StopAsync(TestContext.Current.CancellationToken);

        // The stop has found the socket Open and the close claimed by the loop, and is about to wait for it.
        await logs.WaitForAsync("Client state is Open", TestContext.Current.CancellationToken);
        transportStream.ReleaseHeldWrite();
        await stopTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.False(closeFrameSent.Task.IsCompleted, "The stop began a close handshake although the receive loop had claimed the close.");
        Assert.True(connectionError is null, $"The connection reported an error: {connectionError}");
        Assert.True(isLoopEndedWhenCanceled, "The stop canceled the connection before the receive loop had finished answering the remote end's Close frame.");

        await connection.DisposeAsync();
    }
}
