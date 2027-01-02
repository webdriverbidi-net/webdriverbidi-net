namespace WebDriverBiDi.Protocol;

using System.Text;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests the rules of the events specification for the end of the session: that it ends every wait for an event that can no
/// longer occur, and loses nothing that was collected or captured before.
/// </summary>
public class EventSessionEndTests
{
    private const string Url = "ws://localhost";
    private const string EventJson = """{ "type": "event", "method": "protocol.event", "params": { "paramName": "paramValue" } }""";
    private const string UnknownJson = """{ "type": "unknown" }""";
    private const string ErrorJson = """{ "type": "error", "id": null, "error": "unknown error", "message": "unexpected" }""";

    public enum Ending
    {
        Stop,
        Dispose,
        Loss,
        Terminate,
        NeverStarted,
    }

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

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
        Assert.Equal(2, readLater.GetCollectedEventData().Count);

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
    [Trait("Rule", "E-26")]
    [Trait("Rule", "E-40")]
    [Trait("Rule", "E-42")]
    public async Task TestWaitsThatTakeTurnsShareWhatWasCapturedWhenTheSessionEnds()
    {
        ScriptedConnection connection = new();
        await using ScriptedTransport transport = new(connection);
        EventObserver<UnknownMessageReceivedEventArgs> observer = transport.OnUnknownMessageReceived.AddObserver(_ => { });
        observer.StartCapturingTasks();
        await transport.ConnectAsync(Url, TestToken);
        Task<Task[]> firstWait = observer.WaitForCapturedTasksAsync(3, Timeout.InfiniteTimeSpan, TestToken);
        Task<bool> secondWait = observer.WaitForCapturedTasksCompleteAsync(1, Timeout.InfiniteTimeSpan, TestToken);
        await DeliverAsync(connection, UnknownJson);
        await DeliverAsync(connection, UnknownJson);

        await WithinBoundAsync(transport.DisconnectAsync(TestToken));

        Assert.Equal(2, (await WithinBoundAsync(firstWait)).Length);
        Assert.False(await WithinBoundAsync(secondWait));
        Assert.Empty(observer.GetCapturedTasks());
    }

    [Fact]
    [Trait("Rule", "E-42")]
    public async Task TestWhatWasCapturedCanBeReadAfterTheSession()
    {
        Gate handler = new();
        ScriptedConnection connection = new();
        await using ScriptedTransport transport = new(connection);
        EventObserver<UnknownMessageReceivedEventArgs> observer = transport.OnUnknownMessageReceived.AddObserver(_ => handler.PassAsync(), ObservableEventHandlerOptions.RunHandlerAsynchronously);
        observer.StartCapturingTasks();
        await transport.ConnectAsync(Url, TestToken);
        await DeliverAsync(connection, UnknownJson);
        await DeliverAsync(connection, UnknownJson);
        await DeliverAsync(connection, UnknownJson);
        await WithinBoundAsync(transport.DisconnectAsync(TestToken));

        _ = Assert.Single(await WithinBoundAsync(observer.WaitForCapturedTasksAsync(1, Timeout.InfiniteTimeSpan, TestToken)));
        Assert.False(observer.IsCapturing);

        // The fulfilled wait ended the capture. One begun now finds nothing, and does not wait for more.
        observer.StartCapturingTasks();
        Assert.Empty(await WithinBoundAsync(observer.WaitForCapturedTasksAsync(1, Timeout.InfiniteTimeSpan, TestToken)));
        handler.Open();
    }

