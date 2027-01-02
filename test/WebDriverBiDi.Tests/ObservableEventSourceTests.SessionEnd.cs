namespace WebDriverBiDi;

using System.Text;
using WebDriverBiDi.Protocol;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests of what the end of the session does to an event: it ends every wait for one that can no longer occur, and loses
/// nothing that was collected or captured before.
/// </summary>
public partial class ObservableEventSourceTests
{
    private const string Url = "ws://localhost";
    private const string EventJson = """{ "type": "event", "method": "protocol.event", "params": { "paramName": "paramValue" } }""";
    private const string UnknownJson = """{ "type": "unknown" }""";

    public enum Ending
    {
        Stop,
        Dispose,
        Loss,
        Terminate,
        NeverStarted,
    }

    [Theory]
    [InlineData(Ending.Stop)]
    [InlineData(Ending.Dispose)]
    [InlineData(Ending.Loss)]
    [InlineData(Ending.Terminate)]
    [InlineData(Ending.NeverStarted)]
    [Trait("Rule", "E-40")]
    [Trait("Rule", "E-41")]
    [Trait("Rule", "E-45")]
    public async Task TestEveryEndingEndsEveryWait(Ending ending)
    {
        ScriptedConnection connection = new();
        ScriptedTransport transport = new(connection) { UnknownMessageBehavior = TransportErrorBehavior.Terminate };
        BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        LateModule module = new(driver);

        // The custom module registers its event only after somebody has begun to wait for it.
        Task[] waits =
        [
            .. BeginWaits(module.OnCustomEvent),
            .. BeginWaits(driver.Log.OnEntryAdded),
            .. BeginWaits(driver.OnEventReceived),
            .. BeginWaits(driver.OnUnexpectedErrorReceived),
            .. BeginWaits(driver.OnUnknownMessageReceived),
            .. BeginWaits(transport.OnEventReceived),
            .. BeginWaits(transport.OnUnexpectedErrorReceived),
            .. BeginWaits(transport.OnUnknownMessageReceived),
            .. BeginWaits(driver.OnTransportDisconnected),
            .. BeginWaits(driver.OnConnectionLost),
            .. BeginWaits(transport.OnDisconnected),
            .. BeginWaits(transport.OnConnectionLost),
        ];
        module.Register();
        if (ending != Ending.NeverStarted)
        {
            await driver.StartAsync(Url, TestToken);
        }

        Assert.DoesNotContain(waits, wait => wait.IsCompleted);
        switch (ending)
        {
            case Ending.Stop:
                await WithinBoundAsync(driver.StopAsync(TestToken));
                break;
            case Ending.Loss:
                await connection.ReportRemoteDisconnectAsync();
                break;
            case Ending.Terminate:
                TaskCompletionSource captured = new(TaskCreationOptions.RunContinuationsAsynchronously);
                transport.OnCaptured = () => captured.TrySetResult();
                await DeliverAsync(connection, UnknownJson);
                await WithinBoundAsync(captured.Task);
                await Assert.ThrowsAsync<WebDriverBiDiException>(() => transport.SendCommandAsync(new TestCommandParameters("module.command"), TestToken));
                break;
            default:
                await WithinBoundAsync(driver.DisposeAsync().AsTask());
                break;
        }

        await WithinBoundAsync(Task.WhenAll(waits));
        await driver.DisposeAsync();
    }

