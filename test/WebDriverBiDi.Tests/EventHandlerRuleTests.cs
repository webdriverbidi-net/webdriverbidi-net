namespace WebDriverBiDi;

using System.Runtime.CompilerServices;
using WebDriverBiDi.Protocol;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests the rules of the events specification for calling handlers, for their failures, and for captures and subscriptions,
/// that do not depend on a session.
/// </summary>
public class EventHandlerRuleTests
{
    public enum Failure
    {
        ThrowsAtOnce,
        ReturnsNoTask,
        ReturnsFailedTask,
        ReturnsCanceledTask,
        FailsLater,
    }

    /// <summary>
    /// Gets every kind of failure, for both ways of running a handler: without a capture, with one that nobody reads, and with
    /// one that the test reads.
    /// </summary>
    public static TheoryData<Failure, ObservableEventHandlerOptions, bool, bool> Failures
    {
        get
        {
            TheoryData<Failure, ObservableEventHandlerOptions, bool, bool> failures = [];
            foreach (Failure failure in Enum.GetValues<Failure>())
            {
                foreach (ObservableEventHandlerOptions handlerOptions in Enum.GetValues<ObservableEventHandlerOptions>())
                {
                    failures.Add(failure, handlerOptions, false, false);
                    failures.Add(failure, handlerOptions, true, false);
                    failures.Add(failure, handlerOptions, true, true);
                }
            }

            return failures;
        }
    }

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(Failures))]
    [Trait("Rule", "E-14")]
    [Trait("Rule", "E-15")]
    [Trait("Rule", "E-16")]
    [Trait("Rule", "E-22")]
    [Trait("Rule", "E-24")]
    public async Task TestEveryFailureReachesExactlyOneRecipient(Failure failure, ObservableEventHandlerOptions handlerOptions, bool isCaptured, bool isReceived)
    {
        Gate handler = new();
        ReportRecorder reports = new();
        TestWebDriverBiDiEventSource source = new();
        source.SetObserverErrorReporter(reports.ReportAsync);
        EventObserver<TestObservableEventArgs> observer = source.TestObservableEvent.AddObserver(_ => FailAsync(failure, handler), handlerOptions);
        bool isOtherCalled = false;
        source.TestObservableEvent.AddObserver(_ => isOtherCalled = true);
        if (isCaptured)
        {
            observer.StartCapturingTasks();
        }

        Task raiseTask = source.RaiseTestEventAsync("value");
        handler.Open();
        await WithinBoundAsync(raiseTask);
        Assert.True(isOtherCalled);
        if (isReceived)
        {
            Task handlerTask = Assert.Single(observer.GetCapturedTasks());
            Assert.NotNull(await Record.ExceptionAsync(() => WithinBoundAsync(handlerTask)));
        }

        observer.StopCapturingTasks();
        if (!isReceived)
        {
            EventObserverErrorInfo errorInfo = await WithinBoundAsync(reports.First);
            bool isDetached = handlerOptions == ObservableEventHandlerOptions.RunHandlerAsynchronously;
            Assert.Equal(observer.Id, errorInfo.ObserverId);
            Assert.Equal(isDetached, errorInfo.IsAsynchronousHandler);
            Assert.Equal(isDetached, errorInfo.FaultOccurredAfterHandlerReturned);
        }

        Assert.Equal(isReceived ? 0 : 1, reports.Count);
    }

    [Fact]
    [Trait("Rule", "E-22")]
    [Trait("Rule", "E-25")]
    public async Task TestAFailedWaitedForHandlerSatisfiesAWait()
    {
        TestWebDriverBiDiEventSource source = new();
        EventObserver<TestObservableEventArgs> observer = source.TestObservableEvent.AddObserver(_ => throw new InvalidOperationException("captured failure"));
        observer.StartCapturingTasks();
        Task<bool> waitTask = observer.WaitForCapturedTasksCompleteAsync(1, Timeout.InfiniteTimeSpan, TestToken);

        // Without a reporter, a failure that is not captured reaches the producer.
        await source.RaiseTestEventAsync("value");

        Assert.Equal("captured failure", (await Assert.ThrowsAsync<InvalidOperationException>(() => WithinBoundAsync(waitTask))).Message);
        Assert.False(observer.IsCapturing);
        await Assert.ThrowsAsync<InvalidOperationException>(() => source.RaiseTestEventAsync("value"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Rule", "E-26")]
    [Trait("Rule", "E-29")]
    public async Task TestGetCapturedTasksReturnsNoneWhileAnotherCallWaits(bool isCompletionAwaited)
    {
        TestWebDriverBiDiEventSource source = new();
        EventObserver<TestObservableEventArgs> observer = source.TestObservableEvent.AddObserver(_ => { });
        observer.StartCapturingTasks();
        Task waitTask = isCompletionAwaited
            ? observer.WaitForCapturedTasksCompleteAsync(2, Timeout.InfiniteTimeSpan, TestToken)
            : observer.WaitForCapturedTasksAsync(2, Timeout.InfiniteTimeSpan, TestToken);

        await source.RaiseTestEventAsync("first");
        Assert.Empty(observer.GetCapturedTasks());
        Assert.False(waitTask.IsCompleted);
        await source.RaiseTestEventAsync("second");

        await WithinBoundAsync(waitTask);
        Assert.True(waitTask is not Task<Task[]> tasks || (await tasks).Length == 2);
    }

    [Fact]
    [Trait("Rule", "E-1")]
    [Trait("Rule", "E-2")]
    public async Task TestObserversAreAddedAndRemovedWithoutWaitingForAHandler()
    {
        Gate handler = new();
        List<string> calls = [];
        TestWebDriverBiDiEventSource source = new();
        EventObserver<TestObservableEventArgs>? addedByHandler = null;
        EventObserver<TestObservableEventArgs> held = source.TestObservableEvent.AddObserver(async e =>
        {
            addedByHandler ??= source.TestObservableEvent.AddObserver(added => calls.Add($"added by handler: {added.EventValue}"));
            await handler.PassAsync();
        });
        Task raiseTask = source.RaiseTestEventAsync("first");
        await handler.Reached;

        // None of these can return if it waits for the handler, which is held until they have.
        EventObserver<TestObservableEventArgs> added = source.TestObservableEvent.AddObserver(e => calls.Add($"added: {e.EventValue}"));
        EventDataCollector<TestObservableEventArgs> collector = source.TestObservableEvent.AddDataCollector();
        held.Dispose();
        EventDataCollector<TestObservableEventArgs> removedCollector = source.TestObservableEvent.AddDataCollector();
        removedCollector.Dispose();
        handler.Open();
        await WithinBoundAsync(raiseTask);
        Assert.Empty(calls);
        Assert.Empty(collector.GetCollectedEventData());

        await source.RaiseTestEventAsync("second");
        Assert.Equal(["added by handler: second", "added: second"], calls);
        added.Unobserve();
        await source.RaiseTestEventAsync("third");
        Assert.Equal(["added by handler: second", "added: second", "added by handler: third"], calls);
        Assert.Equal(2, collector.GetCollectedEventData().Count);
    }

    [Fact]
    [Trait("Rule", "E-7")]
    public async Task TestAWaitedForHandlerHoldsUpTheNextUntilItsTaskCompletes()
    {
        Gate handler = new();
        bool isNextCalled = false;
        TestWebDriverBiDiEventSource source = new();
        source.TestObservableEvent.AddObserver(_ => handler.PassAsync());
        source.TestObservableEvent.AddObserver(_ => isNextCalled = true);

        Task raiseTask = source.RaiseTestEventAsync("value");
        await handler.Reached;
        Assert.False(isNextCalled);
        Assert.False(raiseTask.IsCompleted);
        handler.Open();
        await WithinBoundAsync(raiseTask);

        Assert.True(isNextCalled);
    }

    [Fact]
    [Trait("Rule", "E-8")]
    [Trait("Rule", "E-9")]
    public async Task TestCallsOfADetachedHandlerBeginInOrderOnTheRaisingThreadAndFinishInAnyOrder()
    {
        Dictionary<string, TaskCompletionSource> releases = new() { ["first"] = new(), ["second"] = new() };
        List<string> begun = [];
        List<int> threads = [];
        TestWebDriverBiDiEventSource source = new();
        EventObserver<TestObservableEventArgs> observer = source.TestObservableEvent.AddObserver(
            async e =>
            {
                begun.Add(e.EventValue);
                threads.Add(Environment.CurrentManagedThreadId);
                await releases[e.EventValue].Task;
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);
        observer.StartCapturingTasks();

        int firstThread = Environment.CurrentManagedThreadId;
        await source.RaiseTestEventAsync("first");
        int secondThread = Environment.CurrentManagedThreadId;
        await source.RaiseTestEventAsync("second");
        Assert.Equal(["first", "second"], begun);
        Assert.Equal([firstThread, secondThread], threads);

        Task[] tasks = observer.GetCapturedTasks();
        releases["second"].SetResult();
        await WithinBoundAsync(tasks[1]);
        Assert.False(tasks[0].IsCompleted);
        releases["first"].SetResult();
        await WithinBoundAsync(tasks[0]);
    }

    [Fact]
    [Trait("Rule", "E-19")]
    public async Task TestAFilterThatThrowsIsReportedAndItsOccurrenceIsNotCollected()
    {
        ReportRecorder reports = new();
        bool isHandlerCalled = false;
        TestWebDriverBiDiEventSource source = new();
        source.SetObserverErrorReporter(reports.ReportAsync);
        EventDataCollector<TestObservableEventArgs> collector = source.TestObservableEvent.AddDataCollector(
            e => e.EventValue == "good" ? true : throw new InvalidOperationException("filter failure"),
            "failing filter");
        source.TestObservableEvent.AddObserver(_ => isHandlerCalled = true);

        await source.RaiseTestEventAsync("bad");
        await source.RaiseTestEventAsync("good");

        EventObserverErrorInfo errorInfo = await WithinBoundAsync(reports.First);
        Assert.Equal("filter failure", errorInfo.Exception.Message);
        Assert.Equal("failing filter", errorInfo.ObserverDescription);
        Assert.False(errorInfo.IsAsynchronousHandler);
        Assert.Equal(1, reports.Count);
        Assert.Equal("good", Assert.Single(collector.GetCollectedEventData()).EventValue);
        Assert.True(isHandlerCalled);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Rule", "E-18")]
    public async Task TestAReporterThatFailsLeavesNoUnobservedException(bool isThrownAtOnce)
    {
        string marker = $"reporter failure {isThrownAtOnce}";
        using UnobservedTaskExceptionMonitor monitor = new(marker);

        WeakReference<Task> reportingTask = await ReportWithFailingReporterAsync();

        Assert.True(await UnobservedTaskExceptionMonitor.CollectAsync(reportingTask), "The task of the reporter was not collected, so the check below would prove nothing.");
        Assert.False(monitor.Raised, monitor.Exception?.ToString());

        [MethodImpl(MethodImplOptions.NoInlining)]
        async Task<WeakReference<Task>> ReportWithFailingReporterAsync()
        {
            TaskCompletionSource<WeakReference<Task>> reported = new(TaskCreationOptions.RunContinuationsAsynchronously);
            TestWebDriverBiDiEventSource source = new();
            source.SetObserverErrorReporter(_ =>
            {
                Task failedTask = Task.FromException(new InvalidOperationException(marker));
                reported.SetResult(new WeakReference<Task>(failedTask));
                return isThrownAtOnce ? throw failedTask.Exception!.InnerException! : failedTask;
            });
            source.TestObservableEvent.AddObserver(_ => Task.FromException(new InvalidOperationException("handler failure")), ObservableEventHandlerOptions.RunHandlerAsynchronously);
            await source.RaiseTestEventAsync("value");
            return await WithinBoundAsync(reported.Task);
        }
    }

    [Fact]
    [Trait("Rule", "E-35")]
    public async Task TestASlowSubscriberHoldsUpNobody()
    {
        Gate slow = new();
        List<string> slowReceived = [];
        TestWebDriverBiDiEventSource source = new();
        EventDataCollector<TestObservableEventArgs> other = source.TestObservableEvent.AddDataCollector();
        IDisposable subscription = source.TestObservableEvent.ToObservable().Subscribe(new DelegateObserver<TestObservableEventArgs>(onNext: e =>
        {
            slow.PassAsync(true).GetAwaiter().GetResult();
            slowReceived.Add(e.EventValue);
        }));

        await WithinBoundAsync(source.RaiseTestEventAsync("first"));
        await slow.Reached;
        await WithinBoundAsync(source.RaiseTestEventAsync("second"));
        Assert.Equal(2, other.GetCollectedEventData().Count);
        Assert.Empty(slowReceived);
        slow.Open();
        subscription.Dispose();
        await WithinBoundAsync(Assert.IsType<ObservableEventSubscription<TestObservableEventArgs>>(subscription).CompletionTask);

        Assert.Equal(["first", "second"], slowReceived);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Rule", "E-36")]
    [Trait("Rule", "E-37")]
    [Trait("Rule", "E-38")]
    [Trait("Rule", "E-39")]
    public async Task TestTheFailureOfATerminalMethodIsReportedOnce(bool isOnNextFailing)
    {
        ReportRecorder reports = new();
        List<string> calls = [];
        int? countInOnError = null;
        TestWebDriverBiDiEventSource source = new();
        source.SetObserverErrorReporter(reports.ReportAsync);
        IDisposable subscription = source.TestObservableEvent.ToObservable().Subscribe(new DelegateObserver<TestObservableEventArgs>(
            onNext: _ =>
            {
                calls.Add("next");
                if (isOnNextFailing)
                {
                    throw new InvalidOperationException("next failure");
                }
            },
            onError: exception =>
            {
                calls.Add($"error: {exception.Message}");
                countInOnError = source.TestObservableEvent.CurrentObserverCount;
                throw new InvalidOperationException("terminal failure");
            },
            onCompleted: () =>
            {
                calls.Add("completed");
                throw new InvalidOperationException("terminal failure");
            }));

        await source.RaiseTestEventAsync("value");
        if (!isOnNextFailing)
        {
            subscription.Dispose();
        }

        // Succeeds, although the last call has failed.
        await WithinBoundAsync(Assert.IsType<ObservableEventSubscription<TestObservableEventArgs>>(subscription).CompletionTask);

        Assert.Equal(["next", isOnNextFailing ? "error: next failure" : "completed"], calls);
        Assert.Equal(isOnNextFailing ? 0 : null, countInOnError);
        EventObserverErrorInfo errorInfo = await WithinBoundAsync(reports.First);
        Assert.Equal("terminal failure", errorInfo.Exception.Message);
        Assert.Equal("testModule.testEvent", errorInfo.ObservableEventName);
        Assert.True(errorInfo.IsAsynchronousHandler);
        Assert.Equal(1, reports.Count);
    }

    [Theory]
    [InlineData("connection")]
    [InlineData("transport")]
    [InlineData("driver")]
    [Trait("Rule", "E-17")]
    [Trait("Rule", "E-38")]
    public async Task TestAFailedSubscriberOfTheLogCannotSetOffAnotherFailure(string owner)
    {
        ScriptedConnection connection = new();
        ScriptedTransport transport = new(connection) { LogLevel = WebDriverBiDiLogLevel.Warn };
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        ObservableEvent<LogMessageEventArgs> logEvent = owner switch
        {
            "connection" => connection.OnLogMessage,
            "transport" => transport.OnLogMessage,
            _ => driver.OnLogMessage,
        };
        List<string> reported = [];
        IDisposable subscription = SubscribeFailing(logEvent);

        // This handler fails when it is told of the subscriber's failure, and that is not reported in turn.
        transport.OnEventHandlerErrorOccurred.AddObserver(e =>
        {
            reported.Add(e.ErrorInfo.Exception.Message);
            throw new InvalidOperationException("report handler failure");
        });
        EventDataCollector<EventHandlerErrorOccurredEventArgs> reports = transport.OnEventHandlerErrorOccurred.AddDataCollector();

        await connection.RaiseLogMessageEventAsync("message", WebDriverBiDiLogLevel.Warn);
        await WithinBoundAsync(Assert.IsType<ObservableEventSubscription<LogMessageEventArgs>>(subscription).CompletionTask);
        LogRecorder logs = new(transport.OnLogMessage);
        await logs.FlushAsync(connection.RaiseLogMessageEventAsync, TestToken);

        Assert.Equal(["terminal failure"], reported);
        _ = Assert.Single(reports.GetCollectedEventData());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Rule", "E-17")]
    [Trait("Rule", "E-38")]
    public async Task TestAFailedSubscriberOfTheFailureReportsCannotSetOffAnotherFailure(bool isDriverEvent)
    {
        ScriptedConnection connection = new();
        ScriptedTransport transport = new(connection) { LogLevel = WebDriverBiDiLogLevel.Warn };
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        List<string> reported = [];
        IDisposable subscription = SubscribeFailing(isDriverEvent ? driver.OnEventHandlerErrorOccurred : transport.OnEventHandlerErrorOccurred);

        // One handler fails when it is told of the subscriber's failure. Another would be told of that, if it were reported.
        transport.OnEventHandlerErrorOccurred.AddObserver(e =>
        {
            if (e.ErrorInfo.Exception.Message == "terminal failure")
            {
                throw new InvalidOperationException("report handler failure");
            }
        });
        transport.OnEventHandlerErrorOccurred.AddObserver(e => reported.Add(e.ErrorInfo.Exception.Message));
        transport.OnUnknownMessageReceived.AddObserver(_ => throw new InvalidOperationException("message handler failure"));
        await driver.StartAsync("ws://localhost", TestToken);

        byte[] message = "{}"u8.ToArray();
        await connection.DeliverAsync(new TrackingMemoryOwner(message), message.Length);
        await WithinBoundAsync(Assert.IsType<ObservableEventSubscription<EventHandlerErrorOccurredEventArgs>>(subscription).CompletionTask);
        LogRecorder logs = new(transport.OnLogMessage);
        await logs.FlushAsync(connection.RaiseLogMessageEventAsync, TestToken);

        Assert.Equal(["message handler failure", "terminal failure"], reported);
    }

    private static Task WithinBoundAsync(Task task) => task.WaitAsync(TestTimeouts.SafetyBound, TestToken);

    private static Task<T> WithinBoundAsync<T>(Task<T> task) => task.WaitAsync(TestTimeouts.SafetyBound, TestToken);

    private static IDisposable SubscribeFailing<T>(ObservableEvent<T> observableEvent)
        where T : WebDriverBiDiEventArgs
    {
        return observableEvent.ToObservable().Subscribe(new DelegateObserver<T>(
            onNext: _ => throw new InvalidOperationException("next failure"),
            onError: _ => throw new InvalidOperationException("terminal failure")));
    }

    private static Task FailAsync(Failure failure, Gate handler)
    {
        return failure switch
        {
            Failure.ThrowsAtOnce => throw new InvalidOperationException("handler failure"),
            Failure.ReturnsNoTask => null!,
            Failure.ReturnsFailedTask => Task.FromException(new InvalidOperationException("handler failure")),
            Failure.ReturnsCanceledTask => Task.FromCanceled(new CancellationToken(true)),
            _ => FailLaterAsync(),
        };

        async Task FailLaterAsync()
        {
            await handler.PassAsync();
            throw new InvalidOperationException("handler failure");
        }
    }

    private sealed class ReportRecorder
    {
        private readonly TaskCompletionSource<EventObserverErrorInfo> first = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int count;

        public Task<EventObserverErrorInfo> First => this.first.Task;

        public int Count => Interlocked.CompareExchange(ref this.count, 0, 0);

        public Task ReportAsync(EventObserverErrorInfo errorInfo)
        {
            Interlocked.Increment(ref this.count);
            this.first.TrySetResult(errorInfo);
            return Task.CompletedTask;
        }
    }
}