    [Fact]
    [Trait("Rule", "E-40")]
    public async Task TestTheEndOfTheSessionDoesNotEndTheWaitForACapturedHandlerToFinish()
    {
        Gate handler = new();
        ScriptedConnection connection = new();
        await using ScriptedTransport transport = new(connection);
        EventObserver<UnknownMessageReceivedEventArgs> observer = transport.OnUnknownMessageReceived.AddObserver(_ => handler.PassAsync(), ObservableEventHandlerOptions.RunHandlerAsynchronously);
        observer.StartCapturingTasks();
        await transport.ConnectAsync(Url, TestToken);
        Task<bool> waitTask = observer.WaitForCapturedTasksCompleteAsync(1, Timeout.InfiniteTimeSpan, TestToken);
        await DeliverAsync(connection, UnknownJson);
        await handler.Reached;
        await WithinBoundAsync(transport.DisconnectAsync(TestToken));

        Assert.False(waitTask.IsCompleted);
        handler.Open();
        Assert.True(await WithinBoundAsync(waitTask));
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
        Assert.Empty(collector.GetCollectedEventData());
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
    [InlineData(ObservableEventHandlerOptions.RunHandlerSynchronously)]
    [InlineData(ObservableEventHandlerOptions.RunHandlerAsynchronously)]
    [Trait("Rule", "E-15")]
    [Trait("Rule", "E-20")]
    public async Task TestTheFailureOfAnEndEventHandlerNamesTheWayItWasRun(ObservableEventHandlerOptions handlerOptions)
    {
        ScriptedTransport transport = new(new ScriptedConnection());
        TaskCompletionSource<EventObserverErrorInfo> reported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.OnEventHandlerErrorOccurred.AddObserver(e => reported.SetResult(e.ErrorInfo));
        EventObserver<TransportDisconnectedEventArgs> observer = transport.OnDisconnected.AddObserver(Fail, handlerOptions);
        await transport.ConnectAsync(Url, TestToken);

        await WithinBoundAsync(transport.DisposeAsync().AsTask());
        EventObserverErrorInfo errorInfo = await WithinBoundAsync(reported.Task);

        Assert.Equal(observer.Id, errorInfo.ObserverId);
        Assert.Equal("transport.disconnected", errorInfo.ObservableEventName);
        Assert.Equal(handlerOptions == ObservableEventHandlerOptions.RunHandlerAsynchronously, errorInfo.IsAsynchronousHandler);

        static Task Fail(TransportDisconnectedEventArgs e) => throw new InvalidOperationException("end handler failure");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Rule", "E-34")]
    [Trait("Rule", "T-46")]
    [Trait("Rule", "T-48")]
    public async Task TestHandlersOfAnEndEventFollowItsCollectorsWithoutHoldingUpTheEnding(bool hasShutdownTimeout)
    {
        Gate filter = new();
        TestTimeProvider timeProvider = new();
        ScriptedTransport transport = new(new ScriptedConnection(), timeProvider);
        if (!hasShutdownTimeout)
        {
            transport.ShutdownTimeout = TimeSpan.Zero;
        }

        LogRecorder warnings = new(transport.OnLogMessage, entry => entry.Level == WebDriverBiDiLogLevel.Warn);
        EventDataCollector<TransportDisconnectedEventArgs> collector = transport.OnDisconnected.AddDataCollector(_ =>
        {
            filter.PassAsync(true).GetAwaiter().GetResult();
            return true;
        });
        TaskCompletionSource<int> collectedWhenCalled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.OnDisconnected.AddObserver(_ => collectedWhenCalled.SetResult(collector.GetCollectedEventData().Count));
        await transport.ConnectAsync(Url, TestToken);

        Task disposeTask = transport.DisposeAsync().AsTask();
        if (hasShutdownTimeout)
        {
            await filter.Reached;
            await timeProvider.AdvanceUntilCompletedAsync(disposeTask, transport.ShutdownTimeout, TestToken);
        }

        await WithinBoundAsync(disposeTask);
        await filter.Reached;
        Assert.False(collectedWhenCalled.Task.IsCompleted);
        filter.Open();
        Assert.Equal(1, await WithinBoundAsync(collectedWhenCalled.Task));
        if (hasShutdownTimeout)
        {
            await warnings.WaitForAsync(entry => entry.Message.StartsWith("Timed out waiting for the filter of a data collector of OnDisconnected or OnConnectionLost", StringComparison.Ordinal), TestToken);
        }
    }

    [Fact]
    [Trait("Rule", "E-44")]
    public async Task TestTheEndOfTheSessionLeavesADetachedHandlerToFinishAndReportsItsFailure()
    {
        Gate handler = new();
        ScriptedConnection connection = new();
        ScriptedTransport transport = new(connection) { EventHandlerExceptionBehavior = TransportErrorBehavior.Collect };
        LogRecorder logs = new(transport.OnLogMessage);
        TaskCompletionSource<string> reported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.OnEventHandlerErrorOccurred.AddObserver(e => reported.SetResult(e.ErrorInfo.Exception.Message));
        transport.OnUnknownMessageReceived.AddObserver(
            async _ =>
            {
                await handler.PassAsync();
                throw new InvalidOperationException("late failure");
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);
        await transport.ConnectAsync(Url, TestToken);
        await DeliverAsync(connection, UnknownJson);
        await handler.Reached;

        await WithinBoundAsync(transport.DisconnectAsync(TestToken));
        Assert.False(reported.Task.IsCompleted);
        handler.Open();

        Assert.Equal("late failure", await WithinBoundAsync(reported.Task));
        await logs.WaitForAsync(entry => entry.Level == WebDriverBiDiLogLevel.Warn && entry.Message.Contains("after the session had ended"), TestToken);
        await transport.DisconnectAsync(TestToken);
    }

    [Theory]
    [InlineData(EventJson)]
    [InlineData(UnknownJson)]
    [InlineData(ErrorJson)]
    [Trait("Rule", "E-5")]
    public async Task TestAMessageWhoseEventNobodyObservesIsNotReportedAsDiscarded(string json)
    {
        ScriptedConnection connection = new();
        await using ScriptedTransport transport = new(connection);
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        LogRecorder logs = new(transport.OnLogMessage);
        await transport.ConnectAsync(Url, TestToken);

        TrackingMemoryOwner owner = await DeliverAsync(connection, json);
        await WithinBoundAsync(transport.DisconnectAsync(TestToken));

        Assert.True(owner.IsDisposed);
        Assert.Contains("Transport disconnected", logs.Messages);
        Assert.DoesNotContain(logs.Messages, message => message.StartsWith("Discarded", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Rule", "E-10")]
    [Trait("Rule", "E-12")]
    [Trait("Rule", "E-14")]
    public async Task TestObserversOfTheModuleAreCalledBeforeThoseOfTheDriverEvenIfOneFails()
    {
        List<string> calls = [];
        List<object> arguments = [];
        ScriptedConnection connection = new();
        BiDiDriver driver = new(TestTimeouts.SafetyBound, new ScriptedTransport(connection));
        LateModule module = new(driver);
        module.Register();

        // Added in the opposite order to the one in which they are called.
        driver.OnEventReceived.AddObserver(_ => calls.Add("driver"));
        module.OnCustomEvent.AddObserver(Fail);
        module.OnCustomEvent.AddObserver(e =>
        {
            calls.Add("module");
            arguments.Add(e);
        });
        await driver.StartAsync(Url, TestToken);

        await DeliverAsync(connection, EventJson);
        await WithinBoundAsync(driver.StopAsync(TestToken));

        Assert.Equal(["failing", "module", "driver"], calls);
        Assert.Same(arguments[0], arguments[1]);

        void Fail(TestEventArgs e)
        {
            calls.Add("failing");
            arguments.Add(e);
            throw new InvalidOperationException("handler failure");
        }
    }

    private static Task WithinBoundAsync(Task task) => task.WaitAsync(TestTimeouts.SafetyBound, TestToken);

    private static Task<T> WithinBoundAsync<T>(Task<T> task) => task.WaitAsync(TestTimeouts.SafetyBound, TestToken);

    private static async Task<TrackingMemoryOwner> DeliverAsync(ScriptedConnection connection, string json)
    {
        TrackingMemoryOwner owner = new(Encoding.UTF8.GetBytes(json));
        await connection.DeliverAsync(owner, owner.Length);
        return owner;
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

    private sealed class LateModule : Module
    {
        private readonly ObservableEventSource<TestEventArgs> eventSource = new("protocol.event");

        public LateModule(IBiDiModuleHost driver)
            : base(driver)
        {
        }

        public ObservableEvent<TestEventArgs> OnCustomEvent => this.eventSource.Event;

        public override string ModuleName => "late";

        public void Register() => this.RegisterObservableEvent(this.eventSource);
    }
}