    [Fact]
    [Trait("Rule", "E-30")]
    [Trait("Rule", "E-40")]
    [Trait("Rule", "E-42")]
    public async Task TestNoWaitEndsBeforeTheLastMessageHasBeenProcessed()
    {
        Gate stop = new();
        ScriptedConnection connection = new() { OnStop = _ => stop.PassAsync() };
        await using ScriptedTransport transport = new(connection);
        EventDataCollector<UnknownMessageReceivedEventArgs> readLater = transport.OnUnknownMessageReceived.AddDataCollector();
        EventDataCollector<UnknownMessageReceivedEventArgs> streamed = transport.OnUnknownMessageReceived.AddDataCollector();
        EventObserver<UnknownMessageReceivedEventArgs> observer = transport.OnUnknownMessageReceived.AddObserver(_ => { });
        observer.StartCapturingTasks();
        Task<int> streamTask = CountAsync(streamed);
        Task<Task[]> captureTask = observer.WaitForCapturedTasksAsync(10, Timeout.InfiniteTimeSpan, TestToken);
        await transport.ConnectAsync(Url, TestToken);

        Task stopTask = transport.DisconnectAsync(TestToken);
        await stop.Reached;
        await DeliverAsync(connection, UnknownJson);
        await DeliverAsync(connection, UnknownJson);
        Assert.False(streamTask.IsCompleted);
        Assert.False(captureTask.IsCompleted);
        stop.Open();
        await WithinBoundAsync(stopTask);

        Assert.Equal(2, await WithinBoundAsync(streamTask));
        Assert.Equal(2, (await WithinBoundAsync(captureTask)).Length);
        Assert.Equal(2, readLater.TakeCollectedEventData().Count);

        // The wait ended as it does when its time is up, so the capture goes on.
        Assert.True(observer.IsCapturing);
    }

    [Fact]
    [Trait("Rule", "E-40")]
    [Trait("Rule", "T-30")]
    public async Task TestWaitsEndAlthoughAHandlerIsStillRunning()
    {
        Gate handler = new();
        TestTimeProvider timeProvider = new();
        ScriptedConnection connection = new();
        await using ScriptedTransport transport = new(connection, timeProvider);
        EventDataCollector<UnknownMessageReceivedEventArgs> collector = transport.OnUnknownMessageReceived.AddDataCollector();
        transport.OnUnknownMessageReceived.AddObserver(_ => handler.PassAsync());
        Task<int> streamTask = CountAsync(collector);
        await transport.ConnectAsync(Url, TestToken);
        await DeliverAsync(connection, UnknownJson);
        await handler.Reached;

        Task stopTask = transport.DisconnectAsync(TestToken);
        await timeProvider.AdvanceUntilCompletedAsync(stopTask, transport.ShutdownTimeout, TestToken);
        await stopTask;

        Assert.Equal(1, await WithinBoundAsync(streamTask));
        handler.Open();
    }

    [Fact]
    [Trait("Rule", "E-43")]
    public async Task TestWhatIsAddedAfterTheSessionEndsAtOnce()
    {
        bool isHandlerCalled = false;
        ScriptedConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new ScriptedTransport(connection));
        await driver.StartAsync(Url, TestToken);
        await WithinBoundAsync(driver.StopAsync(TestToken));

        await using EventDataCollector<Log.EntryAddedEventArgs> collector = driver.Log.OnEntryAdded.AddDataCollector();
        TaskCompletionSource completed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        driver.Log.OnEntryAdded.ToObservable().Subscribe(new DelegateObserver<Log.EntryAddedEventArgs>(onCompleted: () => completed.SetResult()));
        EventObserver<Log.EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(_ => isHandlerCalled = true);
        observer.StartCapturingTasks();

