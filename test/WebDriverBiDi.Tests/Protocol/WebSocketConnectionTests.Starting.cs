namespace WebDriverBiDi.Protocol;

using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using PinchHitter;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests of connecting to a remote end.
/// </summary>
public partial class WebSocketConnectionTests
{
    [Fact]
    public async Task TestConnectionFailure()
    {
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new(timeProvider)
        {
            BypassStart = false,
            StartupTimeout = TimeSpan.FromMilliseconds(50),
            ConnectWebSocketOverride = (uri, token) => Task.FromException(new WebSocketException("Simulated refusal")),
        };

        // The refusal is simulated, and the pause after it elapses the startup budget on the virtual clock.
        Task startTask = connection.StartAsync("ws://127.0.0.1:1", TestContext.Current.CancellationToken);
        await timeProvider.AdvanceUntilCompletedAsync(startTask, connection.StartupTimeout + TimeSpan.FromMilliseconds(1), TestContext.Current.CancellationToken);
        Assert.Contains($"{0.05} seconds", (await Assert.ThrowsAnyAsync<WebDriverBiDiTimeoutException>(async () => await startTask)).Message);
    }

    [Fact]
    [Trait("Rule", "C-8")]
    [Trait("Rule", "C-56")]
    public async Task TestConnectionStartupTimeoutBoundsHangingConnectAttempt()
    {
        // ClientWebSocket has no connect timeout of its own. A remote end that accepts the TCP
        // connection but never completes the handshake (or a black-holed host) must not hold
        // StartAsync open past StartupTimeout, so each attempt is bounded by the remaining budget.
        TimeSpan startupTimeout = TimeSpan.FromMilliseconds(200);
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new(timeProvider)
        {
            BypassStart = false,
            StartupTimeout = startupTimeout,
            ConnectWebSocketOverride = (uri, token) => Task.Delay(Timeout.InfiniteTimeSpan, token),
        };

        // The attempt can only end because its deadline, armed against the virtual clock, elapsed:
        // no real time passes, and an attempt that was not bounded would hang here until the
        // guard inside AdvanceUntilCompletedAsync fired.
        Task startTask = connection.StartAsync("ws://127.0.0.1:1", TestContext.Current.CancellationToken);
        await timeProvider.AdvanceUntilCompletedAsync(startTask, startupTimeout + TimeSpan.FromMilliseconds(1), TestContext.Current.CancellationToken);
        WebDriverBiDiTimeoutException exception = await Assert.ThrowsAnyAsync<WebDriverBiDiTimeoutException>(async () => await startTask);

        Assert.Contains($"{0.2} seconds", exception.Message);
        Assert.Null(exception.InnerException);
        Assert.False(connection.IsActive);

        // A connect that failed leaves nothing behind. StartAsync publishes the connection string
        // before the connect, so that the connect can name the remote end it is reaching for, and
        // takes it back when the attempt does not succeed; a connection that never connected must not
        // report itself as connected to anything.
        Assert.Equal(string.Empty, connection.ConnectionString);
    }

    [Fact]
    [Trait("Rule", "C-8")]
    public async Task TestConnectionStartupTimeoutReportsEarlierFailureWhenLastAttemptHangs()
    {
        // The last attempt never failed, so the failure reported is the earlier refusal.
        int attemptCount = 0;
        TaskCompletionSource secondAttemptStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        WebSocketException refusal = new("Simulated refusal");
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new(timeProvider)
        {
            BypassStart = false,
            StartupTimeout = TimeSpan.FromSeconds(2),
            ConnectWebSocketOverride = (uri, token) =>
            {
                if (Interlocked.Increment(ref attemptCount) == 1)
                {
                    return Task.FromException(refusal);
                }

                secondAttemptStarted.TrySetResult();
                return Task.Delay(Timeout.InfiniteTimeSpan, token);
            },
        };

        Task startTask = connection.StartAsync("ws://127.0.0.1:1", TestContext.Current.CancellationToken);

        // The first timer is the startup budget and the second is the pause after the refusal. The second attempt then hangs
        // for the rest of the budget.
        await timeProvider.WaitForTimerCreatedAsync(1).WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        timeProvider.Advance(TimeSpan.FromMilliseconds(500));
        await secondAttemptStarted.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        timeProvider.Advance(TimeSpan.FromMilliseconds(1500));
        WebDriverBiDiTimeoutException exception = await Assert.ThrowsAnyAsync<WebDriverBiDiTimeoutException>(async () => await startTask);

        Assert.Equal(2, attemptCount);
        Assert.Same(refusal, exception.InnerException);
        Assert.EndsWith("the last attempt failed: Simulated refusal", exception.Message);
    }

