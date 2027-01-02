namespace WebDriverBiDi.Protocol;

using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests of the queue that delivers log messages and reports of failed event handlers: that nothing waits for their
/// handlers but the end of the session, and that failing handlers cannot set each other off.
/// </summary>
public class DiagnosticEventTests
{
    private const string EventJson = """{ "type": "event", "method": "protocol.event", "params": { "paramName": "paramValue" } }""";
    private const string TimeoutWarning = "Timed out waiting for log messages to be delivered when the session ended; a handler of OnLogMessage or OnEventHandlerErrorOccurred has not returned";
    private const string Url = "ws://localhost";

    [Fact]
    [Trait("Rule", "C-18")]
    [Trait("Rule", "E-46")]
    [Trait("Rule", "T-49")]
    public async Task TestNoOperationWaitsForAHandlerOfALogMessage()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource releaseHandler = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection) { LogLevel = WebDriverBiDiLogLevel.Trace };
        transport.OnLogMessage.AddObserver(_ => releaseHandler.Task);
        LogRecorder logs = new(transport.OnLogMessage);
        try
        {
            await transport.ConnectAsync(Url, cancellationToken).WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
            Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken).WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
            await connection.RaiseDataReceivedEventAsync($$"""{ "type": "success", "id": {{command.CommandId}}, "result": { "value": "answer" } }""").WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
            await command.WaitForCompletionAsync(TestTimeouts.SafetyBound, cancellationToken);

            Assert.True(command.TryGetResult(out _));
            Assert.Empty(logs);
        }
        finally
        {
            releaseHandler.TrySetResult();
        }

        await logs.WaitForAsync(entry => entry.Message.Contains("Received result for command"), cancellationToken);
    }

    [Fact]
    [Trait("Rule", "E-11")]
    [Trait("Rule", "E-47")]
    public async Task TestDiagnosticEventsAreDeliveredOneAtATimeInTheOrderTheyWereRaised()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource releaseFirst = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource failureCaptured = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource lastDelivered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<string> delivered = [];
        int activeHandlers = 0;
        bool isOverlapSeen = false;
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Collect,
            LogLevel = WebDriverBiDiLogLevel.Warn,
            AfterUnhandledErrorCaptured = () => failureCaptured.TrySetResult(),
        };
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        driver.RegisterEvent<TestEventArgs>("protocol.event", _ => Task.CompletedTask);
        driver.OnEventReceived.AddObserver(_ => throw new InvalidOperationException("handler failure"));
        driver.OnEventHandlerErrorOccurred.AddObserver(e => RecordAsync($"error: {e.ErrorInfo.Exception.Message}"));
        transport.OnLogMessage.AddObserver(e => RecordAsync($"transport: {e.Message}"));
        connection.OnLogMessage.AddObserver(e => RecordAsync($"connection: {e.Message}"));
        await driver.StartAsync(Url, cancellationToken);

        // The first delivery is held until everything has been raised.
        await connection.RaiseLogMessageEventAsync("first", WebDriverBiDiLogLevel.Warn);
        await connection.RaiseDataReceivedEventAsync(EventJson);
        await failureCaptured.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        await connection.RaiseLogMessageEventAsync("last", WebDriverBiDiLogLevel.Warn);
        releaseFirst.SetResult();
        await lastDelivered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        Assert.False(isOverlapSeen);
        Assert.Equal(["connection: first", "transport: first", "error: handler failure", "connection: last", "transport: last"], delivered);
        await Assert.ThrowsAsync<AggregateException>(() => driver.StopAsync(cancellationToken));

        async Task RecordAsync(string occurrence)
        {
            isOverlapSeen |= Interlocked.Increment(ref activeHandlers) > 1;
            await releaseFirst.Task;
            await Task.Yield();
            delivered.Add(occurrence);
            Interlocked.Decrement(ref activeHandlers);
            if (occurrence == "transport: last")
            {
                lastDelivered.SetResult();
            }
        }
    }

    [Fact]
    [Trait("Rule", "E-48")]
    public async Task TestHandlerOfAReportedFailureCanWaitForTheResultOfACommand()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource<Command> commandSent = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<bool> commandAnswered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(_ => throw new InvalidOperationException("handler failure"));
        transport.OnEventHandlerErrorOccurred.AddObserver(async _ =>
        {
            Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken);
            commandSent.TrySetResult(command);
            commandAnswered.TrySetResult(await command.WaitForCompletionAsync(TestTimeouts.SafetyBound, cancellationToken));
        });
        await transport.ConnectAsync(Url, cancellationToken);

        await connection.RaiseDataReceivedEventAsync(EventJson);
        Command sentCommand = await commandSent.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        await connection.RaiseDataReceivedEventAsync($$"""{ "type": "success", "id": {{sentCommand.CommandId}}, "result": { "value": "answer" } }""");

        Assert.True(await commandAnswered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken));
    }

    [Fact]
    [Trait("Rule", "E-48")]
    [Trait("Rule", "T-50")]
    public async Task TestLogHandlerThatStopsItsOwnSessionWaitsUntilTheLimit()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource stopReturned = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection, timeProvider);
        LogRecorder logs = new(transport.OnLogMessage);
        transport.OnLogMessage.AddObserver(async e =>
        {
            if (e.Message == "stop")
            {
                await transport.DisconnectAsync(cancellationToken);
                stopReturned.SetResult();
            }
        });
        await transport.ConnectAsync(Url, cancellationToken);

        await connection.RaiseLogMessageEventAsync("stop", WebDriverBiDiLogLevel.Warn);
        await timeProvider.AdvanceUntilCompletedAsync(stopReturned.Task, transport.ShutdownTimeout + TimeSpan.FromMilliseconds(1), cancellationToken);

        Assert.Equal(TransportState.Disconnected, transport.State);
        await logs.WaitForAsync(TimeoutWarning, cancellationToken);
    }

    [Fact]
    [Trait("Rule", "E-50")]
    [Trait("Rule", "T-48")]
    public async Task TestUndeliveredMessagesAreReportedEvenIfTheirTimeIsUpBeforeTheWait()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        Gate handler = new();
        TestTimeProvider timeProvider = new();
        await using TestTransport transport = new(new TestWebSocketConnection(), timeProvider);
        LogRecorder logs = new(transport.OnLogMessage);
        transport.OnLogMessage.AddObserver(_ => handler.PassAsync());
        await transport.ConnectAsync(Url, cancellationToken);

        // However short, every time that is measured has then reached its limit.
        timeProvider.TimestampReading = () => timeProvider.Advance(transport.ShutdownTimeout);
        await transport.DisconnectAsync(cancellationToken).WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        handler.Open();

        await logs.WaitForAsync(TimeoutWarning, cancellationToken);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Rule", "E-50")]
    public async Task TestEndOfTheSessionWaitsForDelivery(bool isDisposing)
    {
        // The clock never advances, so the wait cannot end by reaching its limit.
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        bool isLastMessageHandled = false;
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection, new TestTimeProvider());
        transport.OnLogMessage.AddObserver(async e =>
        {
            if (e.Message == "Transport disconnected")
            {
                await Task.Yield();
                isLastMessageHandled = true;
            }
        });
        await transport.ConnectAsync(Url, cancellationToken);

        Task endTask = isDisposing ? transport.DisposeAsync().AsTask() : transport.DisconnectAsync(cancellationToken);
        await endTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        Assert.True(isLastMessageHandled);
    }

    [Fact]
    [Trait("Rule", "E-50")]
    [Trait("Rule", "T-46")]
    [Trait("Rule", "T-48")]
    [Trait("Rule", "T-53")]
    public async Task TestStopAndDisposalShareOneLimitForDelivery()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource releaseHandler = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection, timeProvider);
        transport.OnLogMessage.AddObserver(_ => releaseHandler.Task);
        LogRecorder logs = new(transport.OnLogMessage);
        await transport.ConnectAsync(Url, cancellationToken);
        try
        {
            Task stopTask = transport.DisconnectAsync(cancellationToken);
            await timeProvider.AdvanceUntilCompletedAsync(stopTask, transport.ShutdownTimeout + TimeSpan.FromMilliseconds(1), cancellationToken);
            await stopTask;
            Assert.Equal(TransportState.Disconnected, transport.State);

            // The clock no longer advances, so a second period would never end.
            await transport.DisposeAsync().AsTask().WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
            Assert.Empty(logs);
        }
        finally
        {
            releaseHandler.TrySetResult();
        }

        // What was left is still delivered, the warning among it.
        LogMessageEventArgs warning = await logs.WaitForAsync(TimeoutWarning, cancellationToken);
        Assert.Equal(WebDriverBiDiLogLevel.Warn, warning.Level);
        await logs.FlushAsync(connection.RaiseLogMessageEventAsync, cancellationToken);
        Assert.Single(logs.Messages, message => message == TimeoutWarning);
        Assert.Contains("Transport disconnected", logs.Messages);
    }

    [Fact]
    [Trait("Rule", "T-47")]
    public async Task TestStopWithoutShutdownTimeoutDoesNotWaitForDelivery()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource releaseHandler = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using TestTransport transport = new(new TestWebSocketConnection(), new TestTimeProvider()) { ShutdownTimeout = TimeSpan.Zero };
        transport.OnLogMessage.AddObserver(_ => releaseHandler.Task);
        await transport.ConnectAsync(Url, cancellationToken);
        try
        {
            await transport.DisconnectAsync(cancellationToken).WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

            Assert.Equal(TransportState.Disconnected, transport.State);
        }
        finally
        {
            releaseHandler.TrySetResult();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Rule", "E-50")]
    [Trait("Rule", "T-31")]
    public async Task TestCancelingAStopThatWaitsForDeliveryStillThrowsTheErrorsItTook(bool isErrorCollected)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        using CancellationTokenSource stopCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        TestTimeProvider timeProvider = new();
        await using TestTransport transport = new(new TestWebSocketConnection(), timeProvider) { EventHandlerExceptionBehavior = TransportErrorBehavior.Collect };
        await transport.ConnectAsync(Url, cancellationToken);
        InvalidOperationException collectedError = new("collected");
        if (isErrorCollected)
        {
            transport.CaptureEventHandlerError(collectedError);
        }

        // Read once the stop has been given the errors, to find how long it can still wait for delivery.
        timeProvider.TimestampReading = () =>
        {
            if (transport.State == TransportState.Disconnected)
            {
                stopCancellation.Cancel();
            }
        };
        Exception? exception = await Record.ExceptionAsync(() => transport.DisconnectAsync(stopCancellation.Token).WaitAsync(TestTimeouts.SafetyBound, cancellationToken));

        if (isErrorCollected)
        {
            Assert.Same(collectedError, Assert.Single(Assert.IsType<AggregateException>(exception).InnerExceptions));
        }
        else
        {
            Assert.Equal(stopCancellation.Token, Assert.IsAssignableFrom<OperationCanceledException>(exception).CancellationToken);
        }
    }

    [Theory]
    [InlineData(UnhandledErrorKind.ProtocolError, """{ "type": "event", "method": "protocol.event", "params": { "paramName": 1 } }""")]
    [InlineData(UnhandledErrorKind.UnknownMessage, """{ "unknown": "message" }""")]
    [InlineData(UnhandledErrorKind.UnexpectedError, """{ "type": "error", "id": null, "error": "unknown error", "message": "unexpected" }""")]
    [InlineData(UnhandledErrorKind.EventHandlerException, EventJson)]
    [Trait("Rule", "T-54")]
    public async Task TestOnlyAnIgnoredErrorIsLoggedAsIgnored(UnhandledErrorKind errorKind, string json)
    {
        string expectedPrefix = errorKind == UnhandledErrorKind.EventHandlerException
            ? "Ignored an exception from an event handler (event: protocol.event, observer: failing observer): handler failure"
            : $"Ignored an error ({errorKind}): ";

        LogMessageEventArgs ignored = Assert.Single(await GetMessagesOfIgnoredErrorsAsync(TransportErrorBehavior.Ignore, json));
        Assert.StartsWith(expectedPrefix, ignored.Message, StringComparison.Ordinal);
        Assert.Equal(WebDriverBiDiLogLevel.Warn, ignored.Level);
        Assert.Empty(await GetMessagesOfIgnoredErrorsAsync(TransportErrorBehavior.Collect, json));
    }

    [Theory]
    [InlineData(ObservableEventHandlerOptions.RunHandlerSynchronously, false)]
    [InlineData(ObservableEventHandlerOptions.RunHandlerAsynchronously, false)]
    [InlineData(ObservableEventHandlerOptions.RunHandlerAsynchronously, true)]
    [Trait("Rule", "E-17")]
    public async Task TestFailureOfALogHandlerIsReportedToEveryHandlerButItself(ObservableEventHandlerOptions handlerOptions, bool isCaptured)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        List<string> failingHandlerMessages = [];
        TaskCompletionSource<EventObserverErrorInfo> reported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection) { LogLevel = WebDriverBiDiLogLevel.Warn };
        EventObserver<LogMessageEventArgs> failingObserver = transport.OnLogMessage.AddObserver(Fail, handlerOptions, "failing observer");
        LogRecorder logs = new(transport.OnLogMessage);
        transport.OnEventHandlerErrorOccurred.AddObserver(e => reported.TrySetResult(e.ErrorInfo));

        if (isCaptured)
        {
            failingObserver.StartCapturingTasks();
        }

        await connection.RaiseLogMessageEventAsync("logged", WebDriverBiDiLogLevel.Warn);
        if (isCaptured)
        {
            // A captured failure that nobody collects is reported when the capture ends.
            await logs.WaitForAsync("logged", cancellationToken);
            failingObserver.StopCapturingTasks();
        }

        EventObserverErrorInfo errorInfo = await reported.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        Assert.Equal(failingObserver.Id, errorInfo.ObserverId);
        await logs.WaitForAsync("Ignored an exception from an event handler (event: transport.logMessage, observer: failing observer): log handler failure", cancellationToken);
        Assert.Equal(["logged"], failingHandlerMessages);

        Task Fail(LogMessageEventArgs e)
        {
            failingHandlerMessages.Add(e.Message);
            throw new InvalidOperationException("log handler failure");
        }
    }

    [Theory]
    [InlineData(ObservableEventHandlerOptions.RunHandlerSynchronously, TransportErrorBehavior.Ignore, 1, 0)]
    [InlineData(ObservableEventHandlerOptions.RunHandlerSynchronously, TransportErrorBehavior.Collect, 0, 2)]
    [InlineData(ObservableEventHandlerOptions.RunHandlerAsynchronously, TransportErrorBehavior.Ignore, 1, 0)]
    [InlineData(ObservableEventHandlerOptions.RunHandlerAsynchronously, TransportErrorBehavior.Collect, 0, 2)]
    [Trait("Rule", "E-17")]
    public async Task TestFailureOfAHandlerBeingToldOfAFailedLogHandlerIsNotReported(ObservableEventHandlerOptions handlerOptions, TransportErrorBehavior behavior, int expectedLogCount, int expectedCollectedCount)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        List<string> reportedFailures = [];
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection) { EventHandlerExceptionBehavior = behavior };
        await transport.ConnectAsync(Url, cancellationToken);
        LogRecorder ignoredErrors = new(transport.OnLogMessage, e => e.Message.StartsWith("Ignored", StringComparison.Ordinal));
        transport.OnLogMessage.AddObserver(e =>
        {
            if (e.Message == "logged")
            {
                throw new InvalidOperationException("log handler failure");
            }
        });
        transport.OnEventHandlerErrorOccurred.AddObserver(_ => Task.FromException(new InvalidOperationException("error handler failure")), handlerOptions);
        transport.OnEventHandlerErrorOccurred.AddObserver(e => reportedFailures.Add(e.ErrorInfo.Exception.Message));

        await connection.RaiseLogMessageEventAsync("logged", WebDriverBiDiLogLevel.Warn);

        // A flush waits for what the first failure added, as it follows that in the queue.
        await ignoredErrors.FlushAsync(connection.RaiseLogMessageEventAsync, cancellationToken);
        await ignoredErrors.FlushAsync(connection.RaiseLogMessageEventAsync, cancellationToken);
        Assert.Equal(["log handler failure"], reportedFailures);
        Assert.Equal(expectedLogCount, ignoredErrors.Count());
        Exception? stopException = await Record.ExceptionAsync(() => transport.DisconnectAsync(cancellationToken));
        Assert.Equal(expectedCollectedCount, (stopException as AggregateException)?.InnerExceptions.Count ?? 0);
    }

    [Fact]
    [Trait("Rule", "E-14")]
    public async Task TestDeliveryGoesOnWhenReportingAFailureThrows()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection);
        transport.AfterUnhandledErrorCaptured = () => throw new InvalidOperationException("override failure");
        transport.OnLogMessage.AddObserver(_ => throw new InvalidOperationException("log handler failure"));
        LogRecorder logs = new(transport.OnLogMessage, e => e.Message.StartsWith("logged", StringComparison.Ordinal));

        await connection.RaiseLogMessageEventAsync("logged first", WebDriverBiDiLogLevel.Warn);
        await connection.RaiseLogMessageEventAsync("logged last", WebDriverBiDiLogLevel.Warn);

        await logs.WaitForAsync("logged last", cancellationToken);
        Assert.Equal(["logged first", "logged last"], logs.Messages);
    }

    [Fact]
    [Trait("Rule", "E-2")]
    public async Task TestMessageIsDeliveredToThoseWhoObservedWhenItWasLogged()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource releaseFirst = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<string> earlierObserverMessages = [];
        await using TestReportingConnection connection = new();
        EventObserver<LogMessageEventArgs> earlierObserver = connection.OnLogMessage.AddObserver(async e =>
        {
            await releaseFirst.Task;
            earlierObserverMessages.Add(e.Message);
        });
        await connection.RaiseLogMessageEventAsync("first", WebDriverBiDiLogLevel.Warn);
        await connection.RaiseLogMessageEventAsync("second", WebDriverBiDiLogLevel.Warn);

        earlierObserver.Dispose();
        LogRecorder logs = new(connection.OnLogMessage);
        await connection.RaiseLogMessageEventAsync("third", WebDriverBiDiLogLevel.Warn);
        releaseFirst.SetResult();

        await logs.WaitForAsync("third", cancellationToken);
        Assert.Equal(["third"], logs.Messages);
        Assert.Equal(["first", "second"], earlierObserverMessages);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestHandlerRunsInTheExecutionContextOfTheOperationThatLogged(bool isFlowSuppressed)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        AsyncLocal<string?> ambientValue = new();
        List<string?> observedValues = [];
        await using TestReportingConnection connection = new();
        connection.OnLogMessage.AddObserver(_ => observedValues.Add(ambientValue.Value));
        LogRecorder logs = new(connection.OnLogMessage);

        ambientValue.Value = "first";
        LogInChosenContext("first");
        ambientValue.Value = "second";
        LogInChosenContext("second");

        await logs.WaitForAsync("second", cancellationToken);
        Assert.Equal(isFlowSuppressed ? [null, null] : ["first", "second"], observedValues);

        void LogInChosenContext(string message)
        {
            AsyncFlowControl? flowControl = isFlowSuppressed ? ExecutionContext.SuppressFlow() : null;
            try
            {
                Assert.True(connection.RaiseLogMessageEventAsync(message, WebDriverBiDiLogLevel.Warn).IsCompletedSuccessfully);
            }
            finally
            {
                flowControl?.Undo();
            }
        }
    }

    [Fact]
    [Trait("Rule", "E-47")]
    public async Task TestAFailureThatCannotBeReportedDoesNotStopDelivery()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        transport.OnLogMessage.AddObserver(_ => throw new UnreadableException());
        LogRecorder logs = new(transport.OnLogMessage);
        await transport.ConnectAsync(Url, cancellationToken);

        await connection.RaiseLogMessageEventAsync("first", WebDriverBiDiLogLevel.Warn);
        await connection.RaiseLogMessageEventAsync("second", WebDriverBiDiLogLevel.Warn);

        await logs.WaitForAsync("second", cancellationToken);
        Assert.Contains("first", logs.Messages);
    }

    [Fact]
    [Trait("Rule", "E-50")]
    public async Task TestDisposalWaitsForItsLastMessage()
    {
        // The handler of the last message does not return, so a disposal that waits for it reaches the limit and warns.
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource lastMessageReached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseHandler = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection, timeProvider) { EventHandlerExceptionBehavior = TransportErrorBehavior.Collect };
        transport.OnLogMessage.AddObserver(async e =>
        {
            if (e.Message == "Transport disconnected")
            {
                throw new InvalidOperationException("log handler failure");
            }

            if (e.Message.StartsWith("Errors of the session that no disconnect has thrown", StringComparison.Ordinal))
            {
                lastMessageReached.SetResult();
                await releaseHandler.Task;
            }
        });
        LogRecorder logs = new(transport.OnLogMessage);
        await transport.ConnectAsync(Url, cancellationToken);
        try
        {
            Task disposeTask = transport.DisposeAsync().AsTask();
            await lastMessageReached.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
            await timeProvider.AdvanceUntilCompletedAsync(disposeTask, transport.ShutdownTimeout + TimeSpan.FromMilliseconds(1), cancellationToken);
            await disposeTask;
        }
        finally
        {
            releaseHandler.TrySetResult();
        }

        await logs.FlushAsync(connection.RaiseLogMessageEventAsync, cancellationToken);
        Assert.Contains(TimeoutWarning, logs.Messages);
    }

    [Fact]
    [Trait("Rule", "T-32")]
    public async Task TestDisposalLogsTheFailureOfALogHandlerDuringIt()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        Transport transport = new(new TestWebSocketConnection()) { EventHandlerExceptionBehavior = TransportErrorBehavior.Collect };
        transport.OnLogMessage.AddObserver(e =>
        {
            if (e.Message == "Transport disconnected")
            {
                throw new InvalidOperationException("log handler failure");
            }
        });
        LogRecorder logs = new(transport.OnLogMessage);
        await transport.ConnectAsync(Url, cancellationToken);

        await transport.DisposeAsync();

        LogMessageEventArgs warning = Assert.Single(logs, entry => entry.Message.StartsWith("Errors of the session that no disconnect has thrown", StringComparison.Ordinal));
        Assert.Contains("log handler failure", warning.Message);
    }

    private static async Task<List<LogMessageEventArgs>> GetMessagesOfIgnoredErrorsAsync(TransportErrorBehavior behavior, string json)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection)
        {
            ProtocolErrorBehavior = behavior,
            UnknownMessageBehavior = behavior,
            UnexpectedErrorBehavior = behavior,
            EventHandlerExceptionBehavior = behavior,
        };
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(_ => throw new InvalidOperationException("handler failure"), description: "failing observer");
        LogRecorder logs = new(transport.OnLogMessage, e => e.Message.StartsWith("Ignored", StringComparison.Ordinal));
        await transport.ConnectAsync(Url, cancellationToken);
        await connection.RaiseDataReceivedEventAsync(json);

        // The stop waits for the message to be processed, and for what that logs to be delivered.
        Exception? stopException = await Record.ExceptionAsync(() => transport.DisconnectAsync(cancellationToken));
        Assert.Equal(behavior == TransportErrorBehavior.Collect, stopException is AggregateException);
        return [.. logs];
    }

    private sealed class UnreadableException : Exception
    {
        public override string Message => throw new InvalidOperationException("Simulated failure");
    }
}
