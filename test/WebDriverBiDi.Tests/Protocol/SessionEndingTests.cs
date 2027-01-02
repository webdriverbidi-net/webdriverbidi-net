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
    [Trait("Rule", "T-17")]
    public async Task TestDisposalDuringAStopLeavesReceivedMessagesToBeProcessed()
    {
        const int MessageCount = 5;
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource handlerEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseHandler = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int handledCount = 0;
        TestTimeProvider timeProvider = new();
        StallingStopConnection connection = new(timeProvider);
        TestTransport transport = new(connection, timeProvider);
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        transport.OnEventReceived.AddObserver(async _ =>
        {
            handlerEntered.TrySetResult();
            await releaseHandler.Task;
            handledCount++;
        });
        await transport.ConnectAsync(Url, cancellationToken);
        for (int i = 0; i < MessageCount; i++)
        {
            await connection.RaiseDataReceivedEventAsync(EventJson);
        }

        await handlerEntered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        Task stopTask = transport.DisconnectAsync(cancellationToken);
        await connection.StopEntered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        Task disposeTask = transport.DisposeAsync().AsTask();
        connection.ReleaseStop.TrySetResult();
        releaseHandler.TrySetResult();
        await disposeTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        await stopTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        Assert.Equal(MessageCount, handledCount);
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
            if (command?.IsCanceled == true)
            {
                // The search is over, and the messages are being discarded.
                return;
            }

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
    [Trait("Rule", "T-31")]
    [Trait("Rule", "T-32")]
    public async Task TestErrorThatArisesAfterAStopHasThrownIsLogged()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection, new TestTimeProvider())
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Collect,
        };
        LogRecorder logs = new(transport.OnLogMessage, entry => entry.Level == WebDriverBiDiLogLevel.Warn);
        await transport.ConnectAsync(Url, cancellationToken);
        transport.CaptureEventHandlerError(new InvalidOperationException("first"));
        AggregateException exception = await Assert.ThrowsAsync<AggregateException>(async () => await transport.DisconnectAsync(cancellationToken));
        Assert.Equal("first", Assert.Single(exception.InnerExceptions).Message);

        transport.CaptureEventHandlerError(new InvalidOperationException("second"));

        await transport.DisconnectAsync(cancellationToken);
        await logs.WaitForAsync("An error (EventHandlerException) arose after the session had ended: second", cancellationToken);
    }

    [Fact]
    public async Task TestDisposalLogsAnErrorThatNoStopHasThrown()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestTimeProvider timeProvider = new();
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection, timeProvider)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Collect,
        };
        BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        LogRecorder warnings = new(driver.OnLogMessage, e => e.Level == WebDriverBiDiLogLevel.Warn);
        await driver.StartAsync(Url, cancellationToken);
        transport.CaptureEventHandlerError(new InvalidOperationException("simulated handler failure"));
        Task disposeTask = driver.DisposeAsync().AsTask();
        await timeProvider.AdvanceUntilCompletedAsync(disposeTask, transport.ShutdownTimeout, cancellationToken);
        await disposeTask;

        await warnings.FlushAsync(connection.RaiseLogMessageEventAsync, cancellationToken);
        Assert.Single(warnings.Messages, warning => warning.Contains("simulated handler failure", StringComparison.Ordinal));

        // Each error is reported once.
        await transport.DisconnectAsync(cancellationToken);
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
        StallingStopConnection connection = new(timeProvider);
        TestTransport transport = new(connection, timeProvider)
        {
            EventHandlerExceptionBehavior = TransportErrorBehavior.Collect,
        };
        await transport.ConnectAsync(Url, cancellationToken);
        InvalidOperationException collectedError = new("simulated handler failure");
        transport.CaptureEventHandlerError(collectedError);
        Task stopTask = transport.DisconnectAsync(cancellationToken);
        await connection.StopEntered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        // The connection gives up the stop that stalls, which lets the stop and the disposal both finish.
        TimeSpan step = transport.ShutdownTimeout + connection.ShutdownTimeout;
        Task disposeTask = transport.DisposeAsync().AsTask();
        await timeProvider.AdvanceUntilCompletedAsync(disposeTask, step, cancellationToken);
        await disposeTask;
        connection.ReleaseStop.TrySetResult();

        AggregateException exception = await Assert.ThrowsAsync<AggregateException>(async () => await stopTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken));
        Assert.Same(collectedError, Assert.Single(exception.InnerExceptions));
    }

    [Fact]
    [Trait("Rule", "T-21")]
    public async Task TestCanceledStopLeavesAnAnsweredCommandToItsReply()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource handlerEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseHandler = new(TaskCreationOptions.RunContinuationsAsynchronously);
        StallingStopConnection connection = new();
        await using TestTransport transport = new(connection, new TestTimeProvider());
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
            await connection.RaiseDataReceivedEventAsync(EventJson);
            await handlerEntered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
            await connection.RaiseDataReceivedEventAsync($$"""{ "type": "success", "id": {{answered.CommandId}}, "result": { "value": "answer" } }""");

            // The command with no reply ends before the connection is stopped.
            using CancellationTokenSource stopCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            Task stopTask = transport.DisconnectAsync(stopCancellation.Token);
            await connection.StopEntered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
            Assert.True(unanswered.IsCanceled);
            stopCancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await stopTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken));

            connection.ReleaseStop.TrySetResult();
            releaseHandler.TrySetResult();
            Assert.True(await answered.WaitForCompletionAsync(TestTimeouts.SafetyBound, cancellationToken));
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
    public async Task TestStopWithoutShutdownTimeoutCancelsPendingCommands()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using TestTransport transport = new(new TestWebSocketConnection(), new TestTimeProvider())
        {
            ShutdownTimeout = TimeSpan.Zero,
        };
        await transport.ConnectAsync(Url, cancellationToken);
        Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), cancellationToken);

        await transport.DisconnectAsync(cancellationToken);

        Assert.True(command.IsCanceled);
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

    private sealed class StallingStopConnection(TimeProvider? timeProvider = null) : TestWebSocketConnection(timeProvider)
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