        // Neither has anything to wait for, even for a moment.
        Task<int> streamTask = CountAsync(collector);
        Assert.True(streamTask.IsCompleted);
        Assert.Equal(0, await streamTask);
        Assert.Empty(collector.TakeCollectedEventData());
        await WithinBoundAsync(completed.Task);
        Task<Task[]> captureTask = observer.WaitForCapturedTasksAsync(1, Timeout.InfiniteTimeSpan, TestToken);
        Assert.True(captureTask.IsCompleted);
        Assert.Empty(await captureTask);
        Assert.False(isHandlerCalled);
    }

    [Fact]
    [Trait("Rule", "E-40")]
    public async Task TestAFailedStartLeavesTheWaitsForTheNextOne()
    {
        ScriptedConnection connection = new() { OnStart = _ => throw new InvalidOperationException("start failure") };
        ScriptedTransport transport = new(connection);
        EventDataCollector<UnknownMessageReceivedEventArgs> collector = transport.OnUnknownMessageReceived.AddDataCollector();
        Task<int> streamTask = CountAsync(collector);
        await Assert.ThrowsAnyAsync<Exception>(() => transport.ConnectAsync(Url, TestToken));

        connection.OnStart = null;
        await transport.ConnectAsync(Url, TestToken);
        await DeliverAsync(connection, UnknownJson);
        await WithinBoundAsync(transport.DisposeAsync().AsTask());

        Assert.Equal(1, await WithinBoundAsync(streamTask));
    }

    [Fact]
    [Trait("Rule", "E-41")]
    public async Task TestWaitsForDiagnosticEventsGoOnUntilTheyAreDisposed()
    {
        ScriptedConnection connection = new();
        ScriptedTransport transport = new(connection);
        BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        EventDataCollector<LogMessageEventArgs> collector = driver.OnLogMessage.AddDataCollector(e => e.Message == "late");
        EventObserver<LogMessageEventArgs> observer = driver.OnLogMessage.AddObserver(_ => { });
        Task<int> streamTask = CountAsync(collector);
        await driver.StartAsync(Url, TestToken);
        await WithinBoundAsync(driver.DisposeAsync().AsTask());
        observer.StartCapturingTasks();
        Task<Task[]> captureTask = observer.WaitForCapturedTasksAsync(1, Timeout.InfiniteTimeSpan, TestToken);

        await connection.RaiseLogMessageEventAsync("late", WebDriverBiDiLogLevel.Warn);

        _ = Assert.Single(await WithinBoundAsync(captureTask));
        Assert.False(streamTask.IsCompleted);
        collector.Dispose();
        Assert.Equal(1, await WithinBoundAsync(streamTask));
    }

    [Theory]
    [InlineData(ObservableEventHandlerOptions.RunHandlerSynchronously)]
    [InlineData(ObservableEventHandlerOptions.RunHandlerAsynchronously)]
    [Trait("Rule", "E-22")]
    [Trait("Rule", "E-41")]
    [Trait("Rule", "T-24")]
    public async Task TestEndEventsAreCollectedAndCapturedBeforeTheWaitsForThemEnd(ObservableEventHandlerOptions handlerOptions)
    {
        Gate handler = new();
        ScriptedConnection connection = new();
        ScriptedTransport transport = new(connection);
        BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        List<string> reported = [];
        driver.OnEventHandlerErrorOccurred.AddObserver(e => reported.Add(e.ErrorInfo.Exception.Message));
        EventDataCollector<ConnectionLostEventArgs> collector = driver.OnConnectionLost.AddDataCollector(_ => true);
        EventObserver<TransportDisconnectedEventArgs> observer = driver.OnTransportDisconnected.AddObserver(
            async _ =>
            {
                await handler.PassAsync(true);
                throw new InvalidOperationException("captured failure");
            },
            handlerOptions);
        observer.StartCapturingTasks();
        Task<Task[]> captureTask = observer.WaitForCapturedTasksAsync(2, Timeout.InfiniteTimeSpan, TestToken);
        Task<int> streamTask = CountAsync(collector);
        await driver.StartAsync(Url, TestToken);

        await connection.ReportRemoteDisconnectAsync();
        await WithinBoundAsync(driver.DisposeAsync().AsTask());

        // The handler is still blocking its thread.
        Task handlerTask = Assert.Single(await WithinBoundAsync(captureTask));
        Assert.Equal(1, await WithinBoundAsync(streamTask));
        Assert.False(handlerTask.IsCompleted);
        handler.Open();
        Assert.Equal("captured failure", (await Assert.ThrowsAsync<InvalidOperationException>(() => WithinBoundAsync(handlerTask))).Message);

        // Diagnostic events are delivered in order, so a report of the failure would have been delivered before this message.
        LogRecorder logs = new(driver.OnLogMessage);
        await connection.RaiseLogMessageEventAsync("after", WebDriverBiDiLogLevel.Warn);
        await logs.WaitForAsync("after", TestToken);
        Assert.Empty(reported);
    }

    [Theory]
    [Trait("Rule", "T-29")]
    [Trait("Rule", "T-30")]
    [Trait("Rule", "T-43")]
    [Trait("Rule", "T-48")]
    [InlineData("transport")]
    [InlineData("module")]
    [InlineData("driver")]
    public async Task TestNothingIsProcessedOnceTheTimeForItIsUp(string blockedEvent)
    {
        TestTimeProvider timeProvider = new();
        Gate handler = new();
        Gate returned = new();
        List<string> called = [];
        ScriptedConnection connection = new();
        ScriptedTransport transport = new(connection, timeProvider);
        LogRecorder warnings = new(transport.OnLogMessage, entry => entry.Level == WebDriverBiDiLogLevel.Warn);

        // The driver observes the transport too, so this comes before its own observers.
        transport.OnEventReceived.AddObserver(_ => EnterAsync("transport"));
        BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        TestProtocolModule module = new(driver);
        driver.RegisterModule(module);

        // Each event has an observer that can block, and one after it.
        transport.OnEventReceived.AddObserver(_ => called.Add("transport after"));
        module.OnEventInvoked.AddObserver(_ => EnterAsync("module"));
        module.OnEventInvoked.AddObserver(_ => called.Add("module after"));
        driver.OnEventReceived.AddObserver(_ => EnterAsync("driver"));
        driver.OnEventReceived.AddObserver(_ => called.Add("driver after"));
        await driver.StartAsync(Url, TestToken);
        TrackingMemoryOwner handledMessage = await DeliverAsync(connection, EventJson);
        await handler.Reached;
        TrackingMemoryOwner[] queuedMessages = [await DeliverAsync(connection, EventJson), await DeliverAsync(connection, EventJson)];

        Task stopTask = driver.StopAsync(TestToken);
        await timeProvider.AdvanceUntilCompletedAsync(stopTask, transport.ShutdownTimeout, TestToken);
        await stopTask;
        Assert.All(queuedMessages, message => Assert.True(message.IsDisposed));
        Assert.False(handledMessage.IsDisposed);
        Assert.Equal(0, transport.ReleaseCount);
        transport.OnRelease = () => returned.PassAsync();
        handler.Open();
        await returned.Reached;
        returned.Open();

        string[] allCalls = ["transport", "module", "module after", "driver", "driver after", "transport after"];
        Assert.Equal(allCalls.Take(Array.IndexOf(allCalls, blockedEvent) + 1), called);
        Assert.True(handledMessage.IsDisposed);
        await warnings.FlushAsync(connection.RaiseLogMessageEventAsync, TestToken);
        Assert.Contains(warnings, entry => entry.Message.StartsWith("Timed out waiting for message processing to complete", StringComparison.Ordinal));
        Assert.Contains("Discarded 2 message(s) received but not processed when the session ended", warnings.Messages);
        await driver.DisposeAsync();

        Task EnterAsync(string name)
        {
            called.Add(name);
            return name == blockedEvent ? handler.PassAsync() : Task.CompletedTask;
        }
    }

    private static async Task<TrackingMemoryOwner> DeliverAsync(ScriptedConnection connection, string json)
    {
        TrackingMemoryOwner owner = new(Encoding.UTF8.GetBytes(json));
        await connection.DeliverAsync(owner, owner.Length);
        return owner;
    }

    // Begins one wait of each kind, none of which has a limit.
    private static Task[] BeginWaits<T>(ObservableEvent<T> observableEvent)
        where T : WebDriverBiDiEventArgs
    {
        TaskCompletionSource completed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        observableEvent.ToObservable().Subscribe(new DelegateObserver<T>(onCompleted: () => completed.SetResult()));
        EventObserver<T> observer = observableEvent.AddObserver(_ => { });
        observer.StartCapturingTasks();
        EventObserver<T> removedObserver = observableEvent.AddObserver(_ => { });
        removedObserver.StartCapturingTasks();
        removedObserver.Unobserve();
        return
        [
            CountAsync(observableEvent.AddDataCollector()),
            completed.Task,
            observer.WaitForCapturedTasksAsync(5, Timeout.InfiniteTimeSpan, TestToken),
            observer.WaitForCapturedTasksCompleteAsync(5, Timeout.InfiniteTimeSpan, TestToken),
            removedObserver.WaitForCapturedTasksAsync(5, Timeout.InfiniteTimeSpan, TestToken),
        ];
    }

    private static async Task<int> CountAsync<T>(EventDataCollector<T> collector)
        where T : WebDriverBiDiEventArgs
    {
        int count = 0;
        await foreach (T item in collector.Events)
        {
            count++;
        }

        return count;
    }
}
