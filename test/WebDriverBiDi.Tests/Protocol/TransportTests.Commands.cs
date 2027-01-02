namespace WebDriverBiDi.Protocol;

using Newtonsoft.Json.Linq;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests of sending commands, and of matching replies to them.
/// </summary>
public partial class TransportTests
{
    [Fact]
    public async Task TestTransportCanSendCommand()
    {
        string commandName = "module.command";
        Dictionary<string, object?> expectedCommandParameters = new()
        {
            { "parameterName", "parameterValue" }
        };
        Dictionary<string, object?> expected = new()
        {
            { "id", 1 },
            { "method", commandName },
            { "params", expectedCommandParameters }
        };

        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        TestCommandParameters command = new(commandName);
        _ = await transport.SendCommandAsync(command, TestContext.Current.CancellationToken);

        Dictionary<string, object?> dataValue = JObject.Parse(connection.DataSent ?? "").ToParsedDictionary();
        Assert.Equivalent(expected, dataValue, strict: true);
    }

    [Fact]
    public async Task TestTransportCanSendCommandWithComplexParameters()
    {
        string commandName = "module.command";
        Dictionary<string, object?> expectedCommandParameters = new()
        {
            { "parameterName", "parameterValue" },
            { "complex", new object?[] { "stringValue", 1, 2.3d, true, null } }
        };
        Dictionary<string, object?> expected = new()
        {
            { "id", 1 },
            { "method", commandName },
            { "params", expectedCommandParameters }
        };

        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        TestComplexCommandParameters command = new(commandName);
        _ = await transport.SendCommandAsync(command, TestContext.Current.CancellationToken);

        Dictionary<string, object?> dataValue = JObject.Parse(connection.DataSent ?? "").ToParsedDictionary();
        Assert.Equivalent(expected, dataValue, strict: true);
    }

    [Fact]
    public async Task TestTransportCanGetResponse()
    {
        string commandName = "module.command";
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        TestCommandParameters commandParameters = new(commandName);
        Command command = await transport.SendCommandAsync(commandParameters, TestContext.Current.CancellationToken);
        Task responseTask = Task.Run(
            async () =>
            {
                string json = """
                            {
                              "type": "success",
                              "id": 1,
                              "result": {
                                "value": "response value"
                              }
                            }
                            """;
                await connection.RaiseDataReceivedEventAsync(json);
            },
            TestContext.Current.CancellationToken);
        await command.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // Awaited here so that a fault inside the Task is reported as itself rather
        // than as whichever assertion below fails first.
        await responseTask;

        bool hasResult = command.TryGetResult(out CommandResult? actualResult);
        Assert.True(hasResult);
        Assert.NotNull(actualResult);

        Assert.False(actualResult.IsError);
        Assert.IsType<TestCommandResult>(actualResult);

        TestCommandResult? convertedResult = actualResult as TestCommandResult;
        Assert.NotNull(convertedResult);
        Assert.Equal("response value", convertedResult.Value);
    }

    [Fact]
    public async Task TestTransportCanGetResponseWithAdditionalData()
    {
        string commandName = "module.command";
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        TestCommandParameters commandParameters = new(commandName);
        Command command = await transport.SendCommandAsync(commandParameters, TestContext.Current.CancellationToken);
        Task responseTask = Task.Run(
            async () =>
            {
                string json = """
                            {
                              "type": "success",
                              "id": 1,
                              "result": {
                                "value": "response value" 
                              },
                              "extraDataName": "extraDataValue"
                            }
                            """;
                await connection.RaiseDataReceivedEventAsync(json);
            },
            TestContext.Current.CancellationToken);
        await command.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // Awaited here so that a fault inside the Task is reported as itself rather
        // than as whichever assertion below fails first.
        await responseTask;

        bool hasResult = command.TryGetResult(out CommandResult? actualResult);
        Assert.True(hasResult);
        Assert.NotNull(actualResult);

        Assert.False(actualResult.IsError);
        Assert.IsType<TestCommandResult>(actualResult);

        TestCommandResult? convertedResult = actualResult as TestCommandResult;
        Assert.NotNull(convertedResult);

        // "extraDataName" sits on the envelope, so it is a response property, not payload data.
        Assert.Empty(convertedResult.AdditionalData);

        Assert.Equal("response value", convertedResult.Value);
        Assert.Single(convertedResult.AdditionalResponseProperties);
        Assert.Equal("extraDataValue", convertedResult.AdditionalResponseProperties["extraDataName"]);
    }

