namespace WebDriverBiDi.Protocol;

using System.Diagnostics;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Serialization.Metadata;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests of starting a session: connecting, retrying a connect that failed, and ending a connect in progress.
/// </summary>
public partial class TransportTests
{
    public enum SessionEnd
    {
        Stop,
        CanceledStop,
        FailedStop,
        RemoteDisconnect,
        ConnectionError,
        UnreportedFault,
    }

    public enum ChannelKind
    {
        WebSocket,
        Pipe,
        Custom,
    }

    public static TheoryData<SessionEnd, bool> SessionEnds
    {
        get
        {
            TheoryData<SessionEnd, bool> data = [];
            foreach (SessionEnd end in Enum.GetValues<SessionEnd>())
            {
                data.Add(end, false);
                data.Add(end, true);
            }

            return data;
        }
    }

    public static TheoryData<ChannelKind> ChannelKinds => [.. Enum.GetValues<ChannelKind>()];

    [Fact]
    public async Task TestCannotConnectWhenAlreadyConnected()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync($"ws://localhost:1234", TestContext.Current.CancellationToken);
        Assert.StartsWith($"The transport is already connected to ws://localhost:1234", (await Assert.ThrowsAnyAsync<WebDriverBiDiException>(async () => await transport.ConnectAsync($"ws://localhost:5678", TestContext.Current.CancellationToken))).Message);
    }

    /// <summary>
    /// A connection the caller opened before handing it to the transport is adopted rather than opened
    /// again, so a session can be started over it. The connection string must name the remote end the
    /// connection is already open to, because adopting it opens nothing and so cannot honour any other
    /// value.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    [Trait("Rule", "C-5")]
    public async Task TestConnectAdoptsAnAlreadyOpenConnection()
    {
        TestWebSocketConnection connection = new();

        // Open the connection first, as a caller supplying an already-open connection would. The
        // bypassed start records the connection string without opening a socket; the override is what
        // makes the connection report itself open to the transport afterwards.
        await connection.StartAsync("ws://localhost:1234", TestContext.Current.CancellationToken);
        connection.IsConnectionOpenOverride = () => true;

        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost:1234", TestContext.Current.CancellationToken);

        Assert.Equal(TransportState.Connected, transport.State);

        // The connection was adopted, not reopened: it is still open to the value it was opened with.
        Assert.Equal("ws://localhost:1234", connection.ConnectionString);
    }

    /// <summary>
    /// The counterpart of the adoption case: a connection string naming a different remote end than the
    /// open connection is rejected rather than silently discarded, and the transport is left
    /// disconnected so a corrected attempt may be made.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    [Trait("Rule", "C-5")]
    public async Task TestConnectToAnAlreadyOpenConnectionWithADifferentConnectionStringThrows()
    {
        TestWebSocketConnection connection = new();
        await connection.StartAsync("ws://localhost:1234", TestContext.Current.CancellationToken);
        connection.IsConnectionOpenOverride = () => true;

        await using Transport transport = new(connection);

        ArgumentException exception = await Assert.ThrowsAnyAsync<ArgumentException>(
            async () => await transport.ConnectAsync("ws://localhost:5678", TestContext.Current.CancellationToken));
        Assert.Equal("connectionString", exception.ParamName);
        Assert.Contains("already open to 'ws://localhost:1234'", exception.Message);

        // The failed attempt rolls back, so the transport is idle and the open connection is untouched.
        Assert.Equal(TransportState.Disconnected, transport.State);
        Assert.Equal("ws://localhost:1234", connection.ConnectionString);
    }

    [Fact]
    [Trait("Rule", "T-6")]
    public async Task TestConnectWhileConnectingFailsAtOnceAndDisturbsNothing()
    {
        TaskCompletionSource startBarrier = new();
        TestWebSocketConnection connection = new()
        {
            StartBarrier = startBarrier
        };
        await using Transport transport = new(connection);

        Task firstConnect = transport.ConnectAsync("ws://localhost:1234", TestContext.Current.CancellationToken);
        Assert.False(firstConnect.IsCompleted);

        // While the first connect is held open inside the connection's StartAsync, the transport
        // reports the in-flight Connecting state rather than Disconnected or Connected.
        Assert.Equal(TransportState.Connecting, transport.State);

        WebDriverBiDiConnectionException exception = await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(async () => await transport.ConnectAsync("ws://localhost:5678", TestContext.Current.CancellationToken));
        Assert.StartsWith("The transport is already connecting", exception.Message);
        Assert.Equal(TransportState.Connecting, transport.State);

        startBarrier.SetResult();
        await firstConnect;
        Assert.Equal(TransportState.Connected, transport.State);
    }

    [Fact]
    public async Task TestFailedConnectAsyncRollsBackStateToDisconnected()
    {
        // A connect attempt that fails after the Connecting state has been published must roll the
        // transport back to Disconnected, so a later ConnectAsync is permitted and no observer is left
        // seeing a stuck Connecting state. Driving the failure through the real WebSocket connect seam
        // exercises the body of ConnectAsync after Connecting is published.
        TestWebSocketConnection connection = new()
        {
            BypassStart = false,
            ConnectWebSocketOverride = (uri, cancellationToken) => throw new WebDriverBiDiException("Simulated connect failure"),
        };
        await using Transport transport = new(connection);

        await Assert.ThrowsAnyAsync<Exception>(async () => await transport.ConnectAsync("ws://localhost:1234", TestContext.Current.CancellationToken));

        Assert.Equal(TransportState.Disconnected, transport.State);

        // The transport is idle again, so a subsequent connect attempt is accepted rather than being
        // rejected as already connected.
        connection.ConnectWebSocketOverride = null;
        connection.BypassStart = true;
        await transport.ConnectAsync("ws://localhost:5678", TestContext.Current.CancellationToken);
        Assert.Equal(TransportState.Connected, transport.State);
    }

    [Fact]
    public async Task TestConnectionLostWhileConnectingFailsTheAttempt()
    {
        // The connection's receive loop is live before Connection.StartAsync returns, so the remote end
        // can close while the transport is still Connecting. The loss cannot be handled where it is
        // reported, because there is no session to tear down yet, so it is recorded and fails the
        // attempt. Publishing Connected instead would wedge the transport: the receive loop has already
        // exited, so nothing further would notice, and IsStarted would report true over a dead
        // connection until the caller happened to stop it.
        TaskCompletionSource startBarrier = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource startReached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new()
        {
            StartBarrier = startBarrier,
            StartBarrierReached = startReached,
        };
        TestTransport transport = new(connection);
        int losses = 0;
        transport.OnConnectionLost.AddObserver(_ => losses++);

        Task connectTask = transport.ConnectAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        await startReached.Task.WaitAsync(DeadlockDetectionTimeout, TestContext.Current.CancellationToken);
        Assert.Equal(TransportState.Connecting, transport.State);

        await connection.RaiseRemoteDisconnectedEventAsync();
        startBarrier.TrySetResult();

        WebDriverBiDiConnectionException exception = await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(async () => await connectTask);
        Assert.Contains("lost while the session was being established", exception.Message);
        WebDriverBiDiConnectionException reportedLoss = Assert.IsType<WebDriverBiDiConnectionException>(exception.InnerException);
        Assert.Contains("Remote end closed the connection", reportedLoss.Message);

        // The caller learns of it from the failed start, not from OnConnectionLost.
        Assert.Equal(0, losses);

        // The channel had opened, so the one session the transport serves is over.
        Assert.Equal(TransportState.Disconnected, transport.State);
        await AssertConnectIsRefusedAsync(transport, "ws://localhost:5555");
    }

    [Fact]
    public async Task TestDisconnectWhileConnectingEndsTheAttempt()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource connectReached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new()
        {
            BypassStart = false,

            // A remote end that never answers.
            ConnectWebSocketOverride = async (uri, cancellationToken) =>
            {
                connectReached.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            },
        };
        TestTransport transport = new(connection);

        Task connectTask = transport.ConnectAsync("ws://localhost:5555", testCancellationToken);
        await connectReached.Task.WaitAsync(DeadlockDetectionTimeout, testCancellationToken);
        await transport.DisconnectAsync(testCancellationToken).WaitAsync(DeadlockDetectionTimeout, testCancellationToken);
        Assert.Equal(TransportState.Disconnected, transport.State);

        OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connectTask.WaitAsync(DeadlockDetectionTimeout, testCancellationToken));
        Assert.Contains("disconnected while it was connecting", exception.Message);

        // A stop ends the transport even if no session had begun.
        connection.BypassStart = true;
        WebDriverBiDiConnectionException refusal = await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(() => transport.ConnectAsync("ws://localhost:5555", testCancellationToken));
        Assert.Contains("create a new driver", refusal.Message);
    }

    [Fact]
    public async Task TestDisposeWhileConnectingEndsTheAttemptWithoutWaitingForTheShutdownTimeout()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource connectReached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new()
        {
            BypassStart = false,

            // A remote end that never answers.
            ConnectWebSocketOverride = async (uri, cancellationToken) =>
            {
                connectReached.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            },
        };
        TestTransport transport = new(connection)
        {
            ShutdownTimeout = TimeSpan.FromHours(1),
        };

        Task connectTask = transport.ConnectAsync("ws://localhost:5555", testCancellationToken);
        await connectReached.Task.WaitAsync(DeadlockDetectionTimeout, testCancellationToken);
        await transport.DisposeAsync().AsTask().WaitAsync(DeadlockDetectionTimeout, testCancellationToken);

        ObjectDisposedException exception = await Assert.ThrowsAsync<ObjectDisposedException>(() => connectTask.WaitAsync(DeadlockDetectionTimeout, testCancellationToken));
        Assert.Contains("disposed while it was connecting", exception.Message);
    }

    [Fact]
    public async Task TestLossDuringAFailedConnectAttemptDoesNotFailTheNextOne()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TestWebSocketConnection connection = new()
        {
            StartBarrier = new(TaskCreationOptions.RunContinuationsAsynchronously),
            StartBarrierReached = new(TaskCreationOptions.RunContinuationsAsynchronously),
        };
        await using TestTransport transport = new(connection);
        Task connectTask = transport.ConnectAsync("ws://localhost:5555", testCancellationToken);
        await connection.StartBarrierReached.Task.WaitAsync(DeadlockDetectionTimeout, testCancellationToken);
        await connection.RaiseRemoteDisconnectedEventAsync();
        connection.StartBarrier.TrySetException(new InvalidOperationException("start failure"));
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await connectTask.WaitAsync(DeadlockDetectionTimeout, testCancellationToken));

        connection.StartBarrier = null;
        await transport.ConnectAsync("ws://localhost:5555", testCancellationToken);

        Assert.Equal(TransportState.Connected, transport.State);
    }

    [Fact]
    public async Task TestDisconnectWithCanceledTokenLeavesConnectAttemptInProgress()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TestWebSocketConnection connection = new()
        {
            StartBarrier = new(TaskCreationOptions.RunContinuationsAsynchronously),
            StartBarrierReached = new(TaskCreationOptions.RunContinuationsAsynchronously),
        };
        await using TestTransport transport = new(connection);
        Task connectTask = transport.ConnectAsync("ws://localhost:5555", testCancellationToken);
        await connection.StartBarrierReached.Task.WaitAsync(DeadlockDetectionTimeout, testCancellationToken);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await transport.DisconnectAsync(new CancellationToken(true)));
        connection.StartBarrier.TrySetResult();

        await connectTask.WaitAsync(DeadlockDetectionTimeout, testCancellationToken);
        Assert.Equal(TransportState.Connected, transport.State);
    }

    [Fact]
    public async Task TestDisconnectWhileConnectingClosesAConnectionThatOpensRegardless()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource startBarrier = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource startReached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new()
        {
            // The barrier ignores cancellation.
            StartBarrier = startBarrier,
            StartBarrierReached = startReached,
        };
        TestTransport transport = new(connection);

        Task connectTask = transport.ConnectAsync("ws://localhost:5555", testCancellationToken);
        await startReached.Task.WaitAsync(DeadlockDetectionTimeout, testCancellationToken);
        TrackingMemoryOwner owner = new(Encoding.UTF8.GetBytes("""{"type":"event","method":"protocol.event","params":{}}"""));
        await connection.RaiseDataReceivedEventAsync(owner, owner.Length);

        Task disconnectTask = transport.DisconnectAsync(testCancellationToken);
        Assert.False(disconnectTask.IsCompleted);

        // From here on, the connection is active until something stops it.
        connection.IsConnectionOpenOverride = () => true;
        startBarrier.TrySetResult();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connectTask.WaitAsync(DeadlockDetectionTimeout, testCancellationToken));
        await disconnectTask.WaitAsync(DeadlockDetectionTimeout, testCancellationToken);
        Assert.Equal(TransportState.Disconnected, transport.State);
        Assert.False(connection.IsActive);
        Assert.True(owner.IsDisposed);
    }

    [Fact]
    public async Task TestCanceledConnectReportsTheTokenOfTheCaller()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        using CancellationTokenSource cancellationTokenSource = new();
        TaskCompletionSource connectReached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new()
        {
            BypassStart = false,
            ConnectWebSocketOverride = async (uri, cancellationToken) =>
            {
                connectReached.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            },
        };
        TestTransport transport = new(connection);

        Task connectTask = transport.ConnectAsync("ws://localhost:5555", cancellationTokenSource.Token);
        await connectReached.Task.WaitAsync(DeadlockDetectionTimeout, testCancellationToken);
        cancellationTokenSource.Cancel();
        OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connectTask.WaitAsync(DeadlockDetectionTimeout, testCancellationToken));
        Assert.Equal(cancellationTokenSource.Token, exception.CancellationToken);
    }

    [Fact]
    public async Task TestConnectionErrorWhileConnectingFailsTheAttempt()
    {
        // A connection error reported during the same window is recorded through the same path as a
        // remote close, and names itself as the cause of the failed attempt.
        TaskCompletionSource startBarrier = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource startReached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new()
        {
            StartBarrier = startBarrier,
            StartBarrierReached = startReached,
        };
        TestTransport transport = new(connection);

        Task connectTask = transport.ConnectAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        await startReached.Task.WaitAsync(DeadlockDetectionTimeout, TestContext.Current.CancellationToken);

        await connection.RaiseConnectionErrorEventAsync(new InvalidOperationException("Simulated receive failure"));
        startBarrier.TrySetResult();

        WebDriverBiDiConnectionException exception = await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(async () => await connectTask);
        WebDriverBiDiConnectionException reportedLoss = Assert.IsType<WebDriverBiDiConnectionException>(exception.InnerException);
        Assert.Contains("Simulated receive failure", reportedLoss.Message);
        Assert.Equal(TransportState.Disconnected, transport.State);
    }

    [Fact]
    public async Task TestConnectionLostWhileConnectingDrainsBufferedMessages()
    {
        // A message delivered before the loss sits in a queue whose reader is never started, holding a
        // pooled buffer that only its disposal returns. The failing attempt drains and disposes it, and
        // leaves no phantom depth behind for IncomingQueueDepth to report.
        TaskCompletionSource startBarrier = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource startReached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new()
        {
            StartBarrier = startBarrier,
            StartBarrierReached = startReached,
        };
        TestTransport transport = new(connection);

        Task connectTask = transport.ConnectAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        await startReached.Task.WaitAsync(DeadlockDetectionTimeout, TestContext.Current.CancellationToken);

        TrackingMemoryOwner owner = new(Encoding.UTF8.GetBytes("""{"type":"event","method":"protocol.event","params":{}}"""));
        await connection.RaiseDataReceivedEventAsync(owner, owner.Length);
        Assert.Equal(1, transport.IncomingQueueDepth);

        await connection.RaiseRemoteDisconnectedEventAsync();
        startBarrier.TrySetResult();

        await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(async () => await connectTask);
        Assert.True(owner.IsDisposed, "The buffered message's pooled buffer was not returned by the failed connect attempt.");
        Assert.Equal(0, transport.IncomingQueueDepth);
    }

    [Fact]
    [Trait("Rule", "T-12")]
    public async Task TestConnectDiscardsMessagesReceivedBeforeConnecting()
    {
        // An adopted connection can deliver before the first connect. Those messages belong to no session,
        // so the connect must discard them, return their pooled buffers, leave no phantom depth, and say
        // how many were lost rather than losing them silently.
        bool eventReceived = false;
        bool unknownMessageReceived = false;
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection);
        LogRecorder logs = new(transport.OnLogMessage);
        transport.OnEventReceived.AddObserver(e =>
        {
            eventReceived = true;
            return Task.CompletedTask;
        });
        transport.OnUnknownMessageReceived.AddObserver(e =>
        {
            unknownMessageReceived = true;
            return Task.CompletedTask;
        });

        TrackingMemoryOwner owner = new(Encoding.UTF8.GetBytes("""{"type":"event","method":"protocol.event","params":{}}"""));
        await connection.RaiseDataReceivedEventAsync(owner, owner.Length);
        Assert.Equal(1, transport.IncomingQueueDepth);
        Assert.False(owner.IsDisposed);

        // The discard happens before the session's reader starts, so the assertions below are settled.
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        Assert.True(owner.IsDisposed, "The pre-connect message's pooled buffer was not returned by the connect.");
        Assert.Equal(0, transport.IncomingQueueDepth);
        Assert.False(eventReceived, "A message received before the transport connected was dispatched into the session.");
        Assert.False(unknownMessageReceived);
        await logs.WaitForAsync(log => log.Message.Contains("Discarded 1 message(s) that arrived before the transport connected") && log.Level == WebDriverBiDiLogLevel.Warn, TestContext.Current.CancellationToken);

        await transport.DisposeAsync();
    }

    [Fact]
    [Trait("Rule", "T-12")]
    public async Task TestDisposeDiscardsMessagesReceivedBeforeConnecting()
    {
        // Nothing ever reads a never-connected transport's queue, so only disposal returns its buffers.
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection);
        LogRecorder logs = new(transport.OnLogMessage);

        TrackingMemoryOwner owner = new(Encoding.UTF8.GetBytes("""{"type":"event","method":"protocol.event","params":{}}"""));
        await connection.RaiseDataReceivedEventAsync(owner, owner.Length);
        Assert.Equal(1, transport.IncomingQueueDepth);

        await transport.DisposeAsync();

        Assert.True(owner.IsDisposed, "The pre-connect message's pooled buffer was not returned by disposal.");
        Assert.Equal(0, transport.IncomingQueueDepth);
        await logs.WaitForAsync(log => log.Message.Contains("Discarded 1 message(s) that arrived before the transport connected") && log.Level == WebDriverBiDiLogLevel.Warn, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestConnectionLostAfterConnectionStartReturnsFailsTheAttempt()
    {
        // The loss is raised as Connection.StartAsync composes its "connection opened" log message, after
        // StartConnectionAsync has returned and the receive task has started — the latest point reachable
        // while the transport is still Connecting. The sibling tests park inside StartConnectionAsync, so
        // their loss is recorded much earlier.
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection);

        bool lossRaised = false;
        connection.ConnectionKindRead = () =>
        {
            if (!lossRaised && connection.ReceiveLoopTask is not null)
            {
                lossRaised = true;
                connection.RaiseRemoteDisconnectedEventAsync().GetAwaiter().GetResult();
            }
        };

        WebDriverBiDiConnectionException exception = await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(async () => await transport.ConnectAsync("ws://localhost:5555", TestContext.Current.CancellationToken));
        Assert.Contains("lost while the session was being established", exception.Message);
        WebDriverBiDiConnectionException reportedLoss = Assert.IsType<WebDriverBiDiConnectionException>(exception.InnerException);
        Assert.Contains("Remote end closed the connection", reportedLoss.Message);

        Assert.True(lossRaised, "The connection never composed the log message the loss was raised from.");
        Assert.Equal(TransportState.Disconnected, transport.State);

        await AssertConnectIsRefusedAsync(transport, "ws://localhost:5555");
    }

    [Fact]
    public async Task TestConnectionLossReportedAfterConnectedIsPublishedTearsDownTheSession()
    {
        // The counterpart: once Connected is published the handler must stop recording and tear the
        // session down. The pending command is the proof it did: only the end of the session faults it.
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection);
        await transport.ConnectAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        Assert.Equal(TransportState.Connected, transport.State);

        Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);

        await connection.RaiseRemoteDisconnectedEventAsync();

        Assert.NotEqual(TransportState.Connected, transport.State);
        Assert.True(await command.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));
        Assert.NotNull(command.ThrownException);
        Assert.Contains("Remote end closed the connection", command.ThrownException.Message);
    }

    [Fact]
    public async Task TestConnectionLockAcquisitionThrowsWhenTokenAlreadyCanceled()
    {
        // The lock is free here, so this covers the guard that keeps the uncontended fast path from
        // taking the lock for a caller that has already given up.
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection);
        await transport.ConnectAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        using CancellationTokenSource cancellationTokenSource = new();
        cancellationTokenSource.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationTokenSource.Token));
    }

    [Fact]
    public async Task TestDisposeDuringInFlightConnectSerializesWithConnectAttempt()
    {
        // Disposing a transport whose connect attempt is still in flight must not tear the
        // connection out from under the attempt. Disposal waits for the attempt to finish; the
        // attempt finds the transport disposed before publishing Connected, so it fails and rolls
        // back rather than connecting a transport that is being disposed, and disposal then tears
        // down what remains.
        TaskCompletionSource startBarrier = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new()
        {
            StartBarrier = startBarrier,
        };
        TestTransport transport = new(connection);

        // ConnectAsync runs synchronously (holding the connection lock) until it awaits the
        // connection's start barrier, so when the call returns a pending task the transport
        // is deterministically mid-connect.
        Task connectTask = transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        Assert.Equal(TransportState.Connecting, transport.State);

        // Disposal must be blocked waiting for the in-flight attempt, not proceeding.
        ValueTask disposeTask = transport.DisposeAsync();
        Assert.False(disposeTask.IsCompleted);

        startBarrier.SetResult();
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await connectTask);
        await disposeTask;

        Assert.Equal(TransportState.Disconnected, transport.State);
        Assert.True(transport.IsDisposed);
        Assert.True(connection.Disposed);
    }

    [Fact]
    public async Task TestDisposeDuringStuckConnectTimesOutAndProceeds()
    {
        // When the in-flight connect attempt never completes, disposal must not deadlock:
        // the connection gives the attempt up after its ShutdownTimeout and logs a warning, and disposal proceeds.
        TaskCompletionSource startBarrier = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new(timeProvider)
        {
            // The connection waits for the attempt too, so its own bound must elapse on the same clock.
            ShutdownTimeout = TimeSpan.FromMilliseconds(1),
            StartBarrier = startBarrier,
        };
        TestTransport transport = new(connection, timeProvider)
        {
            ShutdownTimeout = TimeSpan.FromSeconds(10),
        };
        LogRecorder logs = new(transport.OnLogMessage);

        Task connectTask = transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        Assert.Equal(TransportState.Connecting, transport.State);

        // Each advance ends one wait of the connection, and is far below the timeout of the transport.
        Task disposeTask = transport.DisposeAsync().AsTask();
        await timeProvider.AdvanceUntilCompletedAsync(disposeTask, connection.ShutdownTimeout, TestContext.Current.CancellationToken);
        await disposeTask;

        Assert.True(transport.IsDisposed);

        // The attempt fails without waiting for the stuck call.
        await Assert.ThrowsAnyAsync<ObjectDisposedException>(() => connectTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));
        Assert.Equal(TransportState.Disconnected, transport.State);
        await logs.WaitForAsync(log => log.Message.Contains("StartConnectionAsync was given up") && log.Level == WebDriverBiDiLogLevel.Warn, TestContext.Current.CancellationToken);
        startBarrier.SetResult();
    }

    [Fact]
    public async Task TestDoubleDisposeDoesNotThrowWhenTheFirstDisposalGaveUpAConnectAttempt()
    {
        // The start of the connection never returns, so the first disposal gives it up. IAsyncDisposable requires
        // repeated calls to be ignored, so a second disposal must not wait for that start again.
        TaskCompletionSource startBarrier = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource startReached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new(timeProvider)
        {
            // The connection waits for the attempt too, so its own bound must elapse on the same clock.
            ShutdownTimeout = TimeSpan.FromMilliseconds(1),
            StartBarrier = startBarrier,
            StartBarrierReached = startReached,
        };
        TestTransport transport = new(connection, timeProvider)
        {
            ShutdownTimeout = TimeSpan.FromSeconds(1),
        };

        // Hold the connect inside the connection, so that the transport is provably Connecting rather
        // than merely likely to be.
        Task connectTask = transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await startReached.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Equal(TransportState.Connecting, transport.State);

        // The first disposal waits for the attempt, bounded by ShutdownTimeout on the virtual clock,
        // then proceeds without it.
        Task firstDisposeTask = transport.DisposeAsync().AsTask();
        await timeProvider.AdvanceUntilCompletedAsync(firstDisposeTask, transport.ShutdownTimeout + TimeSpan.FromMilliseconds(1), TestContext.Current.CancellationToken);
        await firstDisposeTask;
        await timeProvider.AdvanceUntilCompletedAsync(connectTask, transport.ShutdownTimeout, TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await connectTask);
        Assert.Equal(TransportState.Disconnected, transport.State);

        // The second disposal must do nothing at all, rather than repeat a teardown whose resources
        // are already gone.
        int timerCount = timeProvider.TimerCount;
        await transport.DisposeAsync().AsTask().WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Equal(timerCount, timeProvider.TimerCount);
        startBarrier.TrySetResult();
    }

    [Fact]
    public async Task TestConnectingAfterDisposeThrows()
    {
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection);
        await transport.DisposeAsync();
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TestConnectAsyncThrowsWhenCancellationTokenIsCanceled()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        using CancellationTokenSource cts = new();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await transport.ConnectAsync("ws://localhost", cts.Token));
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
    public async Task TestDisconnectedConnectAttemptReturnsReceivedBuffersAndReportsTheCancellation()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestWebSocketConnection connection = new()
        {
            BypassStop = false,
            StartBarrier = new(TaskCreationOptions.RunContinuationsAsynchronously),
            StartBarrierReached = new(TaskCreationOptions.RunContinuationsAsynchronously),
        };
        await using TestTransport transport = new(connection);
        Task connectTask = transport.ConnectAsync(Url, cancellationToken);
        await connection.StartBarrierReached.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        TrackingMemoryOwner owner = new(Encoding.UTF8.GetBytes(EventJson));
        await connection.RaiseDataReceivedEventAsync(owner, owner.Length);

        connection.ThrowOnStop = true;
        Task disconnectTask = transport.DisconnectAsync(cancellationToken);
        connection.StartBarrier.TrySetResult();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await connectTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken));
        await disconnectTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        Assert.True(owner.IsDisposed);
        connection.ThrowOnStop = false;
    }

    [Theory]
    [Trait("Rule", "T-9")]
    [Trait("Rule", "T-10")]
    [Trait("Rule", "T-11")]
    [Trait("Rule", "T-16")]
    [InlineData(Operation.Stop, false)]
    [InlineData(Operation.Stop, true)]
    [InlineData(Operation.Dispose, false)]
    [InlineData(Operation.Dispose, true)]
    public async Task TestEndingAStartInProgressWaitsForItAndCreatesNoSession(Operation operation, bool isConnectionStartStuck)
    {
        Gate start = new();
        Gate release = new();
        TestTimeProvider timeProvider = new();
        ScriptedConnection connection = new(timeProvider)
        {
            OnStart = token => isConnectionStartStuck ? start.PassAsync() : start.PassAsync(token),
        };
        ScriptedTransport transport = new(connection) { OnRelease = () => release.PassAsync() };
        EndRecorder ends = new(transport);
        Task connectTask = transport.ConnectAsync(Url, TestToken);
        await start.Reached;

        Task<Exception?> endTask = PerformAsync(transport, connection, operation);
        if (isConnectionStartStuck)
        {
            await timeProvider.AdvanceUntilCompletedAsync(release.Reached, connection.ShutdownTimeout, TestToken);
        }

        await release.Reached;
        Assert.False(endTask.IsCompleted);
        Assert.False(connectTask.IsCompleted);
        release.Open();

        Exception? exception = await Record.ExceptionAsync(() => WithinBoundAsync(connectTask));
        Assert.IsType(operation == Operation.Dispose ? typeof(ObjectDisposedException) : typeof(OperationCanceledException), exception);
        Assert.Null(await WithinBoundAsync(endTask));
        Assert.Equal(TransportState.Disconnected, transport.State);
        Assert.False(connection.IsActive);
        start.Open();
        await WithinBoundAsync(connection.Released);
        await transport.DisposeAsync();
        Assert.Empty(ends.Recorded);
        Assert.Equal(1, transport.ReleaseCount);
    }

    [Theory]
    [Trait("Rule", "T-1")]
    [Trait("Rule", "T-10")]
    [InlineData(Operation.Stop, Operation.Dispose, typeof(OperationCanceledException))]
    [InlineData(Operation.Dispose, Operation.Stop, typeof(ObjectDisposedException))]
    public async Task TestTheFirstToEndAStartInProgressDecidesItsException(Operation first, Operation second, Type expectedExceptionType)
    {
        Gate start = new();
        ScriptedConnection connection = new(new TestTimeProvider()) { OnStart = _ => start.PassAsync() };
        ScriptedTransport transport = new(connection);
        Task connectTask = transport.ConnectAsync(Url, TestToken);
        await start.Reached;

        Task<Exception?> firstTask = PerformAsync(transport, connection, first);
        Task<Exception?> secondTask = PerformAsync(transport, connection, second);
        Assert.False(connectTask.IsCompleted);
        start.Open();

        Assert.IsType(expectedExceptionType, await Record.ExceptionAsync(() => WithinBoundAsync(connectTask)));
        Assert.Null(await WithinBoundAsync(firstTask));
        Assert.Null(await WithinBoundAsync(secondTask));
    }

    [Fact]
    [Trait("Rule", "T-9")]
    [Trait("Rule", "T-44")]
    public async Task TestACanceledStartWhoseConnectionIgnoresTheTokenEndsTheTransport()
    {
        Gate start = new();
        TestTimeProvider timeProvider = new();
        ScriptedConnection connection = new(timeProvider) { OnStart = _ => start.PassAsync() };
        await using ScriptedTransport transport = new(connection);
        using CancellationTokenSource callerTokenSource = new();
        Task connectTask = transport.ConnectAsync(Url, callerTokenSource.Token);
        await start.Reached;

        callerTokenSource.Cancel();
        await timeProvider.AdvanceUntilCompletedAsync(connectTask, connection.ShutdownTimeout, TestToken);

        OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connectTask);
        Assert.Equal(callerTokenSource.Token, exception.CancellationToken);
        WebDriverBiDiConnectionException refusal = await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(() => transport.ConnectAsync(Url, TestToken));
        Assert.Contains("has ended", refusal.Message);
        start.Open();
    }

    [Theory]
    [MemberData(nameof(SessionEnds))]
    [Trait("Rule", "T-2")]
    [Trait("Rule", "T-7")]
    public async Task TestTransportRefusesAnotherConnectHoweverItsSessionEnded(SessionEnd end, bool isConnectionAdopted)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestReportingConnection connection = new();
        await using Transport transport = new(connection);
        if (isConnectionAdopted)
        {
            await connection.StartAsync(Url, cancellationToken);
        }

        await transport.ConnectAsync(Url, cancellationToken);
        await EndSessionAsync(transport, connection, end);

        for (int i = 0; i < 2; i++)
        {
            WebDriverBiDiConnectionException exception = await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(async () => await transport.ConnectAsync(Url, cancellationToken));
            Assert.Contains("session of this transport has ended", exception.Message);
            Assert.Contains("create a new driver", exception.Message);
        }

        Assert.Equal(TransportState.Disconnected, transport.State);
        Assert.Equal(1, connection.StartConnectionCallCount);
    }

    [Fact]
    [Trait("Rule", "T-7")]
    public async Task TestConnectIsRefusedAtOnceWhileTheSessionIsEnding()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource releaseStop = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestReportingConnection connection = new() { FirstStopBarrier = releaseStop.Task };
        await using Transport transport = new(connection);
        await transport.ConnectAsync(Url, cancellationToken);

        // Runs synchronously up to the connection's stop, where it holds the connection lock.
        Task disconnectTask = transport.DisconnectAsync(cancellationToken);
        Assert.False(disconnectTask.IsCompleted);
        Task connectTask = transport.ConnectAsync(Url, cancellationToken);
        bool isRefusedAtOnce = connectTask.IsCompleted;
        releaseStop.SetResult();
        await disconnectTask;

        Assert.True(isRefusedAtOnce, "The connect waited for the disconnect instead of being refused.");
        Assert.Contains("create a new driver", (await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(() => connectTask)).Message);
    }

    [Theory]
    [MemberData(nameof(SessionEnds))]
    [Trait("Rule", "T-5")]
    public async Task TestRegistrationIsRefusedFromTheStartOfTheConnectOnwards(SessionEnd end, bool isConnectionAdopted)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        using TestEventListener listener = new();
        TestReportingConnection connection = new();
        await using RegisteringTransport transport = new(connection);
        if (isConnectionAdopted)
        {
            await connection.StartAsync(Url, cancellationToken);
        }

        RegisterEachKind(transport, "before", isAllowed: true);

        // Written after the transport has published that it is connecting, and before the connection is opened.
        TransportState? stateWhileConnecting = null;
        Exception? connectingCheckFailure = null;
        listener.EventCaptured = e =>
        {
            if (e.EventName == "ConnectionOpening")
            {
                stateWhileConnecting = transport.State;
                connectingCheckFailure = Record.Exception(() => RegisterEachKind(transport, "connecting", isAllowed: false));
            }
        };
        await transport.ConnectAsync(Url, cancellationToken);
        Assert.Equal(TransportState.Connecting, stateWhileConnecting);
        Assert.Null(connectingCheckFailure);
        RegisterEachKind(transport, "connected", isAllowed: false);

        await EndSessionAsync(transport, connection, end);
        RegisterEachKind(transport, "ended", isAllowed: false);
    }

    [Theory]
    [MemberData(nameof(ChannelKinds))]
    [Trait("Rule", "T-5")]
    [Trait("Rule", "T-8")]
    [Trait("Rule", "C-1")]
    [Trait("Rule", "C-9")]
    public async Task TestConnectCanBeRetriedOnlyUntilTheChannelHasOpened(ChannelKind kind)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        StartableConnection startable = CreateStartableConnection(kind);
        Connection connection = startable.Connection;
        await using RegisteringTransport transport = new(connection);

        await Assert.ThrowsAnyAsync<Exception>(async () => await transport.ConnectAsync(Url, cancellationToken));
        Assert.Equal(TransportState.Disconnected, transport.State);
        Assert.False(connection.IsActive);
        RegisterEachKind(transport, "retry", isAllowed: true);

        startable.AllowStart();
        await transport.ConnectAsync(Url, cancellationToken);
        Assert.Equal(TransportState.Connected, transport.State);
        WebDriverBiDiConnectionException connectedException = await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(async () => await connection.StartAsync(Url, cancellationToken));
        Assert.Contains($"already connected to {Url}", connectedException.Message);

        await transport.DisconnectAsync(cancellationToken);
        Assert.False(connection.IsActive);

        // The end of the session has released the connection.
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await connection.StartAsync(Url, cancellationToken));
    }

    [Theory]
    [MemberData(nameof(ChannelKinds))]
    [Trait("Rule", "T-8")]
    [Trait("Rule", "C-9")]
    public async Task TestConnectCanBeRetriedAfterACanceledAttempt(ChannelKind kind)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        StartableConnection startable = CreateStartableConnection(kind);
        startable.AllowStart();
        await using Transport transport = new(startable.Connection);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await transport.ConnectAsync(Url, new CancellationToken(true)));
        Assert.Equal(TransportState.Disconnected, transport.State);

        await transport.ConnectAsync(Url, cancellationToken);
        Assert.Equal(TransportState.Connected, transport.State);
    }

    [Fact]
    [Trait("Rule", "T-8")]
    [Trait("Rule", "C-5")]
    public async Task TestConnectToAnActiveConnectionCanBeRetriedWithItsOwnConnectionString()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestReportingConnection connection = new();
        await connection.StartAsync(Url, cancellationToken);
        await using Transport transport = new(connection);

        await Assert.ThrowsAsync<ArgumentException>(async () => await transport.ConnectAsync("ws://other", cancellationToken));
        Assert.Equal(TransportState.Disconnected, transport.State);
        Assert.True(connection.IsActive);

        await transport.ConnectAsync(Url, cancellationToken);
        Assert.Equal(TransportState.Connected, transport.State);
        Assert.Equal(1, connection.StartConnectionCallCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Rule", "T-2")]
    public async Task TestDriverCannotBeCreatedWithAUsedTransport(bool isDisposed)
    {
        await using Transport transport = new(new TestReportingConnection());
        if (isDisposed)
        {
            await transport.DisposeAsync();
        }
        else
        {
            await transport.ConnectAsync(Url, TestContext.Current.CancellationToken);
            await transport.DisconnectAsync(TestContext.Current.CancellationToken);
        }

        ArgumentException exception = Assert.Throws<ArgumentException>(() => _ = new BiDiDriver(TestTimeouts.SafetyBound, transport));
        Assert.Contains("must never have been connected or disposed", exception.Message);
    }

    private static async Task AssertConnectIsRefusedAsync(Transport transport, string connectionString)
    {
        WebDriverBiDiConnectionException exception = await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(async () => await transport.ConnectAsync(connectionString, TestContext.Current.CancellationToken));
        Assert.Contains("create a new driver", exception.Message);
        Assert.Equal(TransportState.Disconnected, transport.State);
    }

    private static async Task EndSessionAsync(Transport transport, TestReportingConnection connection, SessionEnd end)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        if (end == SessionEnd.Stop)
        {
            await transport.DisconnectAsync(cancellationToken);
            return;
        }

        if (end == SessionEnd.CanceledStop)
        {
            // Canceled once the connection is closing, so the session has begun to end.
            using CancellationTokenSource stopTokenSource = new();
            TaskCompletionSource releaseStop = new(TaskCreationOptions.RunContinuationsAsynchronously);
            connection.FirstStopBarrier = releaseStop.Task;
            TaskCompletionSource disconnected = new(TaskCreationOptions.RunContinuationsAsynchronously);
            transport.OnDisconnected.AddObserver(_ => disconnected.TrySetResult());
            Task disconnectTask = transport.DisconnectAsync(stopTokenSource.Token);
            await connection.StopEntered.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
            stopTokenSource.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => disconnectTask);
            releaseStop.SetResult();
            await disconnected.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
            return;
        }

        if (end == SessionEnd.FailedStop)
        {
            connection.FirstStopBarrier = Task.FromException(new InvalidOperationException("Simulated stop failure"));
            await transport.DisconnectAsync(cancellationToken);
            return;
        }

        TaskCompletionSource connectionLost = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.OnConnectionLost.AddObserver(_ => connectionLost.TrySetResult());
        switch (end)
        {
            case SessionEnd.RemoteDisconnect:
                connection.EndReceiveLoopWithRemoteDisconnect();
                break;
            case SessionEnd.ConnectionError:
                connection.EndReceiveLoopWithConnectionError(new IOException("Simulated read failure"));
                break;
            default:
                connection.EndReceiveLoopWithUnreportedFault(new InvalidOperationException("Simulated receive failure"));
                break;
        }

        await connectionLost.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
    }

    private static void RegisterEachKind(RegisteringTransport transport, string name, bool isAllowed)
    {
        Action[] registrations =
        [
            () => transport.RegisterEventMessage<TestEventArgs>($"{name}.event"),
            () => transport.RegisterEventMessagePrefix<TestEventArgs>($"{name}Prefix."),
            () => transport.RegisterEventMessageType($"{name}.type", typeof(EventMessage<TestEventArgs>)),
            () => transport.RegisterTypeInfoResolver(new DefaultJsonTypeInfoResolver()),
        ];
        foreach (Action registration in registrations)
        {
            if (isAllowed)
            {
                registration();
            }
            else
            {
                Assert.Contains("after the transport has started connecting", Assert.Throws<InvalidOperationException>(registration).Message);
            }
        }
    }

    private static StartableConnection CreateStartableConnection(ChannelKind kind)
    {
        if (kind == ChannelKind.Pipe)
        {
            // Without its process, the connection cannot start. The reads are simulated, so a stop must not wait for one, and any
            // process will do. Starting one would let it inherit the pipes of a test that runs at the same time.
            SettableProcessProvider processProvider = new();
            TestPipeConnection pipeConnection = new(processProvider)
            {
                ReceiveBlockSignal = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously),
                ShutdownTimeout = TimeSpan.Zero,
            };
            return new StartableConnection(pipeConnection, () => processProvider.PipeServerProcess = Process.GetCurrentProcess());
        }

        if (kind == ChannelKind.Custom)
        {
            TestReportingConnection customConnection = new() { StartBarrier = Task.FromException(new InvalidOperationException("Simulated start failure")) };
            return new StartableConnection(customConnection, () => customConnection.StartBarrier = null);
        }

        bool isOpen = false;
        TestWebSocketConnection webSocketConnection = new()
        {
            BypassStart = false,
            ConnectWebSocketOverride = (_, _) => Task.FromException(new InvalidOperationException("Simulated connect failure")),
            ReceiveHandler = async (_, cancellationToken, _) =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                return new WebSocketReceiveResult(0, WebSocketMessageType.Close, true);
            },
            IsConnectionOpenOverride = () => isOpen,
        };
        return new StartableConnection(
            webSocketConnection,
            () => webSocketConnection.ConnectWebSocketOverride = (_, _) =>
            {
                isOpen = true;
                return Task.CompletedTask;
            });
    }

    private sealed class SettableProcessProvider : IPipeServerProcessProvider
    {
        public Process? PipeServerProcess { get; set; }
    }

    /// <summary>
    /// A connection whose starts fail before the channel opens, until they are allowed to succeed.
    /// </summary>
    private sealed class StartableConnection(Connection connection, Action allowStart)
    {
        public Connection Connection { get; } = connection;

        public void AllowStart() => allowStart();
    }
}
