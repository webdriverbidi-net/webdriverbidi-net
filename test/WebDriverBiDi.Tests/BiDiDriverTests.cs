namespace WebDriverBiDi;

using System.Text.Json;
using PinchHitter;
using WebDriverBiDi.Protocol;
using WebDriverBiDi.Session;
using WebDriverBiDi.TestUtilities;

[Collection("EventSourceTests")]
public partial class BiDiDriverTests
{
    private const string Url = "ws://localhost";
    private const string EventJson = """{ "type": "event", "method": "protocol.event", "params": { "paramName": "paramValue" } }""";
    private const string UnknownJson = """{ "type": "unknown" }""";

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TestCanDetermineIsStarted()
    {
        TestTransport transport = new(new TestWebSocketConnection())
        {
            ReturnCustomValue = true
        };

        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(250), transport);
        Assert.False(driver.IsStarted);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        Assert.True(driver.IsStarted);
        await driver.StopAsync(TestContext.Current.CancellationToken);
        Assert.False(driver.IsStarted);
    }

    [Fact]
    public async Task TestDisposalAfterConnectionLossForwardsTheMessagesReceivedBeforeIt()
    {
        TaskCompletionSource firstHandlerStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseFirstHandler = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<string> receivedEvents = [];
        TaskCompletionSource lossReported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        driver.RegisterEvent<TestEventArgs>("module.event", e => Task.CompletedTask);
        driver.OnEventReceived.AddObserver(async e =>
        {
            receivedEvents.Add(e.EventName);
            firstHandlerStarted.TrySetResult();
            await releaseFirstHandler.Task;
        });
        driver.OnConnectionLost.AddObserver(e => lossReported.TrySetResult());
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        string json = """{ "type": "event", "method": "module.event", "params": { "paramName": "paramValue" } }""";
        await connection.RaiseDataReceivedEventAsync(json);
        await firstHandlerStarted.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        await connection.RaiseDataReceivedEventAsync(json);
        await connection.RaiseDataReceivedEventAsync(json);
        await connection.RaiseRemoteDisconnectedEventAsync();

        Task disposeTask = driver.DisposeAsync().AsTask();
        releaseFirstHandler.SetResult();
        await disposeTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Equal(3, receivedEvents.Count);
        await lossReported.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestDriverWillProcessPendingMessagesOnStop()
    {
        string receivedEvent = string.Empty;
        object? receivedData = null;
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        string eventName = "module.event";
        TaskCompletionSource processingReached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection)
        {
            MessageProcessingStarted = () => processingReached.TrySetResult(),
            MessageProcessingGate = () => gate.Task,
        };
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        driver.RegisterEvent<TestEventArgs>(eventName, (e) => Task.CompletedTask);
        driver.OnEventReceived.AddObserver(e =>
        {
            receivedEvent = e.EventName;
            receivedData = e.EventData;
            taskCompletionSource.TrySetResult();
        });
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        string eventJson = """
                           {
                             "type": "event",
                             "method": "module.event",
                             "params": {
                               "paramName": "paramValue"
                             }
                           }
                           """;
        await connection.RaiseDataReceivedEventAsync(eventJson);

        // The event is held inside the processing loop when the stop begins, so the stop must process
        // it before completing; releasing the gate afterwards lets that happen without a timed delay.
        await processingReached.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Task stopTask = driver.StopAsync(TestContext.Current.CancellationToken);
        gate.TrySetResult();
        await stopTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Equal(eventName, receivedEvent);
        Assert.NotNull(receivedData);
        Assert.IsType<TestEventArgs>(receivedData);

        TestEventArgs? convertedData = receivedData as TestEventArgs;
        Assert.NotNull(convertedData);
        Assert.Equal("paramValue", convertedData.ParamName);
    }

    [Fact]
    public async Task TestDriverCanUseDefaultTransport()
    {
        TaskCompletionSource connectionTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        void ConnectionHandler(ClientConnectionEventArgs e) { connectionTaskCompletionSource.TrySetResult(); }
        static void Handler(ServerDataReceivedEventArgs e) { }
        Server server = new();
        ServerEventObserver<ServerDataReceivedEventArgs> dataReceivedObserver = server.OnDataReceived.AddObserver(Handler);
        server.OnClientConnected.AddObserver(ConnectionHandler);
        await server.StartAsync();

        await using BiDiDriver driver = new();
        Assert.False(driver.IsStarted);
        await driver.StartAsync($"ws://localhost:{server.Port}", TestContext.Current.CancellationToken);
        await connectionTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.True(driver.IsStarted);
        await driver.StopAsync(TestContext.Current.CancellationToken);
        Assert.False(driver.IsStarted);

        await server.StopAsync();
        dataReceivedObserver.Unobserve();
    }

    [Fact]
    public async Task TestNewDriverOpensNewSessionAfterReceiveLoopFault()
    {
        // A failure inside the connection's receive loop ends the loop while the socket is still open. The transport
        // tears the session down when the connection reports the error. The documented recovery is a new driver,
        // whose commands are answered; the first one refuses to start again.
        CancellationToken testCancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource<string> firstClientConnectedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<string> secondClientConnectedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int clientConnectionCount = 0;
        await using Server server = new();
        server.OnClientConnected.AddObserver(e =>
        {
            TaskCompletionSource<string> connected = Interlocked.Increment(ref clientConnectionCount) == 1
                ? firstClientConnectedTaskCompletionSource
                : secondClientConnectedTaskCompletionSource;
            connected.TrySetResult(e.ConnectionId);
        });
        server.OnDataReceived.AddObserver(async e =>
        {
            // The WebSocket handshake request arrives through this event as well; only command payloads,
            // which are JSON objects, are answered.
            if (string.IsNullOrEmpty(e.Data) || !e.Data.StartsWith("{", StringComparison.Ordinal))
            {
                return;
            }

            using JsonDocument command = JsonDocument.Parse(e.Data);
            long commandId = command.RootElement.GetProperty("id").GetInt64();
            await server.SendWebSocketDataAsync(e.ConnectionId, $$$"""{"type":"success","id":{{{commandId}}},"result":{"ready":true,"message":"ok"}}""");
        });
        await server.StartAsync();

        // The first text frame the real socket delivers fails inside the receive loop, as the loop is about to
        // process it.
        int remainingFailures = 1;
        TestWebSocketConnection connection = new()
        {
            BypassStart = false,
            BypassStop = false,
            BypassDataSend = false,
            ReceiveCompletedObserver = result =>
            {
                if (result.MessageType == System.Net.WebSockets.WebSocketMessageType.Text && Interlocked.Exchange(ref remainingFailures, 0) == 1)
                {
                    throw new InvalidOperationException("receive loop failure");
                }
            },
        };

        Transport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);

        // Added after the transport is constructed, so the transport's own error observer, which tears the
        // session down, has run to completion before this one is notified.
        TaskCompletionSource connectionErrorTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.OnConnectionError.AddObserver(e =>
        {
            connectionErrorTaskCompletionSource.TrySetResult();
        });

        string connectionString = $"ws://127.0.0.1:{server.Port}";
        await driver.StartAsync(connectionString, testCancellationToken);
        string firstConnectionId = await firstClientConnectedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);

        await server.SendWebSocketDataAsync(firstConnectionId, """{"type":"event","method":"unregistered.event","params":{}}""");
        await connectionErrorTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);
        Assert.False(driver.IsStarted);
        Assert.False(connection.IsActive);

        await driver.StopAsync(testCancellationToken);
        WebDriverBiDiConnectionException exception = await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(async () => await driver.StartAsync(connectionString, testCancellationToken));
        Assert.Contains("create a new driver", exception.Message);

        await using BiDiDriver newDriver = new(TestTimeouts.SafetyBound);
        await newDriver.StartAsync(connectionString, testCancellationToken);
        string secondConnectionId = await secondClientConnectedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, testCancellationToken);
        Assert.NotEqual(firstConnectionId, secondConnectionId);

        StatusCommandResult status = await newDriver.Session.StatusAsync(cancellationToken: testCancellationToken);
        Assert.True(status.IsReady);
    }

    [Fact]
    public async Task TestCanModifyEventHandlerExceptionBehavior()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        Assert.Equal(TransportErrorBehavior.Ignore, driver.TransportConfiguration.EventHandlerExceptionBehavior);
        driver.TransportConfiguration.EventHandlerExceptionBehavior = TransportErrorBehavior.Collect;
        Assert.Equal(TransportErrorBehavior.Collect, transport.EventHandlerExceptionBehavior);
    }

    [Fact]
    public async Task TestCanModifyUnexpectedErrorExceptionBehavior()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        Assert.Equal(TransportErrorBehavior.Ignore, driver.TransportConfiguration.UnexpectedErrorBehavior);
        driver.TransportConfiguration.UnexpectedErrorBehavior = TransportErrorBehavior.Collect;
        Assert.Equal(TransportErrorBehavior.Collect, transport.UnexpectedErrorBehavior);
    }

    [Fact]
    public async Task TestCanModifyProtocolErrorExceptionBehavior()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        Assert.Equal(TransportErrorBehavior.Ignore, driver.TransportConfiguration.ProtocolErrorBehavior);
        driver.TransportConfiguration.ProtocolErrorBehavior = TransportErrorBehavior.Collect;
        Assert.Equal(TransportErrorBehavior.Collect, transport.ProtocolErrorBehavior);
    }

    [Fact]
    public async Task TestCanModifyUnknownMessageExceptionBehavior()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        Assert.Equal(TransportErrorBehavior.Ignore, driver.TransportConfiguration.UnknownMessageBehavior);
        driver.TransportConfiguration.UnknownMessageBehavior = TransportErrorBehavior.Collect;
        Assert.Equal(TransportErrorBehavior.Collect, transport.UnknownMessageBehavior);
    }

    [Fact]
    public async Task TestTransportConfigurationIsTheTransportItself()
    {
        // The driver keeps no copy of these settings: the property hands back the transport, so a value
        // set through either reference is seen through the other.
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        Assert.Same(transport, driver.TransportConfiguration);

        driver.TransportConfiguration.ShutdownTimeout = TimeSpan.FromSeconds(3);
        Assert.Equal(TimeSpan.FromSeconds(3), transport.ShutdownTimeout);

        transport.MaxTrackedCanceledCommands = 7;
        Assert.Equal(7u, driver.TransportConfiguration.MaxTrackedCanceledCommands);
    }

    [Fact]
    public async Task TestTransportConfigurationValidatesTimeouts()
    {
        // The validation belongs to the transport, and reaching it through the driver does not bypass it.
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        Assert.Throws<ArgumentOutOfRangeException>(() => driver.TransportConfiguration.ShutdownTimeout = TimeSpan.FromSeconds(-1));
    }

    [Fact]
    public async Task TestTransportDiagnosticsAreReadableThroughoutTheLifecycle()
    {
        // None of these throws at any point of the lifecycle, which is what makes them safe to poll.
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        Assert.Same(transport, driver.TransportDiagnostics);

        Assert.Equal(TransportState.Disconnected, driver.TransportDiagnostics.State);
        Assert.Equal(0, driver.TransportDiagnostics.IncomingQueueDepth);
        Assert.Equal(0, driver.TransportDiagnostics.PendingCommandCount);

        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        Assert.Equal(TransportState.Connected, driver.TransportDiagnostics.State);
        Assert.True(driver.IsStarted);

        await driver.StopAsync(TestContext.Current.CancellationToken);
        Assert.Equal(TransportState.Disconnected, driver.TransportDiagnostics.State);
        Assert.False(driver.IsStarted);
        Assert.Equal(0, driver.TransportDiagnostics.PendingCommandCount);
    }

    [Fact]
    public async Task TestCanDisposeStartedDriver()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        await driver.DisposeAsync();
        await Assert.ThrowsAnyAsync<ObjectDisposedException>(async () => await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TestCanDisposeDriverWithoutStarting()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        await driver.DisposeAsync();
        await Assert.ThrowsAnyAsync<ObjectDisposedException>(async () => await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TestDoubleDisposeDoesNotThrow()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        await driver.DisposeAsync();
        await driver.DisposeAsync();
    }

    [Fact]
    public async Task TestStopThenDisposeDoesNotThrow()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        await driver.StopAsync(TestContext.Current.CancellationToken);
        await driver.DisposeAsync();
    }

    [Fact]
    public async Task TestCanUseAwaitUsingPattern()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        string commandValue = string.Empty;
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

        await using (BiDiDriver driver = new(TestTimeouts.SafetyBound, transport))
        {
            await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
            TestCommandResult result = await driver.ExecuteCommandAsync(new TestCommandParameters("module.command"), cancellationToken: TestContext.Current.CancellationToken);
            Assert.NotNull(result.Value);
            commandValue = result.Value;
        }

        Assert.Equal("command result value", commandValue);
    }

    [Fact]
    public async Task TestDisposeDisposesTransport()
    {
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        Assert.False(transport.IsDisposed);
        await driver.DisposeAsync();
        Assert.True(transport.IsDisposed);
    }

    [Fact]
    public async Task TestDisposeDisposesTransportWithoutStarting()
    {
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        Assert.False(transport.IsDisposed);
        await driver.DisposeAsync();
        Assert.True(transport.IsDisposed);
    }

    [Fact]
    public async Task TestStartAsyncThrowsWhenCancellationTokenIsCanceled()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        using CancellationTokenSource cts = new();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await driver.StartAsync("ws://localhost:5555", cts.Token));
    }

    [Fact]
    public async Task TestCreatingWithNegativeDefaultCommandTimeoutThrows()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        Assert.ThrowsAny<ArgumentOutOfRangeException>(() => new BiDiDriver(TimeSpan.FromSeconds(-1), transport));
    }

    [Fact]
    public void TestCreatingWithDefaultCommandTimeoutExceedingMaximumThrows()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        ArgumentOutOfRangeException exception = Assert.ThrowsAny<ArgumentOutOfRangeException>(() => new BiDiDriver(TimeSpan.MaxValue, transport));
        Assert.Equal("defaultCommandWaitTimeout", exception.ParamName);
        Assert.Contains("no greater than", exception.Message);
    }

    [Fact]
    public async Task TestCreatingWithMaximumDefaultCommandTimeoutDoesNotThrow()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        TimeSpan maximumTimeout = TimeSpan.FromMilliseconds(uint.MaxValue - 1);
        await using BiDiDriver driver = new(maximumTimeout, transport);
        Assert.Equal(maximumTimeout, driver.DefaultCommandTimeout);
    }

    [Fact]
    public async Task TestCreatingWithZeroDefaultCommandTimeoutDoesNotThrow()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.Zero, transport);
        Assert.Equal(TimeSpan.Zero, driver.DefaultCommandTimeout);
    }

    [Fact]
    public async Task TestCreatingWithInfiniteDefaultCommandTimeoutDoesNotThrow()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(Timeout.InfiniteTimeSpan, transport);
        Assert.Equal(Timeout.InfiniteTimeSpan, driver.DefaultCommandTimeout);
    }

    [Fact]
    public async Task TestCreatingWithTransportOnlyUsesDefaultCommandTimeout()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(transport);
        Assert.Equal(BiDiDriver.DefaultCommandWaitTimeout, driver.DefaultCommandTimeout);
    }

    [Fact]
    public async Task TestCreatingWithNullTransportThrows()
    {
        Assert.ThrowsAny<ArgumentNullException>(() => _ = new BiDiDriver(TimeSpan.FromSeconds(1), null!));
    }

    [Fact]
    public async Task TestCreatingWithConnectedTransportThrows()
    {
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        ArgumentException exception = Assert.ThrowsAny<ArgumentException>(() => _ = new BiDiDriver(TimeSpan.FromSeconds(1), transport));
        Assert.Contains("must never have been connected or disposed", exception.Message);
    }

    [Fact]
    public async Task TestDriverIsStoppedWhenStopThrowsCollectedErrors()
    {
        // With a Collect-mode error behavior, StopAsync surfaces the collected errors by
        // throwing an AggregateException after the transport teardown has fully completed.
        // The driver must still end up stopped on that path.
        TaskCompletionSource eventReceivedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        driver.TransportConfiguration.EventHandlerExceptionBehavior = TransportErrorBehavior.Collect;
        driver.RegisterEvent<TestEventArgs>("module.event", (e) => Task.CompletedTask);
        driver.OnEventReceived.AddObserver(e =>
        {
            eventReceivedTaskCompletionSource.TrySetResult();
            throw new WebDriverBiDiException("This is an unexpected exception");
        });

        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        string json = """
                      {
                        "type": "event",
                        "method": "module.event",
                        "params": {
                          "paramName": "paramValue"
                        }
                      }
                      """;
        await connection.RaiseDataReceivedEventAsync(json);
        await eventReceivedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        AggregateException exception = await Assert.ThrowsAnyAsync<AggregateException>(() => driver.StopAsync(TestContext.Current.CancellationToken));
        Assert.IsType<WebDriverBiDiException>(exception.InnerException);
        Assert.False(driver.IsStarted);
    }

    [Fact]
    public async Task TestDriverDisposalDuringAStartThatNeverEndsFailsTheStart()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new(timeProvider)
        {
            StartBarrierReached = new(TaskCreationOptions.RunContinuationsAsynchronously),
            StartBarrier = new(TaskCreationOptions.RunContinuationsAsynchronously),
        };
        BiDiDriver driver = new(TestTimeouts.SafetyBound, new TestTransport(connection, timeProvider));
        Task startTask = driver.StartAsync(Url, cancellationToken);
        await connection.StartBarrierReached.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        Task disposeTask = driver.DisposeAsync().AsTask();
        await timeProvider.AdvanceUntilCompletedAsync(Task.WhenAll(disposeTask, Task.WhenAny(startTask)), connection.ShutdownTimeout, cancellationToken);
        await disposeTask;
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await startTask);
        connection.StartBarrier.TrySetResult();
    }

    [Fact]
    public async Task TestDriverDisposalWaitsOnceForAHandlerThatDoesNotFinish()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource handlerEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseHandler = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection, timeProvider);
        BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        driver.OnEventReceived.AddObserver(async _ =>
        {
            handlerEntered.TrySetResult();
            await releaseHandler.Task;
        });
        await driver.StartAsync(Url, cancellationToken);
        await connection.RaiseDataReceivedEventAsync(EventJson);
        await handlerEntered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        TaskCompletionSource stopGaveUp = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.OnLogMessage.AddObserver(e =>
        {
            if (e.Message.StartsWith("Timed out waiting for message processing to complete", StringComparison.Ordinal))
            {
                stopGaveUp.TrySetResult();
            }
        });
        Task disposeTask = driver.DisposeAsync().AsTask();
        await timeProvider.AdvanceUntilCompletedAsync(stopGaveUp.Task, transport.ShutdownTimeout + TimeSpan.FromMilliseconds(1), cancellationToken);

        try
        {
            // Nothing advances the clock from here, so a second wait for the handler would not end.
            await disposeTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        }
        finally
        {
            releaseHandler.TrySetResult();
        }
    }

    [Fact]
    [Trait("Rule", "T-17")]
    public async Task TestASecondDisposalOfTheDriverWaitsForTheFirst()
    {
        Gate stop = new();
        ScriptedConnection connection = new() { OnStop = _ => stop.PassAsync() };
        BiDiDriver driver = new(TestTimeouts.SafetyBound, new ScriptedTransport(connection));
        await driver.StartAsync(Url, TestToken);
        Task first = driver.DisposeAsync().AsTask();
        await stop.Reached;

        Task second = driver.DisposeAsync().AsTask();

        Assert.False(second.IsCompleted);
        stop.Open();
        await WithinBoundAsync(first);
        await WithinBoundAsync(second);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Rule", "T-21")]
    public async Task TestCancelingAStopDoesNotShortenTheEnding(bool isSendInProgress)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestTimeProvider timeProvider = new();
        StoppableConnection connection = new(timeProvider);
        await using Transport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        await driver.StartAsync(Url, cancellationToken);
        Task? sendTask = null;
        if (isSendInProgress)
        {
            sendTask = transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken);
            await connection.SendStarted.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        }

        using CancellationTokenSource stopTokenSource = new();
        Task stopTask = driver.StopAsync(stopTokenSource.Token);
        CancellationToken observedToken = await connection.StopStarted.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        stopTokenSource.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await stopTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken));

        // Only the time limit of the connection ends its stop, and the session is over after that.
        Assert.False(observedToken.IsCancellationRequested);
        Assert.Equal(TransportState.Disconnecting, transport.State);
        Task secondStopTask = driver.StopAsync(cancellationToken);
        await timeProvider.AdvanceUntilCompletedAsync(secondStopTask, connection.ShutdownTimeout, cancellationToken);
        await secondStopTask;
        Assert.Equal(TransportState.Disconnected, transport.State);
        if (sendTask is not null)
        {
            await Assert.ThrowsAnyAsync<Exception>(async () => await sendTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken));
        }
    }

    private static Task WithinBoundAsync(Task task) => task.WaitAsync(TestTimeouts.SafetyBound, TestToken);

    private static Task<T> WithinBoundAsync<T>(Task<T> task) => task.WaitAsync(TestTimeouts.SafetyBound, TestToken);

    /// <summary>
    /// A connection whose sends last until its session ends, and whose stops last until they are canceled.
    /// </summary>
    private sealed class StoppableConnection : Connection
    {
        private readonly TaskCompletionSource sendStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<CancellationToken> stopStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private volatile bool isOpen;

        public StoppableConnection(TimeProvider timeProvider)
        {
            this.TimeProvider = timeProvider;
        }

        public override ConnectionKind ConnectionKind => ConnectionKind.WebSocket;

        public Task SendStarted => this.sendStarted.Task;

        /// <summary>
        /// Gets a task whose result is the token the first stop received.
        /// </summary>
        public Task<CancellationToken> StopStarted => this.stopStarted.Task;

        protected override bool IsConnectionOpen => this.isOpen;

        protected override Task StartConnectionAsync(CancellationToken cancellationToken)
        {
            this.isOpen = true;
            return Task.CompletedTask;
        }

        protected override async Task StopConnectionAsync(CancellationToken cancellationToken)
        {
            this.isOpen = false;
            this.stopStarted.TrySetResult(cancellationToken);
            if (cancellationToken.CanBeCanceled)
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
        }

        protected override Task SendConnectionDataAsync(ReadOnlyMemory<byte> messageBuffer, CancellationToken cancellationToken = default)
        {
            this.sendStarted.TrySetResult();
            return Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }

        protected override ValueTask DisposeAsyncCore() => default;

        protected override Task ReceiveDataAsync()
        {
            return Task.WhenAny(Task.Delay(Timeout.InfiniteTimeSpan, this.ConnectionCancellationToken));
        }
    }
}