    [Fact]
    public async Task TestTransportCanGetErrorResponse()
    {
        string commandName = "module.command";
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        TestCommandParameters commandParameters = new(commandName);
        Command command = await transport.SendCommandAsync(commandParameters, TestContext.Current.CancellationToken);
        Task responseTask = Task.Run(
            async () =>
            {
                string json = """
                            {
                              "type": "error",
                              "id": 1,
                              "error": "unknown command",
                              "message": "This is a test error message"
                            }
                            """;
                await connection.RaiseDataReceivedEventAsync(json);
            },
            TestContext.Current.CancellationToken);
        await command.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // Awaited here so that a fault inside the Task is reported as itself rather
        // than as whichever assertion below fails first.
        await responseTask;

        bool hasResult = command.TryGetResult(out CommandResult? actualResult);
        Assert.True(hasResult);
        Assert.NotNull(actualResult);

        Assert.True(actualResult.IsError);
        Assert.IsType<ErrorResult>(actualResult);

        ErrorResult? convertedResponse = actualResult as ErrorResult;
        Assert.NotNull(convertedResponse);

        Assert.Equal("unknown command", convertedResponse.ErrorType);
        Assert.Equal(ErrorCode.UnknownCommand, convertedResponse.ErrorCode);
        Assert.Equal("This is a test error message", convertedResponse.ErrorMessage);
        Assert.Null(convertedResponse.StackTrace);
    }

    [Fact]
    public async Task TestTransportCompletesCommandOnMalformedErrorResponse()
    {
        string commandName = "module.command";
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        TestCommandParameters commandParameters = new(commandName);
        Command command = await transport.SendCommandAsync(commandParameters, TestContext.Current.CancellationToken);
        Task responseTask = Task.Run(
            async () =>
            {
                // The required "message" field is absent, so the typed error deserialization throws.
                string json = """
                            {
                              "type": "error",
                              "id": 1,
                              "error": "unknown command"
                            }
                            """;
                await connection.RaiseDataReceivedEventAsync(json);
            },
            TestContext.Current.CancellationToken);
        bool commandCompleted = await command.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.True(commandCompleted);

        // Awaited here, where the wait above has already proved the producer delivered, so that a
        // fault inside it is reported as itself rather than as whichever assertion below fails first.
        await responseTask;

        Assert.IsType<WebDriverBiDiSerializationException>(command.ThrownException);
        Assert.Contains("Error response for command 1 contained incorrect JSON for protocol error", command.ThrownException.Message);
    }

    [Fact]
    public async Task TestTransportGetResponseWithThrownException()
    {
        string commandName = "module.command";
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        TestCommandParameters commandParameters = new(commandName);
        Command command = await transport.SendCommandAsync(commandParameters, TestContext.Current.CancellationToken);
        Task responseTask = Task.Run(
            async () =>
            {
                string json = """
                            {
                              "type": "success",
                              "id": 1, 
                              "noResult": {
                                "invalid": "unknown command",
                                "message": "This is a test error message"
                              }
                            }
                            """;
                await connection.RaiseDataReceivedEventAsync(json);
            },
            TestContext.Current.CancellationToken);
        await command.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // Awaited here, where the wait above has already proved the producer delivered, so that a
        // fault inside it is reported as itself rather than as whichever assertion below fails first.
        await responseTask;

        Assert.IsType<WebDriverBiDiSerializationException>(command.ThrownException);
        Assert.Contains("Response did not contain properly formed JSON for response type", command.ThrownException.Message);
    }

