namespace WebDriverBiDi.Protocol;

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
}