    [Fact]
    [Trait("Rule", "C-8")]
    public async Task TestConnectionSkipsRetryPauseWhenFailedAttemptConsumesStartupBudget()
    {
        // The pause between connection attempts is charged against StartupTimeout rather than
        // added to it. When an attempt fails only after the whole budget has been spent, there is
        // nothing left to charge the pause to, so StartAsync must give up immediately instead of
        // sleeping for the retry interval first.
        TimeSpan startupTimeout = TimeSpan.FromMilliseconds(100);
        TimeSpan attemptDuration = TimeSpan.FromMilliseconds(150);
        int attemptCount = 0;
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new(timeProvider)
        {
            BypassStart = false,
            StartupTimeout = startupTimeout,
            ConnectWebSocketOverride = (uri, token) =>
            {
                Interlocked.Increment(ref attemptCount);

                // The attempt spends more than the whole budget on the virtual clock and deliberately
                // ignores its own cancellation token (which that advance fires), so it outlives the
                // startup budget and then fails the way a remote end that is not listening does,
                // rather than being canceled by its deadline.
                timeProvider.Advance(attemptDuration);
                return Task.FromException(new WebSocketException("Simulated connection failure after the startup budget elapsed"));
            },
        };

        WebDriverBiDiTimeoutException exception = await Assert.ThrowsAnyAsync<WebDriverBiDiTimeoutException>(
            async () => await connection.StartAsync("ws://127.0.0.1:1", TestContext.Current.CancellationToken).WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));

        Assert.Contains($"{0.1} seconds", exception.Message);
        Assert.Contains("the last attempt failed: Simulated connection failure after the startup budget elapsed", exception.Message);
        Assert.IsType<WebSocketException>(exception.InnerException);
        Assert.Equal(1, attemptCount);

