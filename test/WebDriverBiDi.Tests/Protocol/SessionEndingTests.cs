namespace WebDriverBiDi.Protocol;

using System.Buffers;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests that ending a session finishes within its documented timeouts, whatever holds it up. Each test runs on a
/// virtual clock, so that a wait that is not needed never ends; a test that fails leaves its transport undisposed, as
/// disposing it would wait too.
/// </summary>
public class SessionEndingTests
{
    private const string EventJson = """{ "type": "event", "method": "protocol.event", "params": { "paramName": "paramValue" } }""";
    private const string Url = "ws://localhost";

    [Theory]
    [InlineData(-1)]
    [InlineData(60000)]
    public async Task TestDriverDisposalDoesNotWaitForTheConnectionBeyondShutdownTimeout(int connectionLockTimeoutMilliseconds)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new()
        {
            // The connection's own disposal waits on the real clock, which this test does not measure.
            ShutdownTimeout = TimeSpan.Zero,
            StartBarrierReached = new(TaskCreationOptions.RunContinuationsAsynchronously),
            StartBarrier = new(TaskCreationOptions.RunContinuationsAsynchronously),
        };
        TestTransport transport = new(connection, timeProvider)
        {
            ConnectionLockTimeout = TimeSpan.FromMilliseconds(connectionLockTimeoutMilliseconds),
        };
        BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        Task startTask = driver.StartAsync(Url, cancellationToken);
        await connection.StartBarrierReached.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        // The connection ignores the cancellation of its start, and so holds the lock until the barrier is released.
        long startTimestamp = timeProvider.GetTimestamp();
        Task disposeTask = driver.DisposeAsync().AsTask();
        try
        {
            await timeProvider.AdvanceUntilCompletedAsync(disposeTask, transport.ShutdownTimeout + TimeSpan.FromMilliseconds(1), cancellationToken);
            await disposeTask;
        }
        finally
        {
            connection.StartBarrier.TrySetResult();
        }

        TimeSpan elapsed = timeProvider.GetElapsedTime(startTimestamp);