    [Fact]
    public async Task TestSendingWithNullParametersThrows()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);

        await Assert.ThrowsAnyAsync<ArgumentNullException>(async () => await transport.SendCommandAsync(null!, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TestTransportCannotSendCommandWithoutConnection()
    {
        string commandName = "module.command";
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);

        TestCommandParameters commandParameters = new(commandName);
        Assert.Contains("Transport must be connected to a remote end to execute commands.", (await Assert.ThrowsAnyAsync<WebDriverBiDiConnectionException>(async () => await transport.SendCommandAsync(commandParameters, TestContext.Current.CancellationToken))).Message);
    }

    [Fact]
    public async Task TestTransportLeavesCommandResultAndThrownExceptionNullWithoutResponse()
    {
        string commandName = "module.command";
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        TestCommandParameters commandParameters = new(commandName);
        Command command = await transport.SendCommandAsync(commandParameters, TestContext.Current.CancellationToken);
        bool hasResult = command.TryGetResult(out CommandResult? commandResult);

        Assert.False(hasResult);
        Assert.Null(commandResult);
        Assert.Null(command.ThrownException);
    }

    [Fact]
    public async Task TestSendCommandExceptionRollsBackPendingCommandState()
    {
        TestWebSocketConnection connection = new()
        {
            SendWebSocketDataOverride = _ => throw new InvalidOperationException("Simulated send failure"),
        };
        await using TestTransport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        TestCommandParameters commandParameters = new("module.command");
        Assert.Contains("Simulated send failure", (await Assert.ThrowsAnyAsync<InvalidOperationException>(async () => await transport.SendCommandAsync(commandParameters, TestContext.Current.CancellationToken))).Message);

        Assert.Equal(0, transport.TestPendingCommandCount);
    }

    [Fact]
    public async Task TestSendCommandCancellationRollsBackPendingCommandState()
    {
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenSource cancellationTokenSource = new();
        TestWebSocketConnection connection = new()
        {
            SendWebSocketDataOverride = async _ =>
            {
                taskCompletionSource.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationTokenSource.Token);
            },
        };
        TestTransport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        TestCommandParameters commandParameters = new("module.command");
        Task<Command> sendTask = transport.SendCommandAsync(commandParameters, cancellationTokenSource.Token);
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        cancellationTokenSource.Cancel();

        // The write is never given the caller's token, so a write that is canceled has failed.
        await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(async () => await sendTask);

        Assert.Equal(0, transport.TestPendingCommandCount);
    }

    [Fact]
    public async Task TestCancelingSendEndsItsWaitForTerminatedSessionToEnd()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource handlerReached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseHandler = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection) { EventHandlerExceptionBehavior = TransportErrorBehavior.Terminate };
        transport.RegisterEventMessage<TestEventArgs>("failing.event");
        transport.RegisterEventMessage<TestEventArgs>("waiting.event");
        transport.OnEventReceived.AddObserver(async e =>
        {
            if (e.EventName == "failing.event")
            {
                throw new InvalidOperationException("handler failure");
            }

            handlerReached.TrySetResult();
            await releaseHandler.Task;
        });
        await transport.ConnectAsync("ws://localhost:5555", testCancellationToken);
        await connection.RaiseDataReceivedEventAsync("""{"type":"event","method":"failing.event","params":{"paramName":"paramValue"}}""");
        await connection.RaiseDataReceivedEventAsync("""{"type":"event","method":"waiting.event","params":{"paramName":"paramValue"}}""");
        await handlerReached.Task.WaitAsync(DeadlockDetectionTimeout, testCancellationToken);

        try
        {
            // The send ends the session, which waits for the second handler.
            using CancellationTokenSource sendTokenSource = new();
            Task<Command> sendTask = transport.SendCommandAsync(new TestCommandParameters("module.command"), sendTokenSource.Token);
            sendTokenSource.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await sendTask.WaitAsync(DeadlockDetectionTimeout, testCancellationToken));
        }
        finally
        {
            releaseHandler.TrySetResult();
        }

        WebDriverBiDiException exception = await Assert.ThrowsAsync<WebDriverBiDiException>(async () => await transport.SendCommandAsync(new TestCommandParameters("module.command"), testCancellationToken));
        Assert.IsType<InvalidOperationException>(exception.InnerException);
    }

    [Fact]
    public async Task TestTransportTracksCommandId()
    {
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        Assert.Equal(0, transport.LastTestCommandId);

        string commandName = "module.command";
        TestCommandParameters commandParameters = new(commandName);
        Command command = await transport.SendCommandAsync(commandParameters, TestContext.Current.CancellationToken);
        Task responseTask = Task.Run(
            async () =>
            {
                string json = """
                            {
                                "type": "success",
                                "id": 1,
                                "result": {
                                "value": "response value"
                                }
                            }
                            """;
                await connection.RaiseDataReceivedEventAsync(json);
            },
            TestContext.Current.CancellationToken);
        await command.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // Awaited here so that a fault inside the Task is reported as itself rather
        // than as whichever assertion below fails first.
        await responseTask;

        Assert.Equal(1, transport.LastTestCommandId);
    }

    [Fact]
    public async Task TestTransportPendingCommandCountIsZeroBeforeConnect()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);

        // Documented behavior: reads before ConnectAsync return zero rather than throw.
        Assert.Equal(0, transport.PendingCommandCount);
    }

    [Fact]
    public async Task TestTransportPendingCommandCountReflectsSentCommands()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        Assert.Equal(0, transport.PendingCommandCount);

        Command firstCommand = await transport.SendCommandAsync(new TestCommandParameters("module.first"), TestContext.Current.CancellationToken);
        Assert.Equal(1, transport.PendingCommandCount);

        Command secondCommand = await transport.SendCommandAsync(new TestCommandParameters("module.second"), TestContext.Current.CancellationToken);
        Assert.Equal(2, transport.PendingCommandCount);

        // Complete the first command by delivering its matching success response.
        string firstResponseJson = $$$"""{"type":"success","id":{{{firstCommand.CommandId}}},"result":{"parameterName":"parameterValue"}}""";
        await connection.RaiseDataReceivedEventAsync(firstResponseJson);
        await firstCommand.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Equal(1, transport.PendingCommandCount);

        // Complete the second command similarly.
        string secondResponseJson = $$$"""{"type":"success","id":{{{secondCommand.CommandId}}},"result":{"parameterName":"parameterValue"}}""";
        await connection.RaiseDataReceivedEventAsync(secondResponseJson);
        await secondCommand.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Equal(0, transport.PendingCommandCount);
    }

    [Fact]
    public async Task TestTransportPendingCommandCountIsZeroAfterDisconnect()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        // Send a command and do not deliver a response, so it sits in the pending collection.
        _ = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);
        Assert.Equal(1, transport.PendingCommandCount);

        // DisconnectAsync closes and clears the pending command collection; the property
        // must reflect the cleared state and must not throw post-disconnect.
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
        Assert.Equal(0, transport.PendingCommandCount);
    }

    [Fact]
    public async Task TestCancelCommandRemovesFromPendingAndCancelsCommand()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);
        Assert.False(command.IsCanceled);

        transport.CancelCommand(command);
        bool hasResult = command.TryGetResult(out CommandResult? commandResult);

        Assert.True(command.IsCanceled);
        Assert.False(hasResult);
        Assert.Null(commandResult);
    }

    [Fact]
    public async Task TestCancelCommandIsIdempotent()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);
        transport.CancelCommand(command);
        transport.CancelCommand(command);
    }

    [Fact]
    public async Task TestCancelCommandPreventsLateResponseFromSettingResult()
    {
        TaskCompletionSource discardedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);

        // This test asserts on Debug or Trace messages, which the default minimum level excludes.
        transport.LogLevel = WebDriverBiDiLogLevel.Trace;
        transport.OnLogMessage.AddObserver(e =>
        {
            if (e.Message.Contains("Discarding late response"))
            {
                discardedTaskCompletionSource.TrySetResult();
            }
        });
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken: TestContext.Current.CancellationToken);
        transport.CancelCommand(command);

        string responseJson = $$$"""{"type":"success","id":{{{command.CommandId}}},"result":{"parameterName":"parameterValue"}}""";
        await connection.RaiseDataReceivedEventAsync(responseJson);
        await discardedTaskCompletionSource.Task.WaitAsync(DeadlockDetectionTimeout, TestContext.Current.CancellationToken);

        bool hasResult = command.TryGetResult(out CommandResult? commandResult);

        Assert.True(command.IsCanceled);
        Assert.False(hasResult);
        Assert.Null(commandResult);
    }

    [Fact]
    public async Task TestSendCommandAsyncThrowsWhenCancellationTokenIsCanceled()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        using CancellationTokenSource cts = new();
        cts.Cancel();

        TestCommandParameters commandParameters = new("module.command");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await transport.SendCommandAsync(commandParameters, cts.Token));
    }

    /// <summary>
    /// The caller's token does not reach the socket write through the connection's real send path, so a caller
    /// who gives up on a command once its write has begun leaves the write to complete, and the session, with
    /// every other command using it, survives. The command is sent and awaits its response like any other.
    /// </summary>
    [Fact]
    public async Task TestSendCommandCallerCancellationDoesNotCancelWriteInProgress()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;

        // The write is held open until released, and only then observes its token, so the token can be
        // inspected while the send is under way, and a failure cannot leave the write blocked.
        TaskCompletionSource<CancellationToken> writeEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseWrite = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestReceiveLoopWebSocketConnection connection = new()
        {
            WriteHandler = async cancellationToken =>
            {
                writeEntered.TrySetResult(cancellationToken);
                await releaseWrite.Task;
                cancellationToken.ThrowIfCancellationRequested();
            },
        };
        await using TestTransport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", testCancellationToken);

        using CancellationTokenSource callerTokenSource = new();
        Task<Command> sendTask = transport.SendCommandAsync(new TestCommandParameters("module.command"), callerTokenSource.Token);
        CancellationToken writeToken = await writeEntered.Task.WaitAsync(DeadlockDetectionTimeout, testCancellationToken);
        try
        {
            callerTokenSource.Cancel();
            Assert.False(writeToken.IsCancellationRequested, "Canceling the caller's token canceled the write in progress.");
        }
        finally
        {
            releaseWrite.TrySetResult();
        }

        Command command = await sendTask;
        Assert.Equal(1, transport.TestPendingCommandCount);
        Assert.Equal(TransportState.Connected, transport.State);
        Assert.True(connection.IsActive);
        Assert.False(command.IsCanceled);
    }

    [Fact]
    public async Task TestLateSuccessResponseForCanceledCommandIsDiscarded()
    {
        // A response that arrives after the local end stopped waiting for the command (here,
        // because it timed out) is not an unknown message. Under Terminate behavior it must
        // neither raise OnUnknownMessageReceived nor terminate the transport.
        TaskCompletionSource discardedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool unknownMessageReceived = false;
        LogMessageEventArgs? discardLog = null;
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection)
        {
            UnknownMessageBehavior = TransportErrorBehavior.Terminate,
        };
        // This test asserts on Debug or Trace messages, which the default minimum level excludes.
        transport.LogLevel = WebDriverBiDiLogLevel.Trace;
        transport.OnUnknownMessageReceived.AddObserver(e => unknownMessageReceived = true);
        transport.OnLogMessage.AddObserver(e =>
        {
            if (e.Message.Contains("Discarding late response"))
            {
                discardLog = e;
                discardedTaskCompletionSource.TrySetResult();
            }
        });
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);
        Assert.True(transport.CancelCommand(command, CommandCancellationReason.TimedOut));
        Assert.False(transport.CancelCommand(command, CommandCancellationReason.TimedOut));
        Assert.Equal(0, transport.PendingCommandCount);

        await connection.RaiseDataReceivedEventAsync($$$"""{"type":"success","id":{{{command.CommandId}}},"result":{"parameterName":"parameterValue"}}""");
        await discardedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.False(unknownMessageReceived);
        Assert.True(command.IsCanceled);
        Assert.False(command.TryGetResult(out _));
        Assert.NotNull(discardLog);
        Assert.Equal(WebDriverBiDiLogLevel.Debug, discardLog.Level);
        Assert.Contains("'module.command'", discardLog.Message);
        Assert.Contains($"(command ID: {command.CommandId})", discardLog.Message);
        Assert.Contains("(TimedOut)", discardLog.Message);

        // The transport was not terminated: sending another command succeeds.
        Command nextCommand = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);
        Assert.NotEqual(command.CommandId, nextCommand.CommandId);
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestLateErrorResponseForCanceledCommandIsDiscarded()
    {
        TaskCompletionSource discardedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool errorEventReceived = false;
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection)
        {
            UnexpectedErrorBehavior = TransportErrorBehavior.Terminate,
        };
        // This test asserts on Debug or Trace messages, which the default minimum level excludes.
        transport.LogLevel = WebDriverBiDiLogLevel.Trace;
        transport.OnUnexpectedErrorReceived.AddObserver(e => errorEventReceived = true);
        transport.OnLogMessage.AddObserver(e =>
        {
            if (e.Message.Contains("Discarding late response") && e.Message.Contains("(Canceled)"))
            {
                discardedTaskCompletionSource.TrySetResult();
            }
        });
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);
        transport.CancelCommand(command);

        await connection.RaiseDataReceivedEventAsync($$$"""{"type":"error","id":{{{command.CommandId}}},"error":"unknown error","message":"late error"}""");
        await discardedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.False(errorEventReceived);
        Assert.True(command.IsCanceled);

        // The transport was not terminated: sending another command succeeds.
        await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public void TestMaxTrackedCanceledCommandsDefaultValue()
    {
        Transport transport = new(new TestWebSocketConnection());
        Assert.Equal(PendingCommandCollection.DefaultMaxTrackedCanceledCommands, transport.MaxTrackedCanceledCommands);
    }

    [Fact]
    public async Task TestMaxTrackedCanceledCommandsIsReachableThroughDriverConfiguration()
    {
        TestTransport transport = new(new TestWebSocketConnection());
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);

        driver.TransportConfiguration.MaxTrackedCanceledCommands = 7;

        Assert.Equal(7u, transport.MaxTrackedCanceledCommands);
        Assert.Equal(7u, driver.TransportConfiguration.MaxTrackedCanceledCommands);
    }

    [Fact]
    public async Task TestMaxTrackedCanceledCommandsTakesEffectAtTheConnect()
    {
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection) { MaxTrackedCanceledCommands = 3 };
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        Assert.Equal(3u, transport.TestMaxTrackedCanceledCommands);

        // A change made while connected leaves the session in progress as it is.
        transport.MaxTrackedCanceledCommands = 5;
        Assert.Equal(3u, transport.TestMaxTrackedCanceledCommands);
    }

    [Fact]
    public async Task TestLateResponseForForgottenCanceledCommandIsUnknownMessage()
    {
        // With a tracker capacity of one, canceling a second command forgets the first, so a
        // response for the first is indistinguishable from a foreign message and is reported
        // through the unknown-message pipeline, exactly as before tracking existed.
        TaskCompletionSource unknownTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        string? unknownMessage = null;
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection)
        {
            MaxTrackedCanceledCommands = 1,
        };
        transport.OnUnknownMessageReceived.AddObserver(e =>
        {
            unknownMessage = e.Message;
            unknownTaskCompletionSource.TrySetResult();
        });
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        Command first = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);
        Command second = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);
        transport.CancelCommand(first, CommandCancellationReason.TimedOut);
        transport.CancelCommand(second, CommandCancellationReason.TimedOut);

        await connection.RaiseDataReceivedEventAsync($$$"""{"type":"success","id":{{{first.CommandId}}},"result":{"parameterName":"parameterValue"}}""");
        await unknownTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.NotNull(unknownMessage);
        Assert.Contains($"\"id\":{first.CommandId}", unknownMessage);
        Assert.True(first.IsCanceled);
        Assert.True(second.IsCanceled);
        Assert.False(first.TryGetResult(out _));
        Assert.Equal(0, transport.PendingCommandCount);
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestErrorResponseExposesEnvelopeExtensionData()
    {
        // The same vendor member is read from AdditionalResponseProperties whether the command succeeded or failed.
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", cancellationToken);
        Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken);

        await connection.RaiseDataReceivedEventAsync($$"""{ "type": "error", "id": {{command.CommandId}}, "error": "unknown error", "message": "error message", "goog:channel": "channelValue" }""");

        Assert.True(await command.WaitForCompletionAsync(TestTimeouts.SafetyBound, cancellationToken));
        Assert.True(command.TryGetResult(out CommandResult? result));
        ErrorResult errorResult = Assert.IsType<ErrorResult>(result);
        Assert.Equal("channelValue", errorResult.AdditionalResponseProperties["goog:channel"]);
        Assert.Empty(errorResult.AdditionalData);
        await transport.DisconnectAsync(cancellationToken);
    }

    [Fact]
    public async Task TestSendCommandFailsWhenDisconnectedWhileItIsBeingSerialized()
    {
        // The state is checked again as the command is recorded.
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        bool disconnectTriggered = false;
        transport.CommandSerializing = () =>
        {
            disconnectTriggered = true;
            transport.DisconnectAsync(TestContext.Current.CancellationToken).GetAwaiter().GetResult();
        };

        WebDriverBiDiConnectionException exception = await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(
            async () => await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken));
        Assert.Contains("Transport must be connected", exception.Message);
        Assert.True(disconnectTriggered);
        Assert.Equal(0, transport.PendingCommandCount);
    }

    [Theory]
    [Trait("Rule", "T-36")]
    [InlineData(Operation.Stop)]
    [InlineData(Operation.Dispose)]
    public async Task TestACommandWhoseSessionEndsWhileItIsSerializedIsNotSent(Operation operation)
    {
        Task<Exception?>? endTask = null;
        ScriptedConnection connection = new();
        ScriptedTransport transport = new(connection);
        transport.OnSerialize = () => endTask = PerformAsync(transport, connection, operation);
        await transport.ConnectAsync(Url, TestToken);

        Exception? exception = await PerformAsync(transport, connection, Operation.Send);

        Assert.IsType(operation == Operation.Dispose ? typeof(ObjectDisposedException) : typeof(WebDriverBiDiConnectionException), exception);
        Assert.NotNull(endTask);
        await WithinBoundAsync(endTask);
        Assert.DoesNotContain("SendConnectionDataAsync", connection.Calls);
        await transport.DisposeAsync();
    }

    [Fact]
    [Trait("Rule", "T-37")]
    [Trait("Rule", "T-51")]
    public async Task TestACommandThatCannotBeSerializedFailsAlone()
    {
        ScriptedConnection connection = new();
        await using ScriptedTransport transport = new(connection) { OnSerialize = () => throw new TimeZoneNotFoundException("Simulated failure") };
        await transport.ConnectAsync(Url, TestToken);

        Assert.IsType<TimeZoneNotFoundException>(await PerformAsync(transport, connection, Operation.Send));

        Assert.DoesNotContain("SendConnectionDataAsync", connection.Calls);
        Assert.Equal(0, transport.PendingCommandCount);
        transport.OnSerialize = null;
        Assert.Null(await PerformAsync(transport, connection, Operation.Send));
        Assert.Equal(TransportState.Connected, transport.State);
    }

    [Theory]
    [Trait("Rule", "T-40")]
    [InlineData(Operation.Stop, "The session was stopped")]
    [InlineData(Operation.Dispose, "The session was ended by disposal")]
    [InlineData(Operation.RemoteDisconnect, "Remote end closed the connection")]
    [InlineData(Operation.ConnectionError, "Unexpected connection error: Simulated loss")]
    public async Task TestACommandSaysHowTheSessionEndedIt(Operation operation, string expectedCause)
    {
        // One command has no reply. The other's is behind a message whose handler does not return in time.
        TestTimeProvider timeProvider = new();
        Gate handler = new();
        List<long> commandIds = [];
        ScriptedConnection connection = new();
        ScriptedTransport transport = new(connection, timeProvider);
        connection.OnSend = (data, _) =>
        {
            commandIds.Add(commandIds.Count + 1);
            return Task.CompletedTask;
        };
        BiDiDriver driver = new(Timeout.InfiniteTimeSpan, transport);
        driver.OnUnknownMessageReceived.AddObserver(_ => handler.PassAsync());
        await driver.StartAsync(Url, TestToken);
        Task<TestCommandResult> answered = driver.ExecuteCommandAsync(new TestCommandParameters("module.answered"), cancellationToken: TestToken);
        Task<TestCommandResult> unanswered = driver.ExecuteCommandAsync(new TestCommandParameters("module.unanswered"), cancellationToken: TestToken);
        Assert.Equal(2, commandIds.Count);
        await DeliverAsync(connection, UnknownJson);
        await handler.Reached;
        await DeliverAsync(connection, """{ "type": "success", "id": 1, "result": { "value": "reply" } }""");

        Task<Exception?> endTask = PerformAsync(transport, connection, operation);
        Exception? unansweredException = await Record.ExceptionAsync(() => WithinBoundAsync(unanswered));
        Assert.False(answered.IsCompleted);
        await timeProvider.AdvanceUntilCompletedAsync(answered, transport.ShutdownTimeout, TestToken);
        Exception? answeredException = await Record.ExceptionAsync(() => answered);

        bool isLoss = operation is Operation.RemoteDisconnect or Operation.ConnectionError;
        Assert.IsType(isLoss ? typeof(WebDriverBiDiConnectionException) : typeof(WebDriverBiDiException), unansweredException);
        Assert.IsType(isLoss ? typeof(WebDriverBiDiConnectionException) : typeof(WebDriverBiDiException), answeredException);
        Assert.Equal($"{expectedCause}; command module.unanswered with id 2 ended before its reply was received", unansweredException.Message);
        Assert.Equal($"{expectedCause}; command module.answered with id 1 ended after its reply was received, but before that was processed", answeredException.Message);
        handler.Open();
        await WithinBoundAsync(endTask);
        await timeProvider.AdvanceUntilCompletedAsync(driver.DisposeAsync().AsTask(), transport.ShutdownTimeout, TestToken);
    }

    [Fact]
    [Trait("Rule", "T-28")]
    [Trait("Rule", "T-51")]
    public async Task TestAReplyThatAnOverrideFailsToProcessFailsItsCommandOnly()
    {
        bool isFailing = true;
        ScriptedConnection connection = new();
        await using ScriptedTransport transport = new(connection)
        {
            OnProcess = _ => isFailing ? throw new InvalidOperationException("Simulated failure") : Task.CompletedTask,
        };
        await transport.ConnectAsync(Url, TestToken);
        Command failed = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestToken);
        Command succeeded = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestToken);

        TrackingMemoryOwner failedReply = await DeliverAsync(connection, $$"""{ "type": "success", "id": {{failed.CommandId}}, "result": { "value": "reply" } }""");
        Assert.True(await failed.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestToken));
        isFailing = false;
        await DeliverAsync(connection, $$"""{ "type": "success", "id": {{succeeded.CommandId}}, "result": { "value": "reply" } }""");
        Assert.True(await succeeded.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestToken));

        Assert.Equal("Simulated failure", Assert.IsType<WebDriverBiDiException>(failed.ThrownException).InnerException?.Message);
        Assert.True(succeeded.TryGetResult(out _));
        Assert.True(failedReply.IsDisposed);
    }

    [Fact]
    [Trait("Rule", "T-35")]
    public async Task TestACommandCanceledAsItsReplyIsReadStaysCanceled()
    {
        ScriptedConnection connection = new();
        await using ScriptedTransport transport = new(connection);
        LogRecorder warnings = new(transport.OnLogMessage, entry => entry.Level == WebDriverBiDiLogLevel.Warn);
        await transport.ConnectAsync(Url, TestToken);
        Command command = await transport.SendCommandAsync(new HookedResultCommandParameters(), TestToken);
        string key = HookedResult.AddHook(() => transport.CancelCommand(command));

        await DeliverAsync(connection, $$"""{ "type": "success", "id": {{command.CommandId}}, "result": { "value": "{{key}}" } }""");
        await transport.DisconnectAsync(TestToken);

        Assert.True(command.IsCanceled);
        Assert.False(command.TryGetResult(out _));
        Assert.Empty(warnings);
    }

    [Fact]
    [Trait("Rule", "T-39")]
    public async Task TestCommandIdsAreNeverReused()
    {
        const int SenderCount = 20;
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestReportingConnection connection = new() { StartBarrier = Task.FromException(new InvalidOperationException("Simulated start failure")) };
        await using Transport transport = new(connection);
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await transport.ConnectAsync(Url, cancellationToken));
        connection.StartBarrier = null;
        await transport.ConnectAsync(Url, cancellationToken);

        // A command that is over must not free its identifier, which a late reply would still carry.
        Command canceledCommand = await transport.SendCommandAsync(new TestCommandParameters("module.canceled"), cancellationToken);
        transport.CancelCommand(canceledCommand);
        Command[] commands = await Task.WhenAll(Enumerable.Range(0, SenderCount).Select(_ => Task.Run(() => transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken), cancellationToken)));

        Assert.Equal(SenderCount + 1, commands.Append(canceledCommand).Select(command => command.CommandId).Distinct().Count());
    }

    private sealed class HookedResultCommandParameters : CommandParameters<HookedResult>
    {
        public override string MethodName => "module.command";
    }
}
