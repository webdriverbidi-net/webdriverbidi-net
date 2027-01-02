namespace WebDriverBiDi.Protocol;

using System.Text;
using WebDriverBiDi.TestUtilities;
using Xunit.Sdk;

/// <summary>
/// Tests of a session that ends because its connection is lost.
/// </summary>
public partial class TransportTests
{
    /// <summary>
    /// A custom connection whose receive loop lets an exception escape has ended without reporting it. Before the
    /// connection reported such an end on the loop's behalf, the transport stayed connected, the pending command
    /// waited out its whole timeout, and the connection kept reporting itself active. The same holds for a
    /// cancellation that no stop requested.
    /// </summary>
    /// <param name="isCancellation">Whether the exception that escapes the loop is a cancellation.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestUnreportedReceiveLoopFaultTearsDownTheSessionAndFailsPendingCommands(bool isCancellation)
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TestReportingConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("custom://remote", testCancellationToken);

        // Added after the transport's own observer, so it is notified once the transport has begun to end the session.
        TaskCompletionSource connectionErrorHandled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.OnConnectionError.AddObserver(e =>
        {
            connectionErrorHandled.TrySetResult();
        });

        // No timeout bounds the wait, so only the loss of the connection can complete the command.
        Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), testCancellationToken);
        Exception fault = isCancellation
            ? new OperationCanceledException("Simulated unrequested cancellation")
            : new InvalidOperationException("Simulated unhandled receive failure");
        connection.EndReceiveLoopWithUnreportedFault(fault);
        await connectionErrorHandled.Task.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);

        Assert.NotEqual(TransportState.Connected, transport.State);
        Assert.False(connection.IsActive);
        Assert.True(await command.WaitForCompletionAsync(Timeout.InfiniteTimeSpan, testCancellationToken));
        WebDriverBiDiConnectionException exception = Assert.IsType<WebDriverBiDiConnectionException>(command.ThrownException);
        Assert.Same(fault, exception.InnerException);
    }

    [Fact]
    public async Task TestDisposeWithoutConnectingOrReceivingReportsNoLoss()
    {
        Transport transport = new(new TestWebSocketConnection());
        LogRecorder logs = new(transport.OnLogMessage);

        await transport.DisposeAsync();

        Assert.DoesNotContain(logs.Messages, message => message.Contains("Discarded"));
    }

    [Fact]
    public async Task TestConnectionErrorFailsPendingCommands()
    {
        string commandName = "module.command";
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        TestCommandParameters commandParameters = new(commandName);
        Command command = await transport.SendCommandAsync(commandParameters, TestContext.Current.CancellationToken);

        Exception simulatedError = new("WebSocket connection dropped");
        await connection.RaiseConnectionErrorEventAsync(simulatedError);
        await command.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.IsType<WebDriverBiDiConnectionException>(command.ThrownException);
        Assert.Contains("Unexpected connection error", command.ThrownException.Message);
        Assert.Same(simulatedError, command.ThrownException.InnerException);
    }

    [Fact]
    public async Task TestConnectionErrorPreventsNewCommands()
    {
        string commandName = "module.command";
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        Exception simulatedError = new("WebSocket connection dropped");
        await connection.RaiseConnectionErrorEventAsync(simulatedError);

        TestCommandParameters commandParameters = new(commandName);
        Assert.Contains("Transport must be connected", (await Assert.ThrowsAnyAsync<WebDriverBiDiConnectionException>(async () => await transport.SendCommandAsync(commandParameters, TestContext.Current.CancellationToken))).Message);
    }

    [Fact]
    public async Task TestConnectionErrorLogsMessage()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        LogRecorder logs = new(transport.OnLogMessage);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        Exception simulatedError = new("WebSocket connection dropped");
        await connection.RaiseConnectionErrorEventAsync(simulatedError);

        await logs.WaitForAsync(log => log.Message.Contains("Connection error; pending commands failed")
                   && log.Message.Contains("WebSocket connection dropped")
                   && log.Level == WebDriverBiDiLogLevel.Error, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestConnectionErrorWhenNotConnectedDoesNothing()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);

        // Never call ConnectAsync - State remains Disconnected
        await connection.RaiseConnectionErrorEventAsync(new Exception("Connection lost"));

        // Should not throw; early return path taken. Verify transport rejects commands.
        TestCommandParameters commandParameters = new("module.command");
        Assert.Contains("Transport must be connected", (await Assert.ThrowsAnyAsync<WebDriverBiDiConnectionException>(async () => await transport.SendCommandAsync(commandParameters, TestContext.Current.CancellationToken))).Message);
    }

    [Fact]
    public async Task TestConnectionErrorWhenAlreadyDisconnectedDoesNothing()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);

        // State is now Disconnected; raise error (e.g., receive loop dying during shutdown)
        await connection.RaiseConnectionErrorEventAsync(new Exception("Connection lost"));

        // Should not throw; early return path taken. Verify still disconnected.
        TestCommandParameters commandParameters = new("module.command");
        Assert.Contains("Transport must be connected", (await Assert.ThrowsAnyAsync<WebDriverBiDiConnectionException>(async () => await transport.SendCommandAsync(commandParameters, TestContext.Current.CancellationToken))).Message);
    }

    [Fact]
    public async Task TestConnectionErrorFailsMultiplePendingCommands()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        Command command1 = await transport.SendCommandAsync(new TestCommandParameters("module.command1"), TestContext.Current.CancellationToken);
        Command command2 = await transport.SendCommandAsync(new TestCommandParameters("module.command2"), TestContext.Current.CancellationToken);

        Exception simulatedError = new("connection lost");
        await connection.RaiseConnectionErrorEventAsync(simulatedError);

        await command1.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        await command2.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.IsType<WebDriverBiDiConnectionException>(command1.ThrownException);
        Assert.IsType<WebDriverBiDiConnectionException>(command2.ThrownException);
    }

    [Fact]
    public async Task TestEachFailedPendingCommandGetsItsOwnException()
    {
        // BiDiDriver.ExecuteCommandAsync rethrows a command's exception with ExceptionDispatchInfo,
        // which appends to that object's stack trace. Sharing one instance across commands would let
        // concurrent callers overwrite each other's diagnostics.
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        Command command1 = await transport.SendCommandAsync(new TestCommandParameters("module.command1"), TestContext.Current.CancellationToken);
        Command command2 = await transport.SendCommandAsync(new TestCommandParameters("module.command2"), TestContext.Current.CancellationToken);

        await connection.RaiseRemoteDisconnectedEventAsync();
        Assert.True(await command1.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));
        Assert.True(await command2.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));

        Assert.NotNull(command1.ThrownException);
        Assert.NotNull(command2.ThrownException);
        Assert.Contains("Remote end closed the connection", command1.ThrownException.Message);
        Assert.Contains("Remote end closed the connection", command2.ThrownException.Message);
        Assert.NotSame(command1.ThrownException, command2.ThrownException);
    }

    [Fact]
    public async Task TestRemoteDisconnectFailsPendingCommands()
    {
        string commandName = "module.command";
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        TestCommandParameters commandParameters = new(commandName);
        Command command = await transport.SendCommandAsync(commandParameters, TestContext.Current.CancellationToken);

        await connection.RaiseRemoteDisconnectedEventAsync();
        await command.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.IsType<WebDriverBiDiConnectionException>(command.ThrownException);
        Assert.Contains("Remote end closed the connection", command.ThrownException.Message);
    }

    [Fact]
    public async Task TestRemoteDisconnectPreventsNewCommands()
    {
        string commandName = "module.command";
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        await connection.RaiseRemoteDisconnectedEventAsync();

        TestCommandParameters commandParameters = new(commandName);
        Assert.Contains("Transport must be connected", (await Assert.ThrowsAnyAsync<WebDriverBiDiConnectionException>(async () => await transport.SendCommandAsync(commandParameters, TestContext.Current.CancellationToken))).Message);
    }

    [Fact]
    public async Task TestRemoteDisconnectRaisesConnectionLostOnceTheSessionIsTornDown()
    {
        List<ObservedLoss> losses = [];
        TaskCompletionSource lost = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        transport.OnConnectionLost.AddObserver(e =>
        {
            losses.Add(new ObservedLoss(e, transport.State));
            lost.TrySetResult();
        });
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        await connection.RaiseRemoteDisconnectedEventAsync();
        await lost.Task.WaitAsync(DeadlockDetectionTimeout, TestContext.Current.CancellationToken);
        await connection.RaiseRemoteDisconnectedEventAsync();
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);

        (ConnectionLostEventArgs args, TransportState state) = Assert.Single(losses);
        Assert.Equal("Remote end closed the connection", args.Exception.Message);
        Assert.Null(args.Exception.InnerException);
        Assert.Equal(TransportState.Disconnected, state);
        Assert.Equal("transport.connectionLost", transport.OnConnectionLost.EventName);
    }

    [Fact]
    public async Task TestConnectionErrorRaisesConnectionLostWithTheError()
    {
        TaskCompletionSource<ConnectionLostEventArgs> lost = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        transport.OnConnectionLost.AddObserver(e => lost.TrySetResult(e));
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        Exception simulatedError = new("WebSocket connection dropped");

        await connection.RaiseConnectionErrorEventAsync(simulatedError);

        ConnectionLostEventArgs args = await lost.Task.WaitAsync(DeadlockDetectionTimeout, TestContext.Current.CancellationToken);
        Assert.Equal("Unexpected connection error: WebSocket connection dropped", args.Exception.Message);
        Assert.Same(simulatedError, args.Exception.InnerException);
    }

    [Fact]
    public async Task TestStoppingTheTransportDoesNotRaiseConnectionLost()
    {
        int losses = 0;
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        transport.OnConnectionLost.AddObserver(_ => losses++);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
        await connection.RaiseRemoteDisconnectedEventAsync();

        Assert.Equal(0, losses);
    }

    [Fact]
    public async Task TestConnectionLostFollowsTheMessagesReceivedBeforeTheLoss()
    {
        List<string> order = [];
        TaskCompletionSource lost = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        transport.OnUnknownMessageReceived.AddObserver(_ => order.Add("message"));
        transport.OnConnectionLost.AddObserver(_ =>
        {
            order.Add("lost");
            lost.TrySetResult();
        });
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        await connection.RaiseDataReceivedEventAsync("""{ "type": "invalid" }""");
        await connection.RaiseDataReceivedEventAsync("""{ "type": "invalid" }""");
        await connection.RaiseRemoteDisconnectedEventAsync();
        await lost.Task.WaitAsync(DeadlockDetectionTimeout, TestContext.Current.CancellationToken);

        Assert.Equal(["message", "message", "lost"], order);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestReplyBeingProcessedWhenConnectionIsLostCompletesItsCommand(bool isConnectionError)
    {
        // A browser answers browser.close and then closes the connection, so the loss can be reported before
        // the reply has been matched to its command.
        TaskCompletionSource processing = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource lost = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int unknownMessages = 0;
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            MessageProcessingStarted = () => processing.TrySetResult(),
            MessageProcessingGate = () => gate.Task,
        };
        transport.OnUnknownMessageReceived.AddObserver(_ => unknownMessages++);
        transport.OnConnectionLost.AddObserver(_ => lost.TrySetResult());
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);

        await connection.RaiseDataReceivedEventAsync($$"""{ "type": "success", "id": {{command.CommandId}}, "result": { "value": "reply" } }""");
        await processing.Task.WaitAsync(DeadlockDetectionTimeout, TestContext.Current.CancellationToken);
        if (isConnectionError)
        {
            await connection.RaiseConnectionErrorEventAsync(new InvalidOperationException("connection failed"));
        }
        else
        {
            await connection.RaiseRemoteDisconnectedEventAsync();
        }

        Assert.Equal(TransportState.Disconnecting, transport.State);
        gate.TrySetResult();
        await lost.Task.WaitAsync(DeadlockDetectionTimeout, TestContext.Current.CancellationToken);

        Assert.Null(command.ThrownException);
        Assert.True(command.TryGetResult(out CommandResult? result));
        Assert.Equal("reply", Assert.IsType<TestCommandResult>(result).Value);
        Assert.Equal(0, unknownMessages);
    }

    [Fact]
    public async Task TestConnectionLossFailsOnlyCommandsWithNoQueuedReply()
    {
        TaskCompletionSource processing = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource lost = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<string> unknownMessages = [];
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            MessageProcessingStarted = () => processing.TrySetResult(),
            MessageProcessingGate = () => gate.Task,
        };
        transport.OnUnknownMessageReceived.AddObserver(e => unknownMessages.Add(e.Message));
        transport.OnConnectionLost.AddObserver(_ => lost.TrySetResult());
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        Command succeeded = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);
        Command rejected = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);
        Command unanswered = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);

        // The first message holds the reader, so everything after it is still queued when the connection is
        // lost. Neither an unparseable message nor one with no ID identifies a command.
        await connection.RaiseDataReceivedEventAsync("""{ "type": "first" }""");
        await processing.Task.WaitAsync(DeadlockDetectionTimeout, TestContext.Current.CancellationToken);
        await connection.RaiseDataReceivedEventAsync($$"""{ "type": "success", "id": {{succeeded.CommandId}}, "result": { "value": "reply" } }""");
        await connection.RaiseDataReceivedEventAsync("not json");
        await connection.RaiseDataReceivedEventAsync("""{ "type": "success" }""");
        await connection.RaiseDataReceivedEventAsync($$"""{ "type": "error", "id": {{rejected.CommandId}}, "error": "unknown command", "message": "rejected" }""");
        Assert.Equal(4, transport.IncomingQueueDepth);
        await connection.RaiseRemoteDisconnectedEventAsync();

        // The reader is still held, so only the loss itself can have completed a command.
        Assert.True(await unanswered.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));
        Assert.IsType<WebDriverBiDiConnectionException>(unanswered.ThrownException);
        Assert.Null(succeeded.ThrownException);
        Assert.Null(rejected.ThrownException);
        Assert.Equal(2, transport.PendingCommandCount);
        Assert.Equal(4, transport.IncomingQueueDepth);

        gate.TrySetResult();
        await lost.Task.WaitAsync(DeadlockDetectionTimeout, TestContext.Current.CancellationToken);

        Assert.True(succeeded.TryGetResult(out CommandResult? result));
        Assert.False(result.IsError);
        Assert.True(rejected.TryGetResult(out CommandResult? errorResult));
        Assert.True(errorResult.IsError);
        Assert.Equal(0, transport.PendingCommandCount);
        Assert.Equal(["""{ "type": "first" }""", "not json", """{ "type": "success" }"""], unknownMessages);
    }

    [Fact]
    public async Task TestReplyThatCannotBeProcessedAfterConnectionLossFailsItsCommand()
    {
        TaskCompletionSource processing = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource lost = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            MessageProcessingStarted = () => processing.TrySetResult(),
            MessageProcessingGate = () => gate.Task,
        };
        transport.OnConnectionLost.AddObserver(_ => lost.TrySetResult());
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);

        await connection.RaiseDataReceivedEventAsync($$"""{ "type": "success", "id": {{command.CommandId}}, "result": { "value": "reply" } }""");
        await processing.Task.WaitAsync(DeadlockDetectionTimeout, TestContext.Current.CancellationToken);
        await connection.RaiseRemoteDisconnectedEventAsync();
        Assert.Null(command.ThrownException);
        gate.TrySetException(new InvalidOperationException("processing failed"));
        await lost.Task.WaitAsync(DeadlockDetectionTimeout, TestContext.Current.CancellationToken);

        // Its reply was received, so what ended it is the failure to process that, not the loss.
        Assert.IsType<WebDriverBiDiException>(command.ThrownException);
        Assert.Contains("could not be processed: processing failed", command.ThrownException.Message);
        Assert.Equal(0, transport.PendingCommandCount);
    }

    [Fact]
    public async Task TestConnectionLossIsReportedWithoutWaitingForAStuckHandler()
    {
        // The loss is reported promptly to the connection that saw it; the event follows once the handler returns.
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource handling = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource lost = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        transport.OnUnknownMessageReceived.AddObserver(async _ =>
        {
            handling.TrySetResult();
            await release.Task;
        });
        transport.OnConnectionLost.AddObserver(_ => lost.TrySetResult());
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        await connection.RaiseDataReceivedEventAsync("""{ "type": "invalid" }""");
        await handling.Task.WaitAsync(DeadlockDetectionTimeout, TestContext.Current.CancellationToken);
        await connection.RaiseRemoteDisconnectedEventAsync();
        TransportState stateWhileHandling = transport.State;
        bool lostWhileHandling = lost.Task.IsCompleted;
        release.TrySetResult();
        await lost.Task.WaitAsync(DeadlockDetectionTimeout, TestContext.Current.CancellationToken);

        Assert.Equal(TransportState.Disconnecting, stateWhileHandling);
        Assert.False(lostWhileHandling);
    }

    [Theory]
    [InlineData(ObservableEventHandlerOptions.RunHandlerSynchronously)]
    [InlineData(ObservableEventHandlerOptions.RunHandlerAsynchronously)]
    public async Task TestConnectionLostObserverCanStartAnotherTransport(ObservableEventHandlerOptions options)
    {
        TaskCompletionSource observerFinished = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await using Transport replacement = new(new TestWebSocketConnection());
        transport.OnConnectionLost.AddObserver(
            async _ =>
            {
                await replacement.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
                observerFinished.TrySetResult();
            },
            options);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        await connection.RaiseRemoteDisconnectedEventAsync();
        await observerFinished.Task.WaitAsync(DeadlockDetectionTimeout, TestContext.Current.CancellationToken);

        Assert.Equal(TransportState.Disconnected, transport.State);
        Assert.Equal(TransportState.Connected, replacement.State);
    }

    [Fact]
    public async Task TestRemoteDisconnectLogsMessage()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        LogRecorder logs = new(transport.OnLogMessage);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        await connection.RaiseRemoteDisconnectedEventAsync();

        await logs.WaitForAsync(log => log.Message.Contains("Remote end closed connection")
                   && log.Level == WebDriverBiDiLogLevel.Warn, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestRemoteDisconnectWhenNotConnectedDoesNothing()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);

        await connection.RaiseRemoteDisconnectedEventAsync();

        TestCommandParameters commandParameters = new("module.command");
        Assert.Contains("Transport must be connected", (await Assert.ThrowsAnyAsync<WebDriverBiDiConnectionException>(async () => await transport.SendCommandAsync(commandParameters, TestContext.Current.CancellationToken))).Message);
    }

    [Fact]
    public async Task TestRemoteDisconnectWhenAlreadyDisconnectedDoesNothing()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);

        await connection.RaiseRemoteDisconnectedEventAsync();

        TestCommandParameters commandParameters = new("module.command");
        Assert.Contains("Transport must be connected", (await Assert.ThrowsAnyAsync<WebDriverBiDiConnectionException>(async () => await transport.SendCommandAsync(commandParameters, TestContext.Current.CancellationToken))).Message);
    }

    [Fact]
    public async Task TestRemoteDisconnectFailsMultiplePendingCommands()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        Command command1 = await transport.SendCommandAsync(new TestCommandParameters("module.command1"), TestContext.Current.CancellationToken);
        Command command2 = await transport.SendCommandAsync(new TestCommandParameters("module.command2"), TestContext.Current.CancellationToken);

        await connection.RaiseRemoteDisconnectedEventAsync();

        await command1.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        await command2.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.IsType<WebDriverBiDiConnectionException>(command1.ThrownException);
        Assert.IsType<WebDriverBiDiConnectionException>(command2.ThrownException);
    }

    [Fact]
    public async Task TestRemoteDisconnectWhileDisconnectHoldsLockDoesNotDeadlock()
    {
        await RunDeadlockScenarioAsync(connection => connection.SignalRemoteClose());
    }

    [Fact]
    public async Task TestConnectionErrorWhileDisconnectHoldsLockDoesNotDeadlock()
    {
        await RunDeadlockScenarioAsync(connection => connection.SignalConnectionError());
    }

    [Fact]
    public async Task TestDataReceivedAfterRemoteDisconnectIsDisposedAndNotQueued()
    {
        // A remote disconnect completes the incoming message queue, so data delivered by the
        // connection afterwards must be disposed rather than queued, exactly as after an
        // explicit DisconnectAsync.
        bool eventReceived = false;
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(e =>
        {
            eventReceived = true;
            return Task.CompletedTask;
        });
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        await connection.RaiseRemoteDisconnectedEventAsync();
        Assert.Equal(0, transport.IncomingQueueDepth);

        TrackingMemoryOwner owner = new(Encoding.UTF8.GetBytes("""{"type":"event","method":"protocol.event","params":{"paramName":"paramValue"}}"""));
        await connection.RaiseDataReceivedEventAsync(owner, owner.Length);

        Assert.True(owner.IsDisposed);
        Assert.False(eventReceived);
        Assert.Equal(0, transport.IncomingQueueDepth);
    }

    [Fact]
    public async Task TestDisposeWaitsForMessageProcessingAfterConnectionLoss()
    {
        // The ending that a loss begins waits for the reader, and disposal joins it, or it would
        // tear down resources while observers are still being notified. The gate is never opened, so the
        // wait can only end by timing out - which is exactly what proves disposal waited at all.
        TaskCompletionSource processingReached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection, timeProvider)
        {
            ShutdownTimeout = TimeSpan.FromSeconds(10),
            MessageProcessingStarted = () => processingReached.TrySetResult(),
            MessageProcessingGate = () => gate.Task,
        };
        LogRecorder logMessages = new(transport.OnLogMessage);

        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        TrackingMemoryOwner owner = new(Encoding.UTF8.GetBytes("""{"type":"event","method":"protocol.event","params":{}}"""));
        await connection.RaiseDataReceivedEventAsync(owner, owner.Length);

        // The message is now held inside the processing loop, so the reader cannot complete.
        await processingReached.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        await connection.RaiseRemoteDisconnectedEventAsync();

        // The shutdown timeout is elapsed on the virtual clock as soon as disposal arms it.
        Task disposeTask = transport.DisposeAsync().AsTask();
        await timeProvider.AdvanceUntilCompletedAsync(disposeTask, transport.ShutdownTimeout + TimeSpan.FromMilliseconds(1), TestContext.Current.CancellationToken);
        await disposeTask;

        await logMessages.WaitForAsync(log => log.Message.StartsWith("Timed out waiting for message processing to complete", StringComparison.Ordinal), TestContext.Current.CancellationToken);

        gate.TrySetResult();
    }

    [Fact]
    public async Task TestDisposeReturnsOnceMessageProcessingCompletesAfterConnectionLoss()
    {
        // The companion to the timeout case: when the in-flight message finishes, disposal stops waiting and
        // completes without logging the timeout warning.
        TaskCompletionSource processingReached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection)
        {
            ShutdownTimeout = TimeSpan.FromSeconds(30),
            MessageProcessingStarted = () => processingReached.TrySetResult(),
            MessageProcessingGate = () => gate.Task,
        };
        LogRecorder logMessages = new(transport.OnLogMessage);

        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        TrackingMemoryOwner owner = new(Encoding.UTF8.GetBytes("""{"type":"event","method":"protocol.event","params":{}}"""));
        await connection.RaiseDataReceivedEventAsync(owner, owner.Length);

        await processingReached.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        await connection.RaiseRemoteDisconnectedEventAsync();

        // Release the held message, then dispose: the reader drains and disposal returns without timing out.
        gate.TrySetResult();
        await transport.DisposeAsync();

        Assert.DoesNotContain(logMessages.Messages, message => message.StartsWith("Timed out waiting for message processing to complete", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TestDisposeWaitsIndefinitelyForMessageProcessingWhenShutdownTimeoutIsInfinite()
    {
        // An unbounded ShutdownTimeout cannot be consumed by an earlier wait, so the remaining-budget
        // calculation must hand the message-processing wait an infinite timeout rather than arithmetic on
        // Timeout.InfiniteTimeSpan, which is negative and would make the wait give up at once.
        TaskCompletionSource processingReached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection)
        {
            ShutdownTimeout = Timeout.InfiniteTimeSpan,
            MessageProcessingStarted = () => processingReached.TrySetResult(),
            MessageProcessingGate = () => gate.Task,
        };
        LogRecorder logMessages = new(transport.OnLogMessage);

        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        TrackingMemoryOwner owner = new(Encoding.UTF8.GetBytes("""{"type":"event","method":"protocol.event","params":{}}"""));
        await connection.RaiseDataReceivedEventAsync(owner, owner.Length);

        await processingReached.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        await connection.RaiseRemoteDisconnectedEventAsync();

        // Disposal must still be waiting on the held message; releasing it is what lets disposal finish.
        ValueTask disposeTask = transport.DisposeAsync();
        gate.TrySetResult();
        await disposeTask.AsTask().WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.DoesNotContain(logMessages.Messages, message => message.StartsWith("Timed out waiting for message processing to complete", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestLosingTheConnectionInterruptsASendThatDoesNotFinish(bool isError)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        StallingSendConnection connection = new();
        Transport transport = new(connection);
        await transport.ConnectAsync("custom://remote", cancellationToken);
        Command pendingCommand = await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken);
        connection.IsSendStalled = true;
        Task blockedSendTask = transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken);
        await connection.SendStalled.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        connection.LoseConnection(isError);

        // The send never finishes by itself, so the loss reaches the pending command only by interrupting it.
        Assert.True(await pendingCommand.WaitForCompletionAsync(TestTimeouts.SafetyBound, cancellationToken));
        Assert.IsType<WebDriverBiDiConnectionException>(pendingCommand.ThrownException);
        await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(async () => await blockedSendTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken));
        await transport.DisposeAsync();
        Assert.Equal(TransportState.Disconnected, transport.State);
    }

    [Fact]
    public async Task TestStopDuringASendIsNotReportedAsALostConnection()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        int lossCount = 0;
        TestTimeProvider timeProvider = new();
        StallingSendConnection connection = new(timeProvider) { IsLossReportedWhenStopped = true };
        Transport transport = new(connection);
        transport.OnConnectionLost.AddObserver(_ =>
        {
            Interlocked.Increment(ref lossCount);
        });
        await transport.ConnectAsync("custom://remote", cancellationToken);
        connection.IsSendStalled = true;
        Task blockedSendTask = transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken);
        await connection.SendStalled.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        // The send may finish for one shutdown timeout, and is then interrupted.
        Task disconnectTask = transport.DisconnectAsync(cancellationToken);
        await timeProvider.AdvanceUntilCompletedAsync(disconnectTask, connection.ShutdownTimeout, cancellationToken);
        await disconnectTask;

        await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(async () => await blockedSendTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken));
        await transport.DisposeAsync();
        Assert.Equal(0, lossCount);
    }

    private static async Task RunDeadlockScenarioAsync(Action<TestReceiveLoopWebSocketConnection> endReceiveLoop)
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;

        TestReceiveLoopWebSocketConnection connection = new();
        TestTransport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", testCancellationToken);

        // End the receive loop, which reports the loss, while the disconnect stops the connection and so waits for that loop.
        connection.StopStarted = async () =>
        {
            endReceiveLoop(connection);
            await connection.ReceiveLoopTask;
        };

        Task disconnectTask = transport.DisconnectAsync(testCancellationToken);

        Task settledTask = await Task.WhenAny(disconnectTask, Task.Delay(DeadlockDetectionTimeout, testCancellationToken));
        if (settledTask != disconnectTask)
        {
            Assert.Fail(
                $"DisconnectAsync did not complete within {DeadlockDetectionTimeout.TotalSeconds} seconds; " +
                $"the transport deadlocked against the connection-loss handler (receive-loop task status: {connection.DataReceiveTaskStatusDescription}).");
        }

        // Surface any fault from the disconnect itself.
        await disconnectTask;

        // The connection was stopped exactly once (the handler must not have driven a second stop),
        // and its receive loop drained to completion rather than being abandoned.
        Assert.Equal(1, connection.StopCallCount);
        Assert.True(connection.ReceiveLoopCompleted, "The connection's receive loop should have completed once the disconnect finished.");

        // The transport is disconnected, so a follow-up command fails fast with a connection exception.
        Assert.Equal(TransportState.Disconnected, transport.State);
        TestCommandParameters commandParameters = new("module.command");
        WebDriverBiDiConnectionException exception = await Assert.ThrowsAnyAsync<WebDriverBiDiConnectionException>(
            async () => await transport.SendCommandAsync(commandParameters, testCancellationToken));
        Assert.Contains("Transport must be connected", exception.Message);

        await transport.DisposeAsync();
    }

    private sealed record ObservedLoss(ConnectionLostEventArgs Args, TransportState State);

    // A custom connection whose remote end stops reading, and which does nothing of its own to end a send.
    private sealed class StallingSendConnection : Connection
    {
        private readonly TaskCompletionSource<bool> connectionLost = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource sendStalled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool isOpen;

        public StallingSendConnection(TimeProvider? timeProvider = null)
        {
            this.TimeProvider = timeProvider ?? TimeProvider.System;
        }

        public override ConnectionKind ConnectionKind => ConnectionKind.WebSocket;

        public bool IsSendStalled { get; set; }

        public bool IsLossReportedWhenStopped { get; set; }

        public Task SendStalled => this.sendStalled.Task;

        protected override bool IsConnectionOpen => this.isOpen;

        public void LoseConnection(bool isError)
        {
            this.connectionLost.TrySetResult(isError);
        }

        protected override Task StartConnectionAsync(CancellationToken cancellationToken)
        {
            this.isOpen = true;
            return Task.CompletedTask;
        }

        protected override async Task StopConnectionAsync(CancellationToken cancellationToken)
        {
            this.isOpen = false;
            if (this.IsLossReportedWhenStopped && this.DataReceiveTask is not null)
            {
                this.LoseConnection(false);
                await this.DataReceiveTask;
            }
        }

        protected override async Task SendConnectionDataAsync(ReadOnlyMemory<byte> messageBuffer, CancellationToken cancellationToken = default)
        {
            if (this.IsSendStalled)
            {
                this.sendStalled.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
        }

        protected override async Task ReceiveDataAsync()
        {
            if (await this.connectionLost.Task)
            {
                await this.NotifyConnectionErrorObserversAsync("The connection failed", new InvalidOperationException("connection failure"));
            }
            else
            {
                await this.NotifyRemoteDisconnectedObserversAsync();
            }
        }

        protected override ValueTask DisposeAsyncCore()
        {
            return default;
        }
    }
}
