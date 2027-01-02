namespace WebDriverBiDi.Protocol;

using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests of what the transport logs, and of log handlers that call the transport.
/// </summary>
public partial class TransportTests
{
    [Fact]
    public async Task TestTransportLogsCommands()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);

        // Add the log observer after the connect to prevent capturing connection diagnostic messages.
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        LogRecorder logs = new(transport.OnLogMessage);
        await connection.RaiseLogMessageEventAsync("test log message", WebDriverBiDiLogLevel.Warn);
        await logs.FlushAsync(connection.RaiseLogMessageEventAsync, TestContext.Current.CancellationToken);
        LogMessageEventArgs log = Assert.Single(logs);

        Assert.Equal("test log message", log.Message);
        Assert.Equal(WebDriverBiDiLogLevel.Warn, log.Level);
    }

    [Fact]
    public async Task TestTransportLogsSuccessfulCommandResponses()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        // This test asserts on Debug or Trace messages, which the default minimum level excludes.
        transport.LogLevel = WebDriverBiDiLogLevel.Trace;

        // Add the log observer after the connect to prevent capturing connection diagnostic messages.
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        LogRecorder recorder = new(transport.OnLogMessage);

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

        bool hasResult = command.TryGetResult(out CommandResult? actualResult);
        Assert.True(hasResult);
        Assert.NotNull(actualResult);

        Assert.False(actualResult.IsError);
        Assert.IsType<TestCommandResult>(actualResult);

        TestCommandResult? convertedResult = actualResult as TestCommandResult;
        Assert.NotNull(convertedResult);
        Assert.Equal("response value", convertedResult.Value);
        await recorder.WaitForAsync(log => log.Message.Contains("Received result for command"), TestContext.Current.CancellationToken);

        // At Trace, the connection logs the message it sends and the one it receives. The transport's own command
        // messages bracket those entries.
        LogMessageEventArgs[] logs = [.. recorder];
        Assert.Equal(4, logs.Length);
        Assert.Contains("Sending command data for command", logs[0].Message);
        Assert.Equal(WebDriverBiDiLogLevel.Debug, logs[0].Level);
        Assert.Equal(Transport.LoggerComponentName, logs[0].ComponentName);
        Assert.StartsWith("SEND >>> ", logs[1].Message, StringComparison.Ordinal);
        Assert.Equal(WebDriverBiDiLogLevel.Trace, logs[1].Level);
        Assert.Equal(Connection.LoggerComponentName, logs[1].ComponentName);
        Assert.StartsWith("RECV <<< ", logs[2].Message, StringComparison.Ordinal);
        Assert.Equal(WebDriverBiDiLogLevel.Trace, logs[2].Level);
        Assert.Equal(Connection.LoggerComponentName, logs[2].ComponentName);
        Assert.Contains("Received result for command", logs[3].Message);
        Assert.Equal(WebDriverBiDiLogLevel.Debug, logs[3].Level);
        Assert.Equal(Transport.LoggerComponentName, logs[3].ComponentName);
    }

    [Fact]
    public async Task TestSynchronousLogObserverCanReenterTransportWithoutDeadlock()
    {
        // No log message is delivered by the operation that logs it, so a synchronous log observer that
        // re-enters the transport (here, by sending another command) can acquire the connection lock. Were
        // the observer run by a send holding that lock, the re-entrant send would wait for its own caller,
        // and the bounded waits below would time out.
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        // This test asserts on Debug or Trace messages, which the default minimum level excludes.
        transport.LogLevel = WebDriverBiDiLogLevel.Trace;
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        int reentrantSendCount = 0;
        TaskCompletionSource<Command> reentrantCommandSent = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.OnLogMessage.AddObserver(async e =>
        {
            // Re-enter exactly once: each send emits its own "Sending command data" notification, which
            // would otherwise fire this observer again without bound.
            if (e.Message.Contains("Sending command data") && Interlocked.Increment(ref reentrantSendCount) == 1)
            {
                reentrantCommandSent.TrySetResult(await transport.SendCommandAsync(new TestCommandParameters("module.reentrant"), TestContext.Current.CancellationToken));
            }
        });

        Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken).WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.NotNull(command);
        Command reentrantCommand = await reentrantCommandSent.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Equal("module.reentrant", reentrantCommand.CommandName);
    }

    [Fact]
    public async Task TestTransportLogsMalformedJsonMessages()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        LogRecorder errors = new(transport.OnLogMessage, e => e.ComponentName == Transport.LoggerComponentName && e.Level == WebDriverBiDiLogLevel.Error);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        await connection.RaiseDataReceivedEventAsync("{ { }");

        // Disconnecting waits for the message to be processed, and for what it logs to be delivered.
        await transport.DisconnectAsync(TestContext.Current.CancellationToken);
        Assert.Contains("Unexpected error parsing JSON message", Assert.Single(errors).Message);
    }

    [Fact]
    [Trait("Rule", "E-46")]
    [Trait("Rule", "E-48")]
    public async Task TestSynchronousLogObserverOfTheTrafficOfASendCanSendACommandAndWaitForItsResult()
    {
        // The transport holds the connection lock while the connection logs the "SEND >>>" message. The
        // observer of it is called by the log's own queue, so neither the command it sends nor its wait for
        // the result holds up the send that was logged. The virtual clock never advances, so nothing here
        // can succeed by timing out.
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection, new TestTimeProvider());
        await transport.ConnectAsync("ws://localhost:5555", cancellationToken);

        // Route the send through the real Connection.SendDataAsync so that it logs the traffic message,
        // while keeping the connection off an actual socket.
        connection.BypassStart = false;
        connection.IsConnectionOpenOverride = () => true;
        transport.LogLevel = WebDriverBiDiLogLevel.Trace;

        int nestedSendAttempts = 0;
        TaskCompletionSource<Command> nestedCommandSent = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource nestedCommandAnswered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.OnLogMessage.AddObserver(async e =>
        {
            if (e.Message.StartsWith("SEND >>>", StringComparison.Ordinal) && Interlocked.Increment(ref nestedSendAttempts) == 1)
            {
                Command nestedCommand = await transport.SendCommandAsync(new TestCommandParameters("module.nestedCommand"), cancellationToken);
                nestedCommandSent.TrySetResult(nestedCommand);
                await nestedCommand.WaitForCompletionAsync(TestTimeouts.SafetyBound, cancellationToken);
                nestedCommandAnswered.TrySetResult();
            }
        });

        Command outerCommand = await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken).WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        Assert.Equal("module.command", outerCommand.CommandName);

        Command sentNestedCommand = await nestedCommandSent.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        await connection.RaiseDataReceivedEventAsync($$"""{ "type": "success", "id": {{sentNestedCommand.CommandId}}, "result": { "value": "answer" } }""");
        await nestedCommandAnswered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        Assert.True(sentNestedCommand.TryGetResult(out CommandResult? result));
        Assert.Equal("answer", Assert.IsType<TestCommandResult>(result).Value);
    }

    [Fact]
    public async Task TestDisposeForwardsWhatTheConnectionLogsDuringItsDisposal()
    {
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TestReceiveLoopWebSocketConnection connection = new();
        TestTransport transport = new(connection);
        LogRecorder messages = new(transport.OnLogMessage);

        // Started by the test and never adopted by the transport, so the connection is closed by its own disposal.
        await connection.StartAsync("ws://localhost:5555", testCancellationToken);
        await transport.DisposeAsync();

        await messages.WaitForAsync("Closing WebSocket connection", testCancellationToken);
        Assert.Equal(0, connection.OnLogMessage.CurrentObserverCount);
    }

    [Fact]
    public void TestTransportIsLogLevelEnabledFollowsTheSharedLevel()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);

        // The transport always has an observer once a driver wraps it, so the level is what decides.
        transport.OnLogMessage.AddObserver(e => Task.CompletedTask);
        Assert.False(transport.IsLogLevelEnabled(WebDriverBiDiLogLevel.Debug));
        Assert.True(transport.IsLogLevelEnabled(WebDriverBiDiLogLevel.Info));

        connection.LogLevel = WebDriverBiDiLogLevel.Debug;
        Assert.True(transport.IsLogLevelEnabled(WebDriverBiDiLogLevel.Debug));
    }

    [Fact]
    public async Task TestTransportLogsAnErrorResponseForACommandAtDebugLevel()
    {
        TaskCompletionSource logged = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<LogMessageEventArgs> logs = [];
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        transport.LogLevel = WebDriverBiDiLogLevel.Debug;
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        transport.OnLogMessage.AddObserver(e =>
        {
            logs.Add(e);
            if (e.Message.Contains("Received error response"))
            {
                logged.TrySetResult();
            }

            return Task.CompletedTask;
        });

        Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);
        string json = """
                      {
                        "type": "error",
                        "id": 1,
                        "error": "unknown command",
                        "message": "This is a test error message"
                      }
                      """;
        await connection.RaiseDataReceivedEventAsync(json);
        await command.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        await logged.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        LogMessageEventArgs log = Assert.Single(logs, entry => entry.Message.Contains("Received error response"));
        Assert.Equal(WebDriverBiDiLogLevel.Debug, log.Level);
        Assert.Contains("module.command", log.Message);
    }

    [Fact]
    public async Task TestTransportLogsAReceivedEventAtDebugLevel()
    {
        TaskCompletionSource logged = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<LogMessageEventArgs> logs = [];
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        transport.LogLevel = WebDriverBiDiLogLevel.Debug;
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        transport.OnLogMessage.AddObserver(e =>
        {
            logs.Add(e);
            if (e.Message.Contains("Received event"))
            {
                logged.TrySetResult();
            }

            return Task.CompletedTask;
        });

        string json = """
                      {
                        "type": "event",
                        "method": "protocol.event",
                        "params": {
                          "paramName": "paramValue"
                        }
                      }
                      """;
        await connection.RaiseDataReceivedEventAsync(json);
        await logged.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        LogMessageEventArgs log = Assert.Single(logs, entry => entry.Message.Contains("Received event"));
        Assert.Equal(WebDriverBiDiLogLevel.Debug, log.Level);
        Assert.Contains("protocol.event", log.Message);
    }
}
