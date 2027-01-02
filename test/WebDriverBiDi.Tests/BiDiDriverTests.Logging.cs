namespace WebDriverBiDi;

using PinchHitter;
using WebDriverBiDi.Protocol;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests of what the driver logs, and of the minimum log level it shares with its transport and connection.
/// </summary>
public partial class BiDiDriverTests
{
    [Fact]
    public async Task TestDriverCanEmitLogMessagesFromProtocol()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(100), transport);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        // Add the log observer after the connect to prevent capturing connection diagnostic messages.
        LogRecorder logs = new(driver.OnLogMessage);
        await connection.RaiseLogMessageEventAsync("test log message", WebDriverBiDiLogLevel.Warn);
        LogMessageEventArgs entry = await logs.WaitForAsync("test log message", TestContext.Current.CancellationToken);
        Assert.Single(logs);

        Assert.Equal(WebDriverBiDiLogLevel.Warn, entry.Level);
        // LogMessageEventArgs.Timestamp is DateTime.UtcNow with no TimeProvider seam, so comparing it
        // against another DateTime.UtcNow read taken earlier in the test compares two samples of a
        // clock that can step backwards. What is actually knowable without a seam is that the property
        // was populated and carries the UTC kind its documentation promises.
        Assert.Equal(DateTimeKind.Utc, entry.Timestamp.Kind);
        Assert.NotEqual(default, entry.Timestamp);
        Assert.Equal(Connection.LoggerComponentName, entry.ComponentName);
    }

    [Fact]
    public async Task TestMalformedEventResponseLogsError()
    {
        string connectionId = string.Empty;
        TaskCompletionSource connectionTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        void ConnectionHandler(ClientConnectionEventArgs e)
        {
            connectionId = e.ConnectionId;
            connectionTaskCompletionSource.TrySetResult();
        }

        Server server = new();
        server.OnClientConnected.AddObserver(ConnectionHandler);
        await server.StartAsync();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound);
        driver.TransportConfiguration.ProtocolErrorBehavior = TransportErrorBehavior.Collect;
        driver.TransportConfiguration.UnknownMessageBehavior = TransportErrorBehavior.Collect;

        try
        {
            await driver.StartAsync($"ws://localhost:{server.Port}", TestContext.Current.CancellationToken);
            await connectionTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
            TaskCompletionSource logTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
            List<string> driverLog = [];
            driver.OnLogMessage.AddObserver(e =>
            {
                if (e.Level >= WebDriverBiDiLogLevel.Error)
                {
                    driverLog.Add(e.Message);
                    logTaskCompletionSource.TrySetResult();
                }
            });

            bool unknownMessageEventRaised = false;
            driver.OnUnknownMessageReceived.AddObserver(e =>
            {
                unknownMessageEventRaised = true;
            });

            // This payload omits the required "timestamp" field, which should cause an exception
            // in parsing.
            string eventJson = """
                               {
                                 "type": "event",
                                 "method": "browsingContext.load",
                                 "params": {
                                   "context": "myContext",
                                   "url": "https://example.com",
                                   "navigation": "myNavigationId"
                                 }
                               }
                               """;
            await server.SendWebSocketDataAsync(connectionId, eventJson);
            await logTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

            Assert.Single(driverLog);
            Assert.Contains("Unexpected error parsing event JSON", driverLog[0]);

            // With both categories set to Collect, exactly one collected exception proves
            // the malformed payload of a recognized event was captured once, as a protocol
            // error, and was not additionally reported as an unknown message.
            AggregateException exception = await Assert.ThrowsAnyAsync<AggregateException>(async () => await driver.StopAsync(TestContext.Current.CancellationToken));
            Assert.Single(exception.InnerExceptions);
            Assert.False(unknownMessageEventRaised);
        }
        finally
        {
            await driver.StopAsync(TestContext.Current.CancellationToken);
            await server.StopAsync();
        }
    }

    [Fact]
    public async Task TestMalformedNonCommandErrorResponseLogsError()
    {
        string connectionId = string.Empty;
        TaskCompletionSource connectionTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        void ConnectionHandler(ClientConnectionEventArgs e)
        {
            connectionId = e.ConnectionId;
            connectionTaskCompletionSource.TrySetResult();
        }

        Server server = new();
        server.OnClientConnected.AddObserver(ConnectionHandler);
        await server.StartAsync();
        await using BiDiDriver driver = new();
        driver.TransportConfiguration.ProtocolErrorBehavior = TransportErrorBehavior.Collect;
        driver.TransportConfiguration.UnknownMessageBehavior = TransportErrorBehavior.Collect;

        try
        {
            await driver.StartAsync($"ws://localhost:{server.Port}", TestContext.Current.CancellationToken);
            await connectionTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

            driver.BrowsingContext.OnLoad.AddObserver(e =>
            {
            });

            TaskCompletionSource logTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
            List<string> driverLog = [];
            driver.OnLogMessage.AddObserver(e =>
            {
                if (e.Level >= WebDriverBiDiLogLevel.Error)
                {
                    driverLog.Add(e.Message);
                    logTaskCompletionSource.TrySetResult();
                }
            });

            bool unknownMessageEventRaised = false;
            driver.OnUnknownMessageReceived.AddObserver(e =>
            {
                unknownMessageEventRaised = true;
            });

            // This payload uses an object for the error field, which should cause an exception
            // in parsing.
            string json = """
                          {
                            "type": "error",
                            "id": null,
                            "error": {
                              "code": "unknown error"
                            },
                            "message": "This is a test error message"
                          }
                          """;
            await server.SendWebSocketDataAsync(connectionId, json);
            await logTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

            Assert.Single(driverLog);
            Assert.Contains("Unexpected error parsing error JSON", driverLog[0]);

            // With both categories set to Collect, exactly one collected exception proves
            // the malformed-but-recognized error message was captured once, as a protocol
            // error, and was not additionally reported as an unknown message.
            AggregateException exception = await Assert.ThrowsAnyAsync<AggregateException>(async () => await driver.StopAsync(TestContext.Current.CancellationToken));
            Assert.Single(exception.InnerExceptions);
            Assert.False(unknownMessageEventRaised);
        }
        finally
        {
            await driver.StopAsync(TestContext.Current.CancellationToken);
            await server.StopAsync();
        }
    }

    [Fact]
    public async Task TestMalformedIncomingMessageLogsError()
    {
        string connectionId = string.Empty;
        TaskCompletionSource connectionTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        void ConnectionHandler(ClientConnectionEventArgs e)
        {
            connectionId = e.ConnectionId;
            connectionTaskCompletionSource.TrySetResult();
        }

        Server server = new();
        server.OnClientConnected.AddObserver(ConnectionHandler);
        await server.StartAsync();
        await using BiDiDriver driver = new();

        try
        {
            await driver.StartAsync($"ws://localhost:{server.Port}", TestContext.Current.CancellationToken);
            await connectionTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

            TaskCompletionSource logTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
            List<string> driverLog = [];
            driver.OnLogMessage.AddObserver(e =>
            {
                if (e.Level >= WebDriverBiDiLogLevel.Error)
                {
                    driverLog.Add(e.Message);
                    logTaskCompletionSource.TrySetResult();
                }
            });

            TaskCompletionSource unknownMessageTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
            string unknownMessage = string.Empty;
            driver.OnUnknownMessageReceived.AddObserver(e =>
            {
                unknownMessage = e.Message;
                unknownMessageTaskCompletionSource.TrySetResult();
            });

            // This payload uses unparsable JSON, which should cause an exception
            // in parsing.
            string unparsableJson = """
                               {
                                 "type": "error",
                                 "id": null,
                                 { "errorMessage" },
                                 "message": "This is a test error message"
                               }
                               """;
            await server.SendWebSocketDataAsync(connectionId, unparsableJson);
            await Task.WhenAll(
                logTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken),
                unknownMessageTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));

            Assert.Single(driverLog);
            Assert.Contains("Unexpected error parsing JSON message", driverLog[0]);
            Assert.NotEmpty(unknownMessage);
        }
        finally
        {
            await driver.StopAsync(TestContext.Current.CancellationToken);
            await server.StopAsync();
        }
    }

    [Fact]
    public async Task TestDisposeLogsExceptionFromReleasingResources()
    {
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        LogRecorder logs = new(driver.OnLogMessage);
        transport.ReleaseFailure = new WebDriverBiDiException("Simulated release failure");
        await driver.DisposeAsync();
        await logs.WaitForAsync(log => log.Message.Contains("Unexpected exception while the session was ending")
                   && log.Message.Contains("Simulated release failure")
                   && log.Level == WebDriverBiDiLogLevel.Warn
                   && log.ComponentName == Transport.LoggerComponentName, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestDisposeSurvivesThrowingLogObserver()
    {
        // A synchronously throwing observer of OnLogMessage must not turn the
        // suppress-and-log disposal into a throwing DisposeAsync that skips the
        // disposal of the transport. The observer's failure is instead routed
        // through the observer-error pipeline and surfaced via
        // OnEventHandlerErrorOccurred.
        List<EventHandlerErrorOccurredEventArgs> observerErrors = [];
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        driver.OnEventHandlerErrorOccurred.AddObserver(e =>
        {
            observerErrors.Add(e);
        });
        driver.OnLogMessage.AddObserver(e => throw new WebDriverBiDiException("Simulated log observer failure"));
        transport.ReleaseFailure = new WebDriverBiDiException("Simulated release failure");
        await driver.DisposeAsync();

        Assert.True(transport.IsDisposed);
        Assert.Contains(observerErrors,
            e => e.ErrorInfo.ObservableEventName == driver.OnLogMessage.EventName
                 && e.ErrorInfo.Exception.Message.Contains("Simulated log observer failure"));
    }

    [Fact]
    public void TestDefaultLogLevelIsInfo()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        BiDiDriver driver = new(TimeSpan.FromSeconds(1), transport);
        Assert.Equal(WebDriverBiDiLogLevel.Info, connection.LogLevel);
        Assert.Equal(WebDriverBiDiLogLevel.Info, transport.LogLevel);
        Assert.Equal(WebDriverBiDiLogLevel.Info, driver.TransportConfiguration.LogLevel);
    }

    [Fact]
    public void TestTheThreeLayersShareOneValue()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        BiDiDriver driver = new(TimeSpan.FromSeconds(1), transport);

        driver.TransportConfiguration.LogLevel = WebDriverBiDiLogLevel.Trace;
        Assert.Equal(WebDriverBiDiLogLevel.Trace, transport.LogLevel);
        Assert.Equal(WebDriverBiDiLogLevel.Trace, connection.LogLevel);

        transport.LogLevel = WebDriverBiDiLogLevel.Warn;
        Assert.Equal(WebDriverBiDiLogLevel.Warn, driver.TransportConfiguration.LogLevel);
        Assert.Equal(WebDriverBiDiLogLevel.Warn, connection.LogLevel);

        connection.LogLevel = WebDriverBiDiLogLevel.Error;
        Assert.Equal(WebDriverBiDiLogLevel.Error, driver.TransportConfiguration.LogLevel);
        Assert.Equal(WebDriverBiDiLogLevel.Error, transport.LogLevel);
    }

    [Fact]
    public void TestIsLogLevelEnabledAgreesAcrossTheThreeLayers()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        BiDiDriver driver = new(TimeSpan.FromSeconds(1), transport);

        // The transport observes the connection and the driver observes the transport, so those two
        // layers already have an observer; adding one to the driver completes the chain. With every
        // layer observed, the shared level alone decides, and all three must answer identically.
        driver.OnLogMessage.AddObserver(e => Task.CompletedTask);

        foreach (WebDriverBiDiLogLevel level in Enum.GetValues<WebDriverBiDiLogLevel>())
        {
            Assert.Equal(connection.IsLogLevelEnabled(level), transport.IsLogLevelEnabled(level));
            Assert.Equal(transport.IsLogLevelEnabled(level), driver.IsLogLevelEnabled(level));
        }

        driver.TransportConfiguration.LogLevel = WebDriverBiDiLogLevel.Trace;
        Assert.True(driver.IsLogLevelEnabled(WebDriverBiDiLogLevel.Trace));
        Assert.True(transport.IsLogLevelEnabled(WebDriverBiDiLogLevel.Trace));
        Assert.True(connection.IsLogLevelEnabled(WebDriverBiDiLogLevel.Trace));

        driver.TransportConfiguration.LogLevel = WebDriverBiDiLogLevel.Off;
        Assert.False(driver.IsLogLevelEnabled(WebDriverBiDiLogLevel.Fatal));
        Assert.False(transport.IsLogLevelEnabled(WebDriverBiDiLogLevel.Fatal));
        Assert.False(connection.IsLogLevelEnabled(WebDriverBiDiLogLevel.Fatal));
    }

    [Fact]
    public async Task TestDriverDoesNotRaiseItsOwnMessagesBelowTheLevel()
    {
        TestWebSocketConnection connection = new();
        await using LoggingDriver driver = new(new Transport(connection));
        driver.TransportConfiguration.LogLevel = WebDriverBiDiLogLevel.Warn;
        LogRecorder received = new(driver.OnLogMessage);

        await driver.RaiseFilteredLogMessageAsync("below the level", WebDriverBiDiLogLevel.Info);
        await driver.RaiseFilteredLogMessageAsync("at the level", WebDriverBiDiLogLevel.Warn);
        driver.TransportConfiguration.LogLevel = WebDriverBiDiLogLevel.Info;
        await received.FlushAsync(connection.RaiseLogMessageEventAsync, TestContext.Current.CancellationToken);

        Assert.Equal(["at the level"], received.Messages);
    }

    [Theory]
    [InlineData(WebDriverBiDiLogLevel.Trace)]
    [InlineData(WebDriverBiDiLogLevel.Debug)]
    [InlineData(WebDriverBiDiLogLevel.Info)]
    [InlineData(WebDriverBiDiLogLevel.Warn)]
    [InlineData(WebDriverBiDiLogLevel.Error)]
    [InlineData(WebDriverBiDiLogLevel.Fatal)]
    [InlineData(WebDriverBiDiLogLevel.Off)]
    public void TestOffIsNeverAnEnabledLevelAtAnySetting(WebDriverBiDiLogLevel setting)
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        BiDiDriver driver = new(TimeSpan.FromSeconds(1), transport);
        driver.OnLogMessage.AddObserver(e => Task.CompletedTask);
        driver.TransportConfiguration.LogLevel = setting;

        // Off is the highest value, so a bare "level >= this.LogLevel" test would report it enabled
        // against every setting, Off included. It is a filter setting, not a message level.
        Assert.False(connection.IsLogLevelEnabled(WebDriverBiDiLogLevel.Off));
        Assert.False(transport.IsLogLevelEnabled(WebDriverBiDiLogLevel.Off));
        Assert.False(driver.IsLogLevelEnabled(WebDriverBiDiLogLevel.Off));
    }

    [Fact]
    public async Task TestTheDriverNeverRaisesAMessageAtOff()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        LoggingDriver driver = new(transport);
        driver.TransportConfiguration.LogLevel = WebDriverBiDiLogLevel.Trace;
        LogRecorder received = new(driver.OnLogMessage);

        await driver.RaiseFilteredLogMessageAsync("message", WebDriverBiDiLogLevel.Off);
        await received.FlushAsync(driver.RaiseFilteredLogMessageAsync, TestContext.Current.CancellationToken);
        Assert.Empty(received);

        await driver.RaiseFilteredLogMessageAsync("message", WebDriverBiDiLogLevel.Trace);
        await received.FlushAsync(driver.RaiseFilteredLogMessageAsync, TestContext.Current.CancellationToken);
        Assert.Single(received);
    }

    /// <summary>
    /// A driver that exposes its protected <c>LogAsync</c>, which is the surface through which a derived
    /// driver could otherwise raise a message at a level the library itself never uses.
    /// </summary>
    private sealed class LoggingDriver : BiDiDriver
    {
        public LoggingDriver(Transport transport)
            : base(TimeSpan.FromSeconds(1), transport)
        {
        }

        public async Task RaiseFilteredLogMessageAsync(string message, WebDriverBiDiLogLevel level)
        {
            await this.LogAsync(message, level);
        }
    }
}