        // The clock has not moved since the attempt ended, so the start cannot have waited for a pause to elapse.
        Assert.False(connection.IsActive);
    }

    [Fact]
    [Trait("Rule", "C-56")]
    public async Task TestConnectionWithZeroStartupTimeoutTimesOutBeforeAttemptingToConnect()
    {
        // A zero startup budget leaves no time for even a first attempt.
        int attemptCount = 0;
        await using TestWebSocketConnection connection = new()
        {
            BypassStart = false,
            StartupTimeout = TimeSpan.Zero,
            ConnectWebSocketOverride = (uri, token) =>
            {
                Interlocked.Increment(ref attemptCount);
                return Task.CompletedTask;
            },
        };

        WebDriverBiDiTimeoutException exception = await Assert.ThrowsAnyAsync<WebDriverBiDiTimeoutException>(
            async () => await connection.StartAsync("ws://127.0.0.1:1", TestContext.Current.CancellationToken));

        Assert.Contains("within 0 seconds", exception.Message);
        Assert.Null(exception.InnerException);
        Assert.Equal(0, attemptCount);
        Assert.False(connection.IsActive);
    }

    [Fact]
    public async Task TestConnectionCallerCancellationDuringHangingConnectAttemptPropagates()
    {
        // Cancellation requested by the caller while a connect attempt is in flight must
        // surface as OperationCanceledException, not be misreported as a startup timeout.
        using CancellationTokenSource cancellationTokenSource = new();
        TaskCompletionSource connectStartedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new()
        {
            BypassStart = false,
            StartupTimeout = TimeSpan.FromSeconds(30),
            ConnectWebSocketOverride = (uri, token) =>
            {
                connectStartedTaskCompletionSource.TrySetResult();
                return Task.Delay(Timeout.InfiniteTimeSpan, token);
            },
        };

        Task startTask = connection.StartAsync("ws://127.0.0.1:1", cancellationTokenSource.Token);
        await connectStartedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        cancellationTokenSource.Cancel();

        OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await startTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));
        Assert.Equal(cancellationTokenSource.Token, exception.CancellationToken);
    }

    [Fact]
    public async Task TestConnectionStopDuringHangingConnectAttemptPropagatesCancellation()
    {
        // Stopping the connection while a connect attempt is in flight cancels the
        // connection token; that cancellation must propagate rather than being treated
        // as a startup timeout.
        TaskCompletionSource connectStartedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new()
        {
            BypassStart = false,
            BypassStop = false,
            StartupTimeout = TimeSpan.FromSeconds(30),
            ConnectWebSocketOverride = (uri, token) =>
            {
                connectStartedTaskCompletionSource.TrySetResult();
                return Task.Delay(Timeout.InfiniteTimeSpan, token);
            },
        };

        Task startTask = connection.StartAsync("ws://127.0.0.1:1", TestContext.Current.CancellationToken);
        await connectStartedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        await connection.StopAsync(TestContext.Current.CancellationToken);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await startTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TestIsActiveIsFalseWhileConnectionIsBeingEstablished()
    {
        // A ClientWebSocket reports itself Connecting from the moment its connect begins until the remote end
        // answers the upgrade request. A connection in that state cannot yet carry a session, so it must not
        // report itself active. The processor holds the upgrade request unanswered, so once the server has
        // received it the connect is known to be in flight, and the connection can be observed in that state
        // for as long as the test needs without depending on timing.
        HeldHttpRequestProcessor processor = new();
        await using Server server = new(0, processor);
        await server.StartAsync();

        // The startup budget is deliberately far longer than the test: the attempt must end because the test
        // cancels it, not because the budget ran out.
        await using WebSocketConnection connection = new()
        {
            StartupTimeout = TimeSpan.FromMinutes(5),
        };
        using CancellationTokenSource startCancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        Task startTask = connection.StartAsync($"ws://127.0.0.1:{server.Port}", startCancellationTokenSource.Token);

        bool isActiveWhileConnecting;
        try
        {
            await processor.RequestReceived.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
            isActiveWhileConnecting = connection.IsActive;
        }
        finally
        {
            // Cancel the connect before answering the held request, so the attempt ends by cancellation
            // whichever of the two the client observes first; then release the request so the server can
            // shut down.
            startCancellationTokenSource.Cancel();
            processor.Release();
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await startTask);
        Assert.False(isActiveWhileConnecting);
        Assert.False(connection.IsActive);
    }

    [Fact]
    [Trait("Rule", "C-7")]
    [Trait("Rule", "C-34")]
    public async Task TestStartAsyncReportsAnUnusableConnectionStringAsAnArgumentExceptionNamingTheCallersParameter()
    {
        // A connection string this connection could never open is a different kind of failure from a
        // connect that did not succeed, and the exception type is what carries that distinction to the
        // caller: an ArgumentException means the value must be corrected before starting is worth
        // attempting again. The name it carries is the parameter of Connection.StartAsync, which is the
        // argument the caller actually passed, and not the name the transport's own hook gives it.
        await using WebSocketConnection connection = new();

        ArgumentException notAbsolute = await Assert.ThrowsAnyAsync<ArgumentException>(async () => await connection.StartAsync("not-a-valid-url", TestContext.Current.CancellationToken));
        Assert.Contains("not a valid absolute URI", notAbsolute.Message);
        Assert.Equal("connectionString", notAbsolute.ParamName);

        ArgumentException wrongScheme = await Assert.ThrowsAnyAsync<ArgumentException>(async () => await connection.StartAsync("http://localhost:9222", TestContext.Current.CancellationToken));
        Assert.Contains("must be 'ws' or 'wss'", wrongScheme.Message);
        Assert.Equal("connectionString", wrongScheme.ParamName);

        // The rejection is complete: nothing about the connection was changed by the attempt, so it is
        // still startable.
        Assert.False(connection.IsActive);
        Assert.Equal(string.Empty, connection.ConnectionString);
    }

    [Fact]
    public async Task TestStartAfterStopAbandonedTheReceiveLoopIsRefusedAtOnce()
    {
        // A connection serves one session, so the refusal must not depend on, or wait for, a receive
        // loop that the stop had to abandon.
        TaskCompletionSource<WebSocketReceiveResult> receiveBlockSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource receiveBlockEnteredSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new(timeProvider)
        {
            BypassStart = false,
            BypassStop = false,
            ShutdownTimeout = TimeSpan.FromSeconds(10),

            // Stand in for a remote end that accepts the connection, so that no real socket is needed.
            ConnectWebSocketOverride = (uri, cancellationToken) => Task.CompletedTask,

            // A read that ignores its cancellation token, which is what leaves a loop to be abandoned.
            ReceiveHandler = (buffer, cancellationToken, callCount) =>
            {
                receiveBlockEnteredSignal.TrySetResult();
                return receiveBlockSignal.Task;
            },
        };

        await connection.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        await receiveBlockEnteredSignal.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // StopAsync gives up on the blocked read at its shutdown timeout and abandons the loop; the
        // timeout is elapsed on the virtual clock as soon as the stop arms it.
        Task stopTask = connection.StopAsync(TestContext.Current.CancellationToken);
        await timeProvider.AdvanceUntilCompletedAsync(stopTask, connection.ShutdownTimeout + TimeSpan.FromMilliseconds(1), TestContext.Current.CancellationToken);
        await stopTask;

        Task refusedStartTask = connection.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        Assert.True(refusedStartTask.IsCompleted, "StartAsync waited for the abandoned receive loop");
        WebDriverBiDiConnectionException exception = await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(() => refusedStartTask);
        Assert.Contains("has already been closed; a connection serves one session", exception.Message);

        receiveBlockSignal.SetResult(new WebSocketReceiveResult(0, WebSocketMessageType.Close, true));
    }

    [Fact]
    [Trait("Rule", "C-1")]
    public async Task TestConnectionCannotBeStartedAfterStoppingWithoutStarting()
    {
        // A stop closes the connection for good, whether or not it was ever started.
        await using WebSocketConnection connection = new();
        await connection.StopAsync(TestContext.Current.CancellationToken);

        WebDriverBiDiConnectionException exception = await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(() => connection.StartAsync("ws://127.0.0.1:1", TestContext.Current.CancellationToken));
        Assert.Contains("has already been closed; a connection serves one session", exception.Message);
    }

    [Fact]
    public async Task TestConnectionCanBeStartedAfterFailedConnectionAttempt()
    {
        // A start that fails leaves the connection New, and able to be started.
        //
        // The failed attempt runs on a virtual clock. Time is advanced only once the connection has armed
        // its pause before retrying, which it does only after the refused connect has failed, so the attempt
        // always takes the retry path instead of racing its own deadline, and no real time is spent waiting.
        int attemptCount = 0;
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new(timeProvider)
        {
            StartupTimeout = TimeSpan.FromMilliseconds(200),
            ShutdownTimeout = TimeSpan.FromSeconds(1),
            BypassStart = false,
            BypassStop = false,
            BypassDataSend = false,
            ConnectWebSocketOverride = (uri, token) =>
            {
                Interlocked.Increment(ref attemptCount);
                return Task.FromException(new WebSocketException("Simulated refusal"));
            },
        };
        connection.OnDataReceived.AddObserver(this.OnConnectionDataReceivedAsync);

        Task failedStart = connection.StartAsync("ws://127.0.0.1:1", TestContext.Current.CancellationToken);

        // The first timer is the startup budget and the second is the pause before the next attempt.
        await timeProvider.WaitForTimerCreatedAsync(1).WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.False(failedStart.IsCompleted);
        timeProvider.Advance(connection.StartupTimeout);

        _ = await Assert.ThrowsAnyAsync<WebDriverBiDiTimeoutException>(async () => await failedStart);
        Assert.Equal(1, attemptCount);
        connection.ConnectWebSocketOverride = null;

        await using Server server = this.CreateServer();
        await server.StartAsync();

        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        string registeredConnectionId = this.WaitForServerToRegisterConnection();
        ServerEventObserver<ServerDataReceivedEventArgs> observer = server.OnDataReceived.AddObserver(this.OnSocketDataReceived);

        await connection.SendDataAsync("Hello after failed attempt"u8.ToArray(), TestContext.Current.CancellationToken);
        string serverReceivedData = this.WaitForServerToReceiveData();
        observer.Unobserve();
        Assert.Equal("Hello after failed attempt", serverReceivedData);

        await server.SendWebSocketDataAsync(registeredConnectionId, "Acknowledged after failed attempt");
        byte[] receivedData = this.WaitForConnectionToReceiveData();

        // The clock is not advanced again, so the close completes on the server's reply rather than on the
        // shutdown timeout; the bound only turns a missing reply into a failure instead of a hang.
        await connection.StopAsync(TestContext.Current.CancellationToken).WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Equal("Acknowledged after failed attempt"u8.ToArray(), receivedData);
    }

    [Fact]
    public async Task TestCreateClientWebSocketConfiguresTheSocketUsedForTheFirstSession()
    {
        // ClientWebSocket options can be set only before the socket connects, so a derived connection
        // configures them in CreateClientWebSocket. An override may depend on state that its own
        // constructor or an object initializer assigns -- here, the delegate set below -- so the
        // connection must not call it while the connection is still being constructed, and must obtain
        // the socket for the first session from it once construction is over. The configuration is
        // observed in the upgrade request the server receives, which is where a remote end that
        // requires it would look for it.
        const string headerName = "X-WebDriverBiDi-Test";
        TaskCompletionSource<string> upgradeRequestReceived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using Server server = this.CreateServer();
        ServerEventObserver<ServerDataReceivedEventArgs> upgradeObserver = server.OnDataReceived.AddObserver(e =>
        {
            if (e.Data.StartsWith("GET ", StringComparison.Ordinal))
            {
                upgradeRequestReceived.TrySetResult(e.Data);
            }
        });
        await server.StartAsync();

        await using TestWebSocketConnection connection = new()
        {
            BypassStart = false,
            BypassStop = false,
            ShutdownTimeout = TimeSpan.FromSeconds(1),
            ConfigureClientWebSocket = socket => socket.Options.SetRequestHeader(headerName, "first-session"),
        };
        int socketsCreatedDuringConstruction = connection.CreatedClientWebSockets.Count;

        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        string upgradeRequest = await upgradeRequestReceived.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        await connection.StopAsync(TestContext.Current.CancellationToken);
        upgradeObserver.Unobserve();

        Assert.Contains($"{headerName}: first-session", upgradeRequest, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, socketsCreatedDuringConstruction);
        Assert.Single(connection.CreatedClientWebSockets);
    }

    [Fact]
    [Trait("Rule", "C-36")]
    public async Task TestCreateClientWebSocketConfiguresTheSocketForEachAttempt()
    {
        // A ClientWebSocket connects at most once, so an attempt that follows a failed one connects on a new
        // socket. That socket must also come from CreateClientWebSocket, and be configured afresh rather than
        // copied from the previous one: the header value below differs per call.
        const string headerName = "X-WebDriverBiDi-Test";
        TaskCompletionSource<string> upgradeRequestReceived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using Server server = this.CreateServer();
        ServerEventObserver<ServerDataReceivedEventArgs> upgradeObserver = server.OnDataReceived.AddObserver(e =>
        {
            if (e.Data.StartsWith("GET ", StringComparison.Ordinal))
            {
                upgradeRequestReceived.TrySetResult(e.Data);
            }
        });
        await server.StartAsync();

        int configuredSocketCount = 0;
        using CancellationTokenSource firstAttemptTokenSource = new();
        await using TestWebSocketConnection connection = new()
        {
            BypassStart = false,
            BypassStop = false,
            ConfigureClientWebSocket = socket => socket.Options.SetRequestHeader(headerName, $"attempt-{Interlocked.Increment(ref configuredSocketCount)}"),
            ConnectWebSocketOverride = (_, cancellationToken) =>
            {
                firstAttemptTokenSource.Cancel();
                return Task.FromCanceled(cancellationToken);
            },
        };
        string url = $"ws://127.0.0.1:{server.Port}";
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await connection.StartAsync(url, firstAttemptTokenSource.Token));

        connection.ConnectWebSocketOverride = null;
        await connection.StartAsync(url, TestContext.Current.CancellationToken);
        string upgradeRequest = await upgradeRequestReceived.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        await connection.StopAsync(TestContext.Current.CancellationToken);
        upgradeObserver.Unobserve();

        Assert.Contains($"{headerName}: attempt-2", upgradeRequest, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, connection.CreatedClientWebSockets.Count);
        Assert.NotSame(connection.CreatedClientWebSockets[0], connection.CreatedClientWebSockets[1]);
    }

    [Fact]
    [Trait("Rule", "C-35")]
    [Trait("Rule", "C-36")]
    public async Task TestCreateClientWebSocketReplacesTheSocketAfterEachRefusedAttempt()
    {
        // A socket whose connect was refused cannot be used again, so each attempt within the startup
        // budget connects on a new socket from CreateClientWebSocket. The connection owns each socket it is
        // given: a socket is disposed when the next attempt replaces it,
        // and the socket it holds last is disposed with the connection. (A ClientWebSocket disposed
        // before it ever connected reports Closed; one that has not been disposed reports None.)
        //
        // The pause before each retry runs on the virtual clock and is charged against the startup budget,
        // so the budget has to outlast the pauses for three attempts to fit. Each attempt is refused at once
        // and takes no virtual time, and the test elapses each pause once the connection has armed it. The
        // first timer is the startup budget, and the pauses follow it. Attempts begin at 0, 500 and 1000 ms;
        // the budget ends 100 ms into the third pause.
        TimeSpan startupTimeout = TimeSpan.FromMilliseconds(1100);

        // The connection's interval between attempts.
        TimeSpan retryInterval = TimeSpan.FromMilliseconds(500);
        int attemptCount = 0;
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new(timeProvider)
        {
            BypassStart = false,
            StartupTimeout = startupTimeout,
            ConnectWebSocketOverride = (uri, token) =>
            {
                Interlocked.Increment(ref attemptCount);
                return Task.FromException(new WebSocketException("Simulated refused connection"));
            },
        };

        Task startTask = connection.StartAsync("ws://127.0.0.1:1", TestContext.Current.CancellationToken);
        for (int timersBeforePause = 1; timersBeforePause <= 3; timersBeforePause++)
        {
            await timeProvider.WaitForTimerCreatedAsync(timersBeforePause).WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
            timeProvider.Advance(retryInterval);
        }

        await Assert.ThrowsAnyAsync<WebDriverBiDiTimeoutException>(async () => await startTask);

        Assert.Equal(3, attemptCount);
        List<ClientWebSocket> sockets = connection.CreatedClientWebSockets;
        Assert.Equal(3, sockets.Count);
        Assert.All(sockets.Take(2), socket => Assert.Equal(WebSocketState.Closed, socket.State));
        Assert.Equal(WebSocketState.None, sockets[2].State);

        await connection.DisposeAsync();
        Assert.Equal(WebSocketState.Closed, sockets[2].State);
    }

    [Fact]
    public async Task TestCreateClientWebSocketReplacesTheSocketAbandonedByAStartupTimeout()
    {
        // A connect still in progress when the startup budget runs out is canceled, and a canceled
        // connect leaves its socket unusable. A later start disposes that socket and replaces it through
        // CreateClientWebSocket.
        TimeSpan startupTimeout = TimeSpan.FromMilliseconds(200);
        TaskCompletionSource connectStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestTimeProvider timeProvider = new();
        await using TestWebSocketConnection connection = new(timeProvider)
        {
            BypassStart = false,
            StartupTimeout = startupTimeout,
            ConnectWebSocketOverride = (uri, token) =>
            {
                connectStarted.TrySetResult();
                return Task.Delay(Timeout.InfiniteTimeSpan, token);
            },
        };

        Task startTask = connection.StartAsync("ws://127.0.0.1:1", TestContext.Current.CancellationToken);
        await connectStarted.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        await timeProvider.AdvanceUntilCompletedAsync(startTask, startupTimeout + TimeSpan.FromMilliseconds(1), TestContext.Current.CancellationToken);
        await Assert.ThrowsAnyAsync<WebDriverBiDiTimeoutException>(async () => await startTask);

        connection.ConnectWebSocketOverride = (uri, token) => Task.FromException(new IOException("Simulated failure"));
        await Assert.ThrowsAsync<IOException>(() => connection.StartAsync("ws://127.0.0.1:1", TestContext.Current.CancellationToken));
        List<ClientWebSocket> sockets = connection.CreatedClientWebSockets;
        Assert.Equal(2, sockets.Count);
        Assert.Equal(WebSocketState.Closed, sockets[0].State);
        Assert.Equal(WebSocketState.None, sockets[1].State);
    }

    [Fact]
    public async Task TestCannotStartAlreadyStartedConnection()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        await using WebSocketConnection connection = new()
        {
            ShutdownTimeout = TimeSpan.FromSeconds(1),
        };
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        this.WaitForServerToRegisterConnection();
        Assert.StartsWith($"The WebSocket connection is already connected to ws://127.0.0.1:{server.Port}", (await Assert.ThrowsAnyAsync<WebDriverBiDiException>(async () => await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken))).Message);
    }

    [Fact]
    [Trait("Rule", "C-34")]
    public async Task TestStartAsyncThrowsForInvalidUrl()
    {
        await using WebSocketConnection connection = new();
        Assert.Contains("not a valid absolute URI", (await Assert.ThrowsAnyAsync<ArgumentException>(async () => await connection.StartAsync("not-a-valid-url", TestContext.Current.CancellationToken))).Message);
    }

    [Fact]
    [Trait("Rule", "C-34")]
    public async Task TestStartAsyncThrowsForNonWebSocketUrl()
    {
        await using WebSocketConnection connection = new();
        Assert.Contains("The URI scheme must be 'ws' or 'wss'; received 'http'", (await Assert.ThrowsAnyAsync<ArgumentException>(async () => await connection.StartAsync("http://localhost:8080", TestContext.Current.CancellationToken))).Message);
    }

    [Fact]
    public async Task TestStartAfterDisposeThrows()
    {
        await using Server server = this.CreateServer();
        await server.StartAsync();

        WebSocketConnection connection = new();
        await connection.StartAsync($"ws://127.0.0.1:{server.Port}", TestContext.Current.CancellationToken);
        await connection.DisposeAsync();

        Assert.Contains("connection has been disposed", (await Assert.ThrowsAnyAsync<ObjectDisposedException>(async () => await connection.StartAsync("ws://localost", TestContext.Current.CancellationToken))).Message);
    }

    [Fact]
    public async Task TestCanStartWithSecuredWebSocketUrl()
    {
        using RSA rsa = RSA.Create(2048);
        CertificateRequest request = new("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using X509Certificate2 ephemeral = request.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddYears(1));

        // Export to PFX and reimport so the private key is stored in a key container
        // rather than as an ephemeral key. This is required on Windows (Schannel) for
        // SslStream.AuthenticateAsServerAsync to succeed.
        using X509Certificate2 certificate = X509CertificateLoader.LoadPkcs12(ephemeral.Export(X509ContentType.Pfx), password: null);

        await using Server server = this.CreateServer();
        server.Certificate = certificate;
        await server.StartAsync();

        await using TestWebSocketConnection connection = new()
        {
            BypassStart = false,
            BypassStop = false,
            BypassDataSend = false,
            StartupTimeout = TestTimeouts.SafetyBound,

            // The certificate is self-signed, so trust it, and only it.
            ConfigureClientWebSocket = socket => socket.Options.RemoteCertificateValidationCallback =
                (sender, received, chain, errors) => received?.GetCertHashString() == certificate.GetCertHashString(),
        };

        // The server speaks only TLS, so neither the start nor the message can succeed over an unsecured connection.
        await connection.StartAsync($"wss://localhost:{server.Port}", TestContext.Current.CancellationToken);
        Assert.True(connection.IsActive);
        this.WaitForServerToRegisterConnection();
        this.serverDataReceivedObserver = server.OnDataReceived.AddObserver(this.OnSocketDataReceived);

        await connection.SendDataAsync("Hello world"u8.ToArray(), TestContext.Current.CancellationToken);
        Assert.Equal("Hello world", this.WaitForServerToReceiveData());
        await connection.StopAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [Trait("Rule", "C-11")]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task TestStopOrDisposeEndsStartInProgress(bool isDisposing, bool isPausedBeforeRetry)
    {
        // The clock is never advanced, so neither the startup timeout nor the end of the pause can end the start.
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new(timeProvider)
        {
            BypassStart = false,
            BypassStop = false,
            ConnectWebSocketOverride = (uri, token) => isPausedBeforeRetry ? Task.FromException(new WebSocketException("Simulated refused connection")) : Task.Delay(Timeout.InfiniteTimeSpan, token),
        };
        Task startTask = connection.StartAsync("ws://127.0.0.1:1", testCancellationToken);

        // The first timer is the attempt's deadline and the second is the pause.
        await timeProvider.WaitForTimerCreatedAsync(isPausedBeforeRetry ? 1 : 0).WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);
        Assert.False(startTask.IsCompleted);

        Task endTask = isDisposing ? connection.DisposeAsync().AsTask() : connection.StopAsync(testCancellationToken);
        await endTask.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);

        Exception? exception = await Record.ExceptionAsync(async () => await startTask.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken));
        if (isDisposing)
        {
            Assert.IsType<ObjectDisposedException>(exception);
        }
        else
        {
            Assert.IsAssignableFrom<OperationCanceledException>(exception);
        }

        Assert.False(connection.IsActive);
        await connection.DisposeAsync();
    }

    [Fact]
    public async Task TestStartAsyncThrowsWhenCancellationTokenIsCanceledDuringConnectionRetry()
    {
        // The first attempt is refused, so the connection enters its retry pause. The pause runs on a
        // virtual clock that is never advanced, so it stays open, and the token is canceled once the
        // pause's timer exists: while a retry is provably in progress rather than after a timed delay.
        int attemptCount = 0;
        using CancellationTokenSource cts = new();
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new(timeProvider)
        {
            BypassStart = false,
            StartupTimeout = TimeSpan.FromSeconds(5),
            ConnectWebSocketOverride = (uri, token) =>
            {
                Interlocked.Increment(ref attemptCount);
                return Task.FromException(new WebSocketException("Simulated refused connection"));
            },
        };

        Task startTask = connection.StartAsync("ws://127.0.0.1:1", cts.Token);

        // The first timer is the startup budget and the second is the pause.
        await timeProvider.WaitForTimerCreatedAsync(1).WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.False(startTask.IsCompleted);
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await startTask);
        Assert.Equal(1, attemptCount);
    }
}