        Assert.InRange(elapsed, transport.ShutdownTimeout, transport.ShutdownTimeout + TimeSpan.FromSeconds(1));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await startTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken));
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
            if (e.Message == "Timed out waiting for message processing to complete during shutdown")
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
    public async Task TestStopEndsACommandThatAHandlerWaitsForWhileMessagesAreQueued()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource commandSent = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<bool> commandOutcomes = [];
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection, new TestTimeProvider());
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(async _ =>
        {
            if (commandSent.Task.IsCompleted)
            {
                return;
            }

            Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken);
            commandSent.TrySetResult();
            await command.WaitForCompletionAsync(Timeout.InfiniteTimeSpan, cancellationToken);
            commandOutcomes.Add(command.IsCanceled);
        });
        await transport.ConnectAsync(Url, cancellationToken);
        await connection.RaiseDataReceivedEventAsync(EventJson);
        await commandSent.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        await connection.RaiseDataReceivedEventAsync(EventJson);

        // Nothing advances the clock, so a stop that waited out a timeout would not finish.
        await transport.DisconnectAsync(cancellationToken).WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        Assert.True(Assert.Single(commandOutcomes));
        await transport.DisposeAsync();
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
        Assert.Equal(TransportState.Disconnected, transport.State);
        await transport.DisposeAsync();
    }

    [Fact]
    public async Task TestStopDuringASendIsNotReportedAsALostConnection()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        int lossCount = 0;
        StallingSendConnection connection = new() { IsLossReportedWhenStopped = true };
        Transport transport = new(connection);
        transport.OnConnectionLost.AddObserver(_ =>
        {
            Interlocked.Increment(ref lossCount);
        });
        await transport.ConnectAsync("custom://remote", cancellationToken);
        connection.IsSendStalled = true;
        Task blockedSendTask = transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken);
        await connection.SendStalled.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        await transport.DisconnectAsync(cancellationToken).WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        await Assert.ThrowsAsync<WebDriverBiDiConnectionException>(async () => await blockedSendTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken));
        await transport.DisposeAsync();
        Assert.Equal(0, lossCount);
    }

    [Fact]
    public async Task TestStopLeavesACommandWhoseReplyIsQueuedToBeCompleted()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource handlerEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseHandler = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection, new TestTimeProvider());
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(async _ =>
        {
            handlerEntered.TrySetResult();
            await releaseHandler.Task;
        });
        await transport.ConnectAsync(Url, cancellationToken);
        Command answeredCommand = await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken);
        Command unansweredCommand = await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken);
        await connection.RaiseDataReceivedEventAsync(EventJson);
        await handlerEntered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        await connection.RaiseDataReceivedEventAsync($$"""{ "type": "success", "id": {{answeredCommand.CommandId}}, "result": { "value": "command result value" } }""");

        Task disconnectTask = transport.DisconnectAsync(cancellationToken);
        Assert.True(await unansweredCommand.WaitForCompletionAsync(Timeout.InfiniteTimeSpan, cancellationToken).WaitAsync(TestTimeouts.SafetyBound, cancellationToken));
        Assert.True(unansweredCommand.IsCanceled);
        Assert.False(answeredCommand.IsCanceled);
        releaseHandler.TrySetResult();
        await disconnectTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        Assert.True(answeredCommand.TryGetResult(out CommandResult? result));
        Assert.Equal("command result value", Assert.IsType<TestCommandResult>(result).Value);
        await transport.DisposeAsync();
    }

    [Fact]
    public async Task TestDisposalDuringAStopLeavesReceivedMessagesToBeProcessed()
    {
        const int MessageCount = 5;
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource handlerEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseHandler = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource allHandled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int handledCount = 0;
        TestTimeProvider timeProvider = new();
        StallingStopConnection connection = new();
        TestTransport transport = new(connection, timeProvider);
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(async _ =>
        {
            handlerEntered.TrySetResult();
            await releaseHandler.Task;
            if (++handledCount == MessageCount)
            {
                allHandled.TrySetResult();
            }
        });
        await transport.ConnectAsync(Url, cancellationToken);
        for (int i = 0; i < MessageCount; i++)
        {
            await connection.RaiseDataReceivedEventAsync(EventJson);
        }

        await handlerEntered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        Task stopTask = transport.DisconnectAsync(cancellationToken);
        await connection.StopEntered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        // The disposal gives up waiting for the stop, and closes the queue the stop has yet to look through.
        TimeSpan step = transport.ShutdownTimeout + connection.ShutdownTimeout;
        Task disposeTask = transport.DisposeAsync().AsTask();
        await timeProvider.AdvanceUntilCompletedAsync(disposeTask, step, cancellationToken);
        await disposeTask;
        connection.ReleaseStop.TrySetResult();
        await timeProvider.AdvanceUntilCompletedAsync(stopTask, step, cancellationToken);
        await stopTask;
        releaseHandler.TrySetResult();

        await allHandled.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        Assert.Equal(0, transport.IncomingQueueDepth);
    }

    [Fact]
    public async Task TestReceivingIsNotHeldUpByParsing()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource parseEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using ManualResetEventSlim releaseParse = new();
        TestWebSocketConnection connection = new();
        await using ParseObservingTransport transport = new(connection, new TestTimeProvider());
        transport.ParseObserver = () =>
        {
            parseEntered.TrySetResult();
            releaseParse.Wait(TestTimeouts.SafetyBound);
        };
        await transport.ConnectAsync(Url, cancellationToken);
        try
        {
            await connection.RaiseDataReceivedEventAsync(EventJson);
            await parseEntered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

            await Task.Run(() => connection.RaiseDataReceivedEventAsync(EventJson), cancellationToken).WaitAsync(TestTimeouts.SafetyBound / 2, cancellationToken);
            Assert.Equal(1, transport.IncomingQueueDepth);
        }
        finally
        {
            releaseParse.Set();
        }
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public async Task TestStopParsesQueuedMessagesOnlyForAPendingCommandAndUntilShutdownTimeout(bool hasPendingCommand, int expectedParseCount)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource handlerEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseHandler = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new();
        await using ParseObservingTransport transport = new(connection, timeProvider);
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(async _ =>
        {
            handlerEntered.TrySetResult();
            await releaseHandler.Task;
        });
        await transport.ConnectAsync(Url, cancellationToken);
        Command? command = hasPendingCommand ? await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken) : null;
        for (int i = 0; i < 4; i++)
        {
            await connection.RaiseDataReceivedEventAsync(EventJson);
        }

        await handlerEntered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        int parseCount = 0;
        transport.ParseObserver = () =>
        {
            // Parsing the first of the three queued messages takes all the time there is.
            parseCount++;
            timeProvider.Advance(transport.ShutdownTimeout);
        };
        Task stopTask = transport.DisconnectAsync(cancellationToken);
        if (!hasPendingCommand)
        {
            // Otherwise only the parsing takes time, so that the stop cannot run out of it before then.
            await timeProvider.AdvanceUntilCompletedAsync(stopTask, transport.ShutdownTimeout, cancellationToken);
        }

        await stopTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        int parseCountDuringStop = parseCount;
        transport.ParseObserver = null;
        releaseHandler.TrySetResult();

        Assert.Equal(expectedParseCount, parseCountDuringStop);
        Assert.Equal(hasPendingCommand, command?.IsCanceled ?? false);
    }

    [Fact]
    public async Task TestErrorCollectedAfterAStopHasThrownIsThrownByTheNextStop()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using TestTransport transport = new(new TestWebSocketConnection(), new TestTimeProvider())
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Collect,
        };
        await transport.ConnectAsync(Url, cancellationToken);

        foreach (string message in new string[] { "first", "second" })
        {
            transport.CaptureEventHandlerError(new InvalidOperationException(message));
            AggregateException exception = await Assert.ThrowsAsync<AggregateException>(async () => await transport.DisconnectAsync(cancellationToken));
            Assert.Equal(message, Assert.Single(exception.InnerExceptions).Message);
        }

        await transport.DisconnectAsync(cancellationToken);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestDisposalLogsAnErrorThatNoStopHasThrown(bool isLockHeld)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new();
        TaskCompletionSource releaseLock = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource lockHeld = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestTransport transport = new(connection, timeProvider)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Collect,
        };
        BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        List<string> warnings = [];
        driver.OnLogMessage.AddObserver(e =>
        {
            if (e.Level == WebDriverBiDiLogLevel.Warn)
            {
                warnings.Add(e.Message);
            }
        });
        await driver.StartAsync(Url, cancellationToken);
        transport.CaptureEventHandlerError(new InvalidOperationException("simulated handler failure"));
        Task sendTask = Task.CompletedTask;
        if (isLockHeld)
        {
            connection.SendWebSocketDataOverride = async _ =>
            {
                lockHeld.TrySetResult();
                await releaseLock.Task;
            };
            sendTask = transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken);
            await lockHeld.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        }

        Task disposeTask = driver.DisposeAsync().AsTask();
        await timeProvider.AdvanceUntilCompletedAsync(disposeTask, transport.ShutdownTimeout, cancellationToken);
        await disposeTask;
        releaseLock.TrySetResult();
        await Record.ExceptionAsync(async () => await sendTask).AsTask().WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        Assert.Single(warnings, warning => warning.Contains("simulated handler failure", StringComparison.Ordinal));

        // Left in place only for a stop that may hold the lock.
        Exception? laterStopException = await Record.ExceptionAsync(async () => await transport.DisconnectAsync(cancellationToken));
        Assert.Equal(isLockHeld, laterStopException is AggregateException);
    }

    [Fact]
    public async Task TestStopAfterDisposalDoesNotThrowTheErrorsDisposalLogged()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestTransport transport = new(new TestWebSocketConnection(), new TestTimeProvider())
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Collect,
        };
        await transport.ConnectAsync(Url, cancellationToken);
        transport.CaptureEventHandlerError(new InvalidOperationException("simulated handler failure"));

        await transport.DisposeAsync();
        await transport.DisconnectAsync(cancellationToken);
    }

    [Fact]
    public async Task TestStopOverlappedByADisposalStillThrowsCollectedErrors()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestTimeProvider timeProvider = new();
        StallingStopConnection connection = new();
        TestTransport transport = new(connection, timeProvider)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Collect,
        };
        await transport.ConnectAsync(Url, cancellationToken);
        InvalidOperationException collectedError = new("simulated handler failure");
        transport.CaptureEventHandlerError(collectedError);
        Task stopTask = transport.DisconnectAsync(cancellationToken);
        await connection.StopEntered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        // The disposal gives up waiting for the stop, and finishes first.
        TimeSpan step = transport.ShutdownTimeout + connection.ShutdownTimeout;
        Task disposeTask = transport.DisposeAsync().AsTask();
        await timeProvider.AdvanceUntilCompletedAsync(disposeTask, step, cancellationToken);
        await disposeTask;
        connection.ReleaseStop.TrySetResult();

        AggregateException exception = await Assert.ThrowsAsync<AggregateException>(async () => await stopTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken));
        Assert.Same(collectedError, Assert.Single(exception.InnerExceptions));
    }

    [Fact]
    public async Task TestCanceledStopLeavesAnAnsweredCommandToItsReply()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource handlerEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseHandler = new(TaskCreationOptions.RunContinuationsAsynchronously);
        StallingStopConnection connection = new();
        await using TestTransport transport = new(connection, new TestTimeProvider())
        {
            LogLevel = WebDriverBiDiLogLevel.Info,
        };
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(async _ =>
        {
            handlerEntered.TrySetResult();
            await releaseHandler.Task;
        });
        await transport.ConnectAsync(Url, cancellationToken);
        try
        {
            Command answered = await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken);
            Command unanswered = await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken);

            // Logged once the stop has given up its waits, and before it cancels the commands still pending.
            bool? isUnansweredCanceledFirst = null;
            transport.OnLogMessage.AddObserver(async e =>
            {
                if (e.Message == "Transport disconnected")
                {
                    isUnansweredCanceledFirst = unanswered.IsCanceled;
                    releaseHandler.TrySetResult();
                    await answered.WaitForCompletionAsync(TestTimeouts.SafetyBound, cancellationToken);
                }
            });
            await connection.RaiseDataReceivedEventAsync(EventJson);
            await handlerEntered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
            await connection.RaiseDataReceivedEventAsync($$"""{ "type": "success", "id": {{answered.CommandId}}, "result": { "value": "answer" } }""");

            using CancellationTokenSource stopCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            Task stopTask = transport.DisconnectAsync(stopCancellation.Token);
            await connection.StopEntered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
            stopCancellation.Cancel();
            connection.ReleaseStop.TrySetResult();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await stopTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken));

            Assert.True(isUnansweredCanceledFirst);
            Assert.False(answered.IsCanceled);
            Assert.True(answered.TryGetResult(out _));
        }
        finally
        {
            connection.ReleaseStop.TrySetResult();
            releaseHandler.TrySetResult();
        }
    }

    [Fact]
    public async Task TestStopWithoutShutdownTimeoutCancelsPendingCommandsBeforeItLogs()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using TestTransport transport = new(new TestWebSocketConnection(), new TestTimeProvider())
        {
            LogLevel = WebDriverBiDiLogLevel.Info,
            ShutdownTimeout = TimeSpan.Zero,
        };
        await transport.ConnectAsync(Url, cancellationToken);
        Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken);

        // An observer may wait for a handler that is itself waiting for the command.
        bool? isCanceledFirst = null;
        transport.OnLogMessage.AddObserver(e =>
        {
            if (e.Message == "Transport disconnected")
            {
                isCanceledFirst = command.IsCanceled;
            }
        });
        await transport.DisconnectAsync(cancellationToken);

        Assert.True(isCanceledFirst);
    }

    private sealed class ParseObservingTransport(WebSocketConnection connection, TimeProvider timeProvider) : TestTransport(connection, timeProvider)
    {
        public Action? ParseObserver { get; set; }

        protected override IncomingMessage CreateIncomingMessage(IMemoryOwner<byte> owner, int length)
        {
            return new IncomingMessage(owner, length, document =>
            {
                this.ParseObserver?.Invoke();
                return document;
            });
        }
    }

    private sealed class StallingStopConnection : TestWebSocketConnection
    {
        public TaskCompletionSource StopEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource ReleaseStop { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task StopConnectionAsync(CancellationToken cancellationToken)
        {
            this.StopEntered.TrySetResult();
            await this.ReleaseStop.Task;
        }
    }

    // A custom connection whose remote end stops reading, and which does nothing of its own to end a send.
    private sealed class StallingSendConnection : Connection
    {
        private readonly TaskCompletionSource<bool> connectionLost = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource sendStalled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool isOpen;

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
