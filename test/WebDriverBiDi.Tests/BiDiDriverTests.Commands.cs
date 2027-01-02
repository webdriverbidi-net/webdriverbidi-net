namespace WebDriverBiDi;

using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using WebDriverBiDi.Protocol;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests of executing commands.
/// </summary>
public partial class BiDiDriverTests
{
    [Fact]
    public async Task TestCanExecuteCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string eventJson = """
                               {
                                 "type": "success",
                                 "id": 1,
                                 "result": {
                                   "value": "command result value"
                                 }
                               }
                               """;
            await connection.RaiseDataReceivedEventAsync(eventJson);
        });

        Transport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        string commandName = "module.command";
        TestCommandParameters command = new(commandName);
        TestCommandResult result = await driver.ExecuteCommandAsync(command, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("command result value", result.Value);
    }

    [Fact]
    public async Task TestCanExecuteCommandWithError()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string errorJson = """
                               {
                                 "type": "error",
                                 "id": 1,
                                 "error": "unknown command", 
                                 "message": "This is a test error message",
                                 "stacktrace": "remote stack trace"
                               }
                               """;
            await connection.RaiseDataReceivedEventAsync(errorJson);
        });

        Transport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        string commandName = "module.command";
        TestCommandParameters command = new(commandName);
        WebDriverBiDiCommandException? caughtException = await Assert.ThrowsAsync<WebDriverBiDiCommandException>(async () => await driver.ExecuteCommandAsync(command, cancellationToken: TestContext.Current.CancellationToken));
        Assert.NotNull(caughtException);

        Assert.Contains("'unknown command' error executing command module.command: This is a test error message", caughtException.Message);
        Assert.Equal(ErrorCode.UnknownCommand, caughtException.ErrorCode);
        Assert.Equal("unknown command", caughtException.ProtocolErrorType);
        Assert.Equal("This is a test error message", caughtException.ProtocolErrorMessage);
        Assert.Equal("remote stack trace", caughtException.RemoteStackTrace);
        Assert.NotNull(caughtException.ErrorDetails);
        Assert.Equal("unknown command", caughtException.ErrorDetails.ErrorType);
        Assert.Equal(ErrorCode.UnknownCommand, caughtException.ErrorDetails.ErrorCode);
        Assert.Equal("This is a test error message", caughtException.ErrorDetails.ErrorMessage);
        Assert.Equal("remote stack trace", caughtException.ErrorDetails.StackTrace);
    }

    [Fact]
    public async Task TestCanExecuteCommandThatReturnsThrownExceptionThrows()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string exceptionJson = """
                                   {
                                     "type": "success",
                                     "id": 1, 
                                     "noResult": {
                                       "invalid": "unknown command",
                                       "message": "This is a test error message"
                                     }
                                   }
                                   """;
            await connection.RaiseDataReceivedEventAsync(exceptionJson);
        });

        Transport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        string commandName = "module.command";
        TestCommandParameters command = new(commandName);
        Assert.Contains("Response did not contain properly formed JSON for response type", (await Assert.ThrowsAnyAsync<WebDriverBiDiSerializationException>(async () => await driver.ExecuteCommandAsync(command, cancellationToken: TestContext.Current.CancellationToken))).Message);
    }

    [Fact]
    public async Task TestReceivingNullValueFromSendingCommandThrows()
    {
        TestTransport transport = new(new TestWebSocketConnection())
        {
            ReturnCustomValue = true
        };
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(250), transport);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        WebDriverBiDiException exception = await Assert.ThrowsAnyAsync<WebDriverBiDiException>(async () => await driver.ExecuteCommandAsync(new TestCommandParameters("test.command"), cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("is unexpectedly null", exception.Message);
    }

    [Fact]
    public async Task TestCanceledCommandThrows()
    {
        TestTransport transport = new(new TestWebSocketConnection())
        {
            ShouldCancelCommand = true
        };
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(250), transport);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        Assert.Contains("was canceled before a result was received", (await Assert.ThrowsAnyAsync<WebDriverBiDiException>(async () => await driver.ExecuteCommandAsync(new TestCommandParameters("test.command"), cancellationToken: TestContext.Current.CancellationToken))).Message);
    }

    [Fact]
    public async Task TestUncompletedCommandThrows()
    {
        TestTransport transport = new(new TestWebSocketConnection())
        {
            ReturnUncompletedCommand = true
        };
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(250), transport);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        Assert.Contains("is unexpectedly null", (await Assert.ThrowsAnyAsync<WebDriverBiDiException>(async () => await driver.ExecuteCommandAsync(new TestCommandParameters("test.command"), cancellationToken: TestContext.Current.CancellationToken))).Message);
    }

    [Fact]
    public async Task TestExecutingCommandWillThrowWhenTimeout()
    {
        await using BiDiDriver driver = new(TimeSpan.Zero, new Transport(new TestWebSocketConnection()));
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        Assert.Contains("Timed out executing command test.command", (await Assert.ThrowsAnyAsync<WebDriverBiDiTimeoutException>(async () => await driver.ExecuteCommandAsync(new TestCommandParameters("test.command"), cancellationToken: TestContext.Current.CancellationToken))).Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestCommandTimeoutEndsWaitForSendInProgress(bool respondBeforeSendCompletes)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TimeSpan commandTimeout = TimeSpan.FromSeconds(10);
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new() { SendBarrier = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        CancellationReportingTransport transport = new(connection, timeProvider);
        await using BiDiDriver driver = new(commandTimeout, transport);
        await driver.StartAsync("ws://localhost:5555", cancellationToken);
        try
        {
            using TestEventListener listener = new();

            Task commandTask = driver.ExecuteCommandAsync(new TestCommandParameters("test.command"), cancellationToken: cancellationToken);
            await timeProvider.AdvanceUntilCompletedAsync(commandTask, commandTimeout + TimeSpan.FromMilliseconds(1), cancellationToken);
            WebDriverBiDiTimeoutException exception = await Assert.ThrowsAsync<WebDriverBiDiTimeoutException>(async () => await commandTask);
            Assert.Contains("before it was sent", exception.Message);

            if (respondBeforeSendCompletes)
            {
                await connection.RaiseDataReceivedEventAsync("""{"type":"success","id":1,"result":{"parameterName":"parameterValue"}}""");
                await transport.MessageProcessed.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
            }

            connection.SendBarrier.SetResult();
            CancellationReport report = await transport.CommandCanceled.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
            Assert.Equal(CommandCancellationReason.TimedOut, report.Reason);
            Assert.Equal(!respondBeforeSendCompletes, report.TookEffect);
            if (!respondBeforeSendCompletes)
            {
                Assert.True(listener.WaitForEvent(e => e.EventName == "CommandTimeout" && (string?)e.Payload?[0] == connection.Id, TestTimeouts.SafetyBound));
            }

            Assert.Equal(TransportState.Connected, transport.State);
        }
        finally
        {
            // A send left blocked would hang the driver's disposal, whose waits are on a clock nothing advances.
            connection.SendBarrier.TrySetResult();
        }
    }

    [Fact]
    public async Task TestCancelingCommandEndsWaitForSendInProgress()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;

        // Completing this barrier runs everything that waits for the send, on the completing thread.
        TestWebSocketConnection connection = new() { SendBarrier = new() };
        CancellationReportingTransport transport = new(connection, new TestTimeProvider());
        await using BiDiDriver driver = new(TimeSpan.FromSeconds(10), transport);
        await driver.StartAsync("ws://localhost:5555", cancellationToken);
        try
        {
            using TestEventListener listener = new();
            using CancellationTokenSource callerTokenSource = new();
            Task commandTask = driver.ExecuteCommandAsync(new TestCommandParameters("test.command"), cancellationToken: callerTokenSource.Token);
            callerTokenSource.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await commandTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken));

            // A pool thread has no synchronization context, which would keep the continuations from running inline.
            await Task.Run(connection.SendBarrier.SetResult, cancellationToken);
            Assert.True(transport.CommandCanceled.Task.IsCompleted);
            CancellationReport report = await transport.CommandCanceled.Task;
            Assert.Equal(CommandCancellationReason.Canceled, report.Reason);
            Assert.True(report.TookEffect);
            Assert.Empty(listener.GetEventsForEventName("CommandTimeout"));
            Assert.Equal(TransportState.Connected, transport.State);
        }
        finally
        {
            // A send left blocked would hang the driver's disposal, whose waits are on a clock nothing advances.
            connection.SendBarrier.TrySetResult();
        }
    }

    [Fact]
    public async Task TestStopInterruptsSendAbandonedByCommandTimeout()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TimeSpan commandTimeout = TimeSpan.FromSeconds(10);
        TestTimeProvider timeProvider = new();
        TaskCompletionSource writeCanceled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseWrite = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestReceiveLoopWebSocketConnection connection = new(timeProvider)
        {
            WriteHandler = async writeToken =>
            {
                try
                {
                    await releaseWrite.Task.WaitAsync(writeToken);
                }
                catch (OperationCanceledException)
                {
                    writeCanceled.TrySetResult();
                    throw;
                }
            },
        };
        TestTransport transport = new(connection, timeProvider);
        await using BiDiDriver driver = new(commandTimeout, transport);
        await driver.StartAsync("ws://localhost:5555", cancellationToken);
        try
        {
            Task commandTask = driver.ExecuteCommandAsync(new TestCommandParameters("test.command"), cancellationToken: cancellationToken);
            await timeProvider.AdvanceUntilCompletedAsync(commandTask, commandTimeout + TimeSpan.FromMilliseconds(1), cancellationToken);
            await Assert.ThrowsAsync<WebDriverBiDiTimeoutException>(async () => await commandTask);
            Assert.False(writeCanceled.Task.IsCompleted, "The command timeout canceled the write in progress.");

            // The send may finish for one shutdown timeout, and is then interrupted.
            Task stopTask = driver.StopAsync(cancellationToken);
            await timeProvider.AdvanceUntilCompletedAsync(stopTask, connection.ShutdownTimeout, cancellationToken);
            await stopTask;
            await writeCanceled.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
            Assert.False(driver.IsStarted);
        }
        finally
        {
            // A send left blocked would hang the driver's disposal, whose waits are on a clock nothing advances.
            releaseWrite.TrySetResult();
        }
    }

    [Fact]
    public async Task TestStopFailsCommandBeingSent()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestTimeProvider timeProvider = new();
        TestReceiveLoopWebSocketConnection connection = new(timeProvider)
        {
            WriteHandler = writeToken => Task.Delay(Timeout.InfiniteTimeSpan, writeToken),
        };
        await using BiDiDriver driver = new(Timeout.InfiniteTimeSpan, new TestTransport(connection, timeProvider));
        await driver.StartAsync("ws://localhost:5555", cancellationToken);

        Task commandTask = driver.ExecuteCommandAsync(new TestCommandParameters("test.command"), cancellationToken: cancellationToken);

        // The send may finish for one shutdown timeout, and is then interrupted.
        Task stopTask = driver.StopAsync(cancellationToken);
        await timeProvider.AdvanceUntilCompletedAsync(stopTask, connection.ShutdownTimeout, cancellationToken);
        await stopTask;
        await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(async () => await commandTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken));
    }

    [Fact]
    public async Task TestTimeSpentSendingCountsTowardCommandTimeout()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new() { SendBarrier = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using BiDiDriver driver = new(TimeSpan.FromSeconds(10), new TestTransport(connection, timeProvider));
        await driver.StartAsync("ws://localhost:5555", cancellationToken);
        try
        {
            Task commandTask = driver.ExecuteCommandAsync(new TestCommandParameters("test.command"), cancellationToken: cancellationToken);
            timeProvider.Advance(TimeSpan.FromSeconds(6));
            int timerCount = timeProvider.TimerCount;
            connection.SendBarrier.SetResult();
            await timeProvider.WaitForTimerCreatedAsync(timerCount).WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
            Assert.False(commandTask.IsCompleted);

            timeProvider.Advance(TimeSpan.FromSeconds(4));
            await Assert.ThrowsAsync<WebDriverBiDiTimeoutException>(async () => await commandTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken));
        }
        finally
        {
            // A send left blocked would hang the driver's disposal, whose waits are on a clock nothing advances.
            connection.SendBarrier.TrySetResult();
        }
    }

    [Fact]
    public async Task TestTimedOutCommandIgnoresLateResponse()
    {
        // A response arriving after the command timed out must be discarded quietly: it must
        // not be reported as an unknown message, and with Terminate behavior configured it must
        // not terminate the transport, so the next command runs (and here simply times out
        // again, because the test connection never answers it).
        TaskCompletionSource discardedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool unknownMessageReceived = false;
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection, timeProvider);
        // This test asserts on Debug or Trace messages, which the default minimum level excludes.
        transport.LogLevel = WebDriverBiDiLogLevel.Trace;
        TimeSpan commandTimeout = TimeSpan.FromSeconds(10);
        await using BiDiDriver driver = new(commandTimeout, transport);
        driver.TransportConfiguration.UnknownMessageBehavior = TransportErrorBehavior.Terminate;
        driver.TransportConfiguration.UnexpectedErrorBehavior = TransportErrorBehavior.Terminate;
        driver.OnUnknownMessageReceived.AddObserver(e => unknownMessageReceived = true);
        driver.OnLogMessage.AddObserver(e =>
        {
            if (e.Message.Contains("Discarding late response"))
            {
                discardedTaskCompletionSource.TrySetResult();
            }
        });
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        // The command timeout is elapsed on the virtual clock as soon as the command arms it.
        Task firstCommandTask = driver.ExecuteCommandAsync(new TestCommandParameters("test.command"), cancellationToken: TestContext.Current.CancellationToken);
        await timeProvider.AdvanceUntilCompletedAsync(firstCommandTask, commandTimeout + TimeSpan.FromMilliseconds(1), TestContext.Current.CancellationToken);
        await Assert.ThrowsAnyAsync<WebDriverBiDiTimeoutException>(async () => await firstCommandTask);

        string lateResponse = """{"type":"success","id":1,"result":{"parameterName":"parameterValue"}}""";
        await connection.RaiseDataReceivedEventAsync(lateResponse);
        await discardedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.False(unknownMessageReceived);
        Task secondCommandTask = driver.ExecuteCommandAsync(new TestCommandParameters("test.command"), cancellationToken: TestContext.Current.CancellationToken);
        await timeProvider.AdvanceUntilCompletedAsync(secondCommandTask, commandTimeout + TimeSpan.FromMilliseconds(1), TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<WebDriverBiDiTimeoutException>(async () => await secondCommandTask);
    }

    [Fact]
    public async Task TestResponseArrivingBetweenTimeoutAndCancellationIsReturned()
    {
        // The command's wait reports a timeout, but the response lands before the driver
        // cancels the command. Cancellation is then a no-op, and the result must be returned
        // rather than a spurious timeout being thrown.
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection)
        {
            ReturnUncompletedCommand = true,
            UncompletedCommandBehavior = command =>
            {
                command.SetResult(new TestCommandResult { Value = "raced in" });
                return false;
            },
        };
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(1), transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        TestCommandResult result = await driver.ExecuteCommandAsync<TestCommandResult>(new TestCommandParameters("test.command"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("raced in", result.Value);
    }

    [Fact]
    public async Task TestReceivingInvalidErrorValueFromSendingCommandThrows()
    {
        TestCommandResult result = new();
        result.SetIsErrorValue(true);
        TestTransport transport = new(new TestWebSocketConnection())
        {
            ReturnCustomValue = true,
            CustomReturnValue = result
        };
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(250), transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        Assert.Equal("Could not convert error response from transport for ExecuteCommandAsync to ErrorResult", (await Assert.ThrowsAnyAsync<WebDriverBiDiException>(async () => await driver.ExecuteCommandAsync(new TestCommandParameters("test.command"), cancellationToken: TestContext.Current.CancellationToken))).Message);
    }

    [Fact]
    public async Task TestReceivingInvalidResultTypeFromSendingCommandThrows()
    {
        TestCommandResultInvalid result = new()
        {
            Value = "invalid",
        };

        Assert.Equal("invalid", result.Value);
        Assert.Equal(result, result with { });

        TestTransport transport = new(new TestWebSocketConnection())
        {
            ReturnCustomValue = true,
            CustomReturnValue = result
        };
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(250), transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        Assert.Equal("Could not convert response from transport for ExecuteCommandAsync to WebDriverBiDi.TestUtilities.TestCommandResult", (await Assert.ThrowsAnyAsync<WebDriverBiDiException>(async () => await driver.ExecuteCommandAsync(new TestCommandParameters("test.command"), cancellationToken: TestContext.Current.CancellationToken))).Message);
    }

    [Fact]
    public async Task TestCanExecuteParallelCommands()
    {
        // delayCommandInFlight: set by the delay command's handler as soon as it starts,
        // before waiting on the gate. The fast command's handler waits on this first,
        // proving both commands were in-flight simultaneously before either responded.
        // delayResponseGate: held until after Task.WaitAny confirms the fast command
        // finished first, then released so the delay command can respond.
        TaskCompletionSource delayCommandInFlightTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource delayResponseGateTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        // Each responder is kept so the test can await it at the end: an exception thrown while
        // building or raising a response would otherwise surface only as the consumer's timeout.
        ConcurrentBag<Task> responderTasks = [];

        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(e =>
        {
            responderTasks.Add(Task.Run(async () =>
            {
                if (e.SentCommandName is not null && e.SentCommandName.Contains("delay"))
                {
                    delayCommandInFlightTaskCompletionSource.TrySetResult();
                    await delayResponseGateTaskCompletionSource.Task;
                }
                else
                {
                    await delayCommandInFlightTaskCompletionSource.Task;
                }

                string eventJson = $$"""
                                   {
                                     "type": "success",
                                     "id": {{e.SentCommandId}},
                                     "result": {
                                       "value": "command result value for {{e.SentCommandName}}"
                                     }
                                   }
                                   """;
                await connection.RaiseDataReceivedEventAsync(eventJson);
            }));
            return Task.CompletedTask;
        });

        // The gates decide the order of the responses, so the commands need no timeout of their own.
        Transport transport = new(connection);
        await using BiDiDriver driver = new(Timeout.InfiniteTimeSpan, transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        string delayCommandName = "module.delayCommand";
        TestCommandParameters delayCommand = new(delayCommandName);

        string commandName = "module.command";
        TestCommandParameters command = new(commandName);

        Task<TestCommandResult>[] parallelTasks =
        [
            driver.ExecuteCommandAsync(delayCommand, cancellationToken: TestContext.Current.CancellationToken),
            driver.ExecuteCommandAsync(command, cancellationToken: TestContext.Current.CancellationToken),
        ];

        Task<TestCommandResult> firstFinished = await Task.WhenAny(parallelTasks).WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        int indexOfFirstFinishedTask = Array.IndexOf(parallelTasks, firstFinished);
        delayResponseGateTaskCompletionSource.TrySetResult();
        TestCommandResult[] results = await Task.WhenAll(parallelTasks).WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Equal(1, indexOfFirstFinishedTask);
        Assert.Equal($"command result value for {delayCommandName}", results[0].Value);
        Assert.Equal($"command result value for {commandName}", results[1].Value);

        await Task.WhenAll(responderTasks);
    }

    [Fact]
    public async Task TestExecuteCommandAfterDisposeThrows()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        await driver.DisposeAsync();
        await Assert.ThrowsAnyAsync<ObjectDisposedException>(async () => await driver.ExecuteCommandAsync(new TestCommandParameters("test.command"), cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TestExecuteCommandWithTimeoutAfterDisposeThrows()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        await driver.DisposeAsync();
        await Assert.ThrowsAnyAsync<ObjectDisposedException>(async () => await driver.ExecuteCommandAsync(new TestCommandParameters("test.command"), TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TestCanExecuteCommandWithUntypedCommandParameters()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string eventJson = """
                               {
                                 "type": "success",
                                 "id": 1,
                                 "result": {
                                   "value": "command result value"
                                 }
                               }
                               """;
            await connection.RaiseDataReceivedEventAsync(eventJson);
        });

        Transport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        CommandParameters command = new TestCommandParameters("module.command");
        TestCommandResult result = await driver.ExecuteCommandAsync<TestCommandResult>(command, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("command result value", result.Value);
    }

    [Fact]
    public async Task TestCanExecuteCommandWithUntypedCommandParametersAndTimeout()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string eventJson = """
                               {
                                 "type": "success",
                                 "id": 1,
                                 "result": {
                                   "value": "command result value"
                                 }
                               }
                               """;
            await connection.RaiseDataReceivedEventAsync(eventJson);
        });

        Transport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        CommandParameters command = new TestCommandParameters("module.command");
        TestCommandResult result = await driver.ExecuteCommandAsync<TestCommandResult>(command, TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Equal("command result value", result.Value);
    }

    [Fact]
    public async Task TestExecuteCommandWithUntypedParametersAfterDisposeThrows()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        await driver.DisposeAsync();
        CommandParameters command = new TestCommandParameters("test.command");
        await Assert.ThrowsAnyAsync<ObjectDisposedException>(async () => await driver.ExecuteCommandAsync<TestCommandResult>(command, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TestExecuteCommandWithUntypedParametersAndTimeoutAfterDisposeThrows()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        await driver.DisposeAsync();
        CommandParameters command = new TestCommandParameters("test.command");
        await Assert.ThrowsAnyAsync<ObjectDisposedException>(async () => await driver.ExecuteCommandAsync<TestCommandResult>(command, TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TestExecuteCommandThrowsWhenCancellationTokenIsCanceled()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        using CancellationTokenSource cts = new();
        cts.Cancel();

        TestCommandParameters commandParams = new("module.command");
        OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await driver.ExecuteCommandAsync(commandParams, cancellationToken: cts.Token));
        Assert.Equal(cts.Token, exception.CancellationToken);
    }

    [Fact]
    public async Task TestExecuteCommandWithTimeoutThrowsWhenCancellationTokenIsCanceled()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        using CancellationTokenSource cts = new();
        cts.Cancel();

        TestCommandParameters commandParams = new("module.command");
        OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await driver.ExecuteCommandAsync(commandParams, TimeSpan.FromSeconds(5), cts.Token));
        Assert.Equal(cts.Token, exception.CancellationToken);
    }

    [Fact]
    public async Task TestExecuteCommandCancelsCommandOnCancellation()
    {
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(_ =>
        {
            taskCompletionSource.TrySetResult();
            return Task.CompletedTask;
        });
        CancellationReportingTransport transport = new(connection, TimeProvider.System);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        using CancellationTokenSource cts = new();
        CommandParameters command = new TestCommandParameters("module.command");

        Task<TestCommandResult> executeTask = driver.ExecuteCommandAsync<TestCommandResult>(command, TestTimeouts.SafetyBound, cts.Token);
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await executeTask);
        CancellationReport report = await transport.CommandCanceled.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Equal(CommandCancellationReason.Canceled, report.Reason);
        Assert.True(report.TookEffect);
        Assert.Equal(0, driver.TransportDiagnostics.PendingCommandCount);
    }

    [Fact]
    public async Task TestCommandTimedOutBehindAnotherSendIsNeverSent()
    {
        // The first command's write holds the connection's send lock. The second times out while it waits for the
        // lock, so once the lock is released, the next message written must be that of the third.
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TimeSpan commandTimeout = TimeSpan.FromSeconds(10);
        TestTimeProvider timeProvider = new();
        TaskCompletionSource releaseFirstWrite = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource thirdWritten = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ConcurrentQueue<string> writtenMessages = [];
        TestReceiveLoopWebSocketConnection connection = new();
        connection.MessageWriteHandler = async message =>
        {
            writtenMessages.Enqueue(message);
            if (message.Contains("first.command"))
            {
                await releaseFirstWrite.Task;
            }
            else if (message.Contains("third.command"))
            {
                thirdWritten.TrySetResult();
            }
        };
        await using BiDiDriver driver = new(commandTimeout, new TestTransport(connection, timeProvider));
        await driver.StartAsync("ws://localhost:5555", cancellationToken);
        using CancellationTokenSource endCommandsTokenSource = new();
        try
        {
            Task firstTask = driver.ExecuteCommandAsync(new TestCommandParameters("first.command"), Timeout.InfiniteTimeSpan, endCommandsTokenSource.Token);
            Task secondTask = driver.ExecuteCommandAsync(new TestCommandParameters("second.command"), cancellationToken: cancellationToken);
            await timeProvider.AdvanceUntilCompletedAsync(secondTask, commandTimeout + TimeSpan.FromMilliseconds(1), cancellationToken);
            await Assert.ThrowsAsync<WebDriverBiDiTimeoutException>(async () => await secondTask);

            Task thirdTask = driver.ExecuteCommandAsync(new TestCommandParameters("third.command"), Timeout.InfiniteTimeSpan, endCommandsTokenSource.Token);
            releaseFirstWrite.SetResult();
            await thirdWritten.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

            Assert.DoesNotContain(writtenMessages, message => message.Contains("second.command"));
            endCommandsTokenSource.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await firstTask);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await thirdTask);
        }
        finally
        {
            // A send left blocked would hang the driver's disposal, whose waits are on a clock nothing advances.
            releaseFirstWrite.TrySetResult();
        }
    }

    [Fact]
    public async Task TestExecuteCommandAsyncWithNullCommandParametersThrows()
    {
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        await Assert.ThrowsAnyAsync<ArgumentNullException>(async () => await driver.ExecuteCommandAsync<TestCommandResult>(null!, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TestExecuteCommandAsyncWithNegativeTimeoutThrows()
    {
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        CommandParameters command = new TestCommandParameters("module.command");
        await Assert.ThrowsAnyAsync<ArgumentOutOfRangeException>(async () => await driver.ExecuteCommandAsync<TestCommandResult>(command, TimeSpan.FromSeconds(-5), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TestExecuteCommandAsyncWithTimeoutExceedingMaximumThrows()
    {
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        CommandParameters command = new TestCommandParameters("module.command");
        ArgumentOutOfRangeException exception = await Assert.ThrowsAnyAsync<ArgumentOutOfRangeException>(async () => await driver.ExecuteCommandAsync<TestCommandResult>(command, TimeSpan.MaxValue, TestContext.Current.CancellationToken));
        Assert.Equal("commandTimeout", exception.ParamName);
        Assert.Contains("no greater than", exception.Message);
    }

    [Fact]
    public async Task TestExecuteCommandAsyncWithZeroTimeoutDoesNotThrowArgumentOutOfRangeException()
    {
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        CommandParameters command = new TestCommandParameters("module.command");
        await Assert.ThrowsAnyAsync<WebDriverBiDiTimeoutException>(async () => await driver.ExecuteCommandAsync<TestCommandResult>(command, TimeSpan.Zero, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TestExecuteCommandAsyncWithExplicitPositiveTimeoutSucceeds()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string eventJson = """
                               {
                                 "type": "success",
                                 "id": 1,
                                 "result": {
                                   "value": "command result value"
                                 }
                               }
                               """;
            await connection.RaiseDataReceivedEventAsync(eventJson);
        });
        TestTransport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        CommandParameters command = new TestCommandParameters("module.command");
        TestCommandResult result = await driver.ExecuteCommandAsync<TestCommandResult>(command, TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Equal("command result value", result.Value);
    }

    [Fact]
    public async Task TestExecuteCommandAsyncWithInfiniteTimeoutDoesNotThrow()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string eventJson = """
                               {
                                 "type": "success",
                                 "id": 1,
                                 "result": {
                                   "value": "command result value"
                                 }
                               }
                               """;
            await connection.RaiseDataReceivedEventAsync(eventJson);
        });
        TestTransport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        CommandParameters command = new TestCommandParameters("module.command");
        await driver.ExecuteCommandAsync<TestCommandResult>(command, Timeout.InfiniteTimeSpan, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestExecuteCommandAsyncWithNullTimeoutDoesNotThrow()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            // force a delay in responding to ensure that the timeout is actually being applied
            await Task.Yield();
            string eventJson = """
                               {
                                 "type": "success",
                                 "id": 1,
                                 "result": {
                                   "value": "command result value"
                                 }
                               }
                               """;
            await connection.RaiseDataReceivedEventAsync(eventJson);
        });
        TestTransport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        CommandParameters command = new TestCommandParameters("module.command");
        await driver.ExecuteCommandAsync<TestCommandResult>(command, null, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestExecuteCommandAsyncRoutesOutOfOrderResponsesByCommandId()
    {
        const int callerCount = 3;

        Dictionary<long, string> commandIdToSenderValue = [];
        TaskCompletionSource sendCompleted = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(e =>
        {
            JsonDocument document = JsonDocument.Parse(connection.DataSent ??= string.Empty);
            string senderValue = document.RootElement.GetProperty("params").GetProperty("parameterName").GetString() ?? string.Empty;
            commandIdToSenderValue[e.SentCommandId] = senderValue;
            sendCompleted.TrySetResult();
            return Task.CompletedTask;
        });

        Transport transport = new(connection);
        await using BiDiDriver driver = new(Timeout.InfiniteTimeSpan, transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        Task<TestCommandResult>[] senderTasks = new Task<TestCommandResult>[callerCount];
        string[] expectedValues = new string[callerCount];
        for (int i = 0; i < callerCount; i++)
        {
            sendCompleted = new(TaskCreationOptions.RunContinuationsAsynchronously);
            string senderValue = $"sender-{i}";
            expectedValues[i] = senderValue;
            senderTasks[i] = Task.Run(async () => await driver.ExecuteCommandAsync(new TestCommandParameters("module.command", senderValue), cancellationToken: TestContext.Current.CancellationToken));
            await sendCompleted.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        }

        Assert.Equal(callerCount, transport.PendingCommandCount);

        List<long> commandIdsInSendOrder = [.. commandIdToSenderValue.Keys];
        commandIdsInSendOrder.Sort();

        for (int i = commandIdsInSendOrder.Count - 1; i >= 0; i--)
        {
            long commandId = commandIdsInSendOrder[i];
            string senderValue = commandIdToSenderValue[commandId];
            string responseJson = $$$"""{"type":"success","id":{{{commandId}}},"result":{"value":"{{{senderValue}}}"}}""";
            await connection.RaiseDataReceivedEventAsync(responseJson);
        }

        TestCommandResult[] results = await Task.WhenAll(senderTasks);
        Assert.Equal(0, transport.PendingCommandCount);

        for (int i = 0; i < callerCount; i++)
        {
            Assert.Equal(expectedValues[i], results[i].Value);
        }

        await driver.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestMidCommandRemoteDisconnectFaultsExecuteCommandWithConnectionException()
    {
        // Verify that a remote disconnect while a command is pending causes
        // BiDiDriver.ExecuteCommandAsync to fault with WebDriverBiDiConnectionException,
        // rather than waiting for the command timeout. This is the driver-level passthrough
        // of the transport behavior covered by TransportTests.TestRemoteDisconnectFailsPendingCommands.
        //
        // The transport's clock, which the command's timeout is measured on, is virtual and never
        // advanced, so the command cannot end by timing out. It can end only because the disconnect
        // failed it; a broken disconnect path would leave it pending, and the safety bound below
        // would fail the test with a TimeoutException instead of the expected connection exception.
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(e =>
        {
            taskCompletionSource.TrySetResult();
            return Task.CompletedTask;
        });

        TestTimeProvider timeProvider = new();
        TestTransport transport = new(connection, timeProvider);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        TestCommandParameters command = new("module.command");
        Task<TestCommandResult> executeTask = Task.Run(() => driver.ExecuteCommandAsync(command, cancellationToken: TestContext.Current.CancellationToken));

        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        await connection.RaiseRemoteDisconnectedEventAsync();

        WebDriverBiDiConnectionException caught = await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(
            () => executeTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));
        Assert.Contains("Remote end closed the connection", caught.Message);
    }

    [Fact]
    public async Task TestUnserializableCommandParametersThrowSerializationException()
    {
        // A NaN pressure cannot be represented in JSON. The failure happens while serializing the
        // outbound command and must surface as the library's serialization exception rather than
        // a raw System.Text.Json exception, mirroring the handling of unreadable responses.
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        Input.PerformActionsCommandParameters parameters = new("myContext");
        Input.PointerSourceActions pointer = new();
        pointer.Actions.Add(new Input.PointerDownAction(0) { Pressure = double.NaN });
        parameters.Actions.Add(pointer);

        WebDriverBiDiSerializationException exception = await Assert.ThrowsAsync<WebDriverBiDiSerializationException>(
            async () => await driver.Input.PerformActionsAsync(parameters, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("Could not serialize command 'input.performActions'", exception.Message);
        Assert.IsType<JsonException>(exception.InnerException);
    }

    [Fact]
    public async Task TestResultExposesPayloadExtensionDataThroughAdditionalData()
    {
        // Properties inside the result object that the result type does not define are payload
        // extension data. EmptyResult defines nothing, so everything in the object qualifies.
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            await connection.RaiseDataReceivedEventAsync("""{"type":"success","id":1,"result":{"goog:extra":"payload value"}}""");
        });

        Transport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        Input.ReleaseActionsCommandResult result = await driver.Input.ReleaseActionsAsync(new Input.ReleaseActionsCommandParameters("myContext"), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Single(result.AdditionalData);
        Assert.Equal("payload value", result.AdditionalData["goog:extra"]);
        Assert.Empty(result.AdditionalResponseProperties);
    }

    [Fact]
    public async Task TestResultExposesEnvelopeExtensionDataThroughAdditionalResponseProperties()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            await connection.RaiseDataReceivedEventAsync("""{"type":"success","id":1,"goog:channel":"channel value","result":{}}""");
        });

        Transport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        Input.ReleaseActionsCommandResult result = await driver.Input.ReleaseActionsAsync(new Input.ReleaseActionsCommandParameters("myContext"), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Empty(result.AdditionalData);
        Assert.Single(result.AdditionalResponseProperties);
        Assert.Equal("channel value", result.AdditionalResponseProperties["goog:channel"]);
    }

    [Fact]
    public async Task TestResultDeclaringItsOwnExtensionDataKeepsItsLeftovers()
    {
        // A result type with its own [JsonExtensionData] member has already captured the leftovers,
        // so the transport does not report them a second time through AdditionalData.
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            await connection.RaiseDataReceivedEventAsync("""{"type":"success","id":1,"result":{"kept":"v","goog:extra":"x"}}""");
        });

        Transport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        ResultWithOwnExtensionData result = await driver.ExecuteCommandAsync(new ResultShapeCommandParameters<ResultWithOwnExtensionData>(), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("v", result.Kept);
        Assert.NotNull(result.Extra);
        Assert.Equal("x", result.Extra["goog:extra"].GetString());
        Assert.Empty(result.AdditionalData);
    }

    [Fact]
    public async Task TestResultTreatsIgnoredAndGetterOnlyMembersAsNotConsumingWireProperties()
    {
        // "skipped" is [JsonIgnore]d and "Computed" is getter-only: the serializer cannot assign
        // either, so wire properties with those names are extension data, not consumed members.
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            await connection.RaiseDataReceivedEventAsync("""{"type":"success","id":1,"result":{"kept":"v","skipped":"s","Computed":"c"}}""");
        });

        Transport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        ResultWithIgnoredMembers result = await driver.ExecuteCommandAsync(new ResultShapeCommandParameters<ResultWithIgnoredMembers>(), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("v", result.Kept);
        Assert.Null(result.Skipped);
        Assert.Equal(2, result.AdditionalData.Count);
        Assert.Equal("s", result.AdditionalData["skipped"]);
        Assert.Equal("c", result.AdditionalData["Computed"]);
    }

    [Fact]
    public async Task TestResultExposesPayloadAndEnvelopeExtensionDataSeparately()
    {
        // The two positions are distinct surfaces; neither shadows or merges into the other.
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            await connection.RaiseDataReceivedEventAsync("""{"type":"success","id":1,"goog:channel":"channel value","result":{"value":"typed","goog:extra":42}}""");
        });

        Transport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        TestCommandResult result = await driver.ExecuteCommandAsync(new TestCommandParameters("module.command"), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("typed", result.Value);
        Assert.Single(result.AdditionalData);
        Assert.Equal(42L, result.AdditionalData["goog:extra"]);
        Assert.Single(result.AdditionalResponseProperties);
        Assert.Equal("channel value", result.AdditionalResponseProperties["goog:channel"]);
    }

    [Fact]
    public async Task TestCommandWithACanceledTokenIsNotSent()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        await driver.StartAsync(Url, cancellationToken);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await driver.ExecuteCommandAsync<TestCommandResult>(new TestCommandParameters("module.command"), cancellationToken: new CancellationToken(true)));

        Assert.Null(connection.DataSent);
    }

    [Fact]
    [Trait("Rule", "T-33")]
    public async Task TestACommandThatTimesOutAsATerminatedSessionEndsThrowsTheError()
    {
        Gate stop = new();
        TestTimeProvider timeProvider = new();
        ScriptedConnection connection = new() { OnStop = _ => stop.PassAsync() };
        ScriptedTransport transport = new(connection, timeProvider) { UnknownMessageBehavior = TransportErrorBehavior.Terminate };
        BiDiDriver driver = new(TimeSpan.FromSeconds(1), transport);
        await driver.StartAsync(Url, TestToken);
        await DeliverAndWaitUntilCapturedAsync(connection, transport, UnknownJson);

        Task<TestCommandResult> commandTask = driver.ExecuteCommandAsync(new TestCommandParameters("module.command"), cancellationToken: TestToken);
        await stop.Reached;
        await timeProvider.AdvanceUntilCompletedAsync(commandTask, TimeSpan.FromSeconds(1), TestToken);

        WebDriverBiDiException exception = await Assert.ThrowsAsync<WebDriverBiDiException>(() => commandTask);
        Assert.Contains("unknown message", exception.InnerException?.Message);
        stop.Open();
        await WithinBoundAsync(driver.DisposeAsync().AsTask());
    }

    // Delivers a message that the transport captures an error for, and waits until it has.
    private static async Task DeliverAndWaitUntilCapturedAsync(ScriptedConnection connection, ScriptedTransport transport, string json)
    {
        TaskCompletionSource captured = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.OnCaptured = () => captured.TrySetResult();
        await DeliverAsync(connection, json);
        await WithinBoundAsync(captured.Task);
    }

    private sealed record CancellationReport(CommandCancellationReason Reason, bool TookEffect);

    /// <summary>
    /// A transport that reports the first message it processes, and the first cancellation of a command, once
    /// each has been applied.
    /// </summary>
    private sealed class CancellationReportingTransport(WebSocketConnection connection, TimeProvider timeProvider) : TestTransport(connection, timeProvider)
    {
        public TaskCompletionSource<CancellationReport> CommandCanceled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource MessageProcessed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override bool CancelCommand(Command command, CommandCancellationReason reason = CommandCancellationReason.Canceled)
        {
            bool tookEffect = base.CancelCommand(command, reason);
            this.CommandCanceled.TrySetResult(new CancellationReport(reason, tookEffect));
            return tookEffect;
        }

        protected override async Task ProcessMessageAsync(IncomingMessage packet, PendingCommandCollection pendingCommands)
        {
            await base.ProcessMessageAsync(packet, pendingCommands);
            this.MessageProcessed.TrySetResult();
        }
    }

    private sealed class ResultShapeCommandParameters<T> : CommandParameters<T>
        where T : CommandResult
    {
        [JsonIgnore]
        public override string MethodName => "module.command";
    }

    private record ResultWithOwnExtensionData : CommandResult
    {
        [JsonPropertyName("kept")]
        public string? Kept { get; set; }

        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Extra { get; set; }
    }

    private record ResultWithIgnoredMembers : CommandResult
    {
        [JsonPropertyName("kept")]
        public string? Kept { get; set; }

        [JsonIgnore]
        [JsonPropertyName("skipped")]
        public string? Skipped { get; set; }

        public string Computed => "computed";
    }
}
