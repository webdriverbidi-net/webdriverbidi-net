namespace WebDriverBiDi;

using WebDriverBiDi.Protocol;
using WebDriverBiDi.TestUtilities;

public partial class ObservableEventTests
{
    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TestCanAddHandler()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.TestObservableEvent.AddObserver(e => { });
        Assert.Equal(1, testEventSource.TestObservableEvent.CurrentObserverCount);
    }

    [Fact]
    public async Task TestCanAddEventDataCollector()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.TestObservableEvent.AddDataCollector();
        Assert.Equal(1, testEventSource.TestObservableEvent.CurrentObserverCount);
    }

    [Fact]
    public async Task TestCanRemoveObservableEventHandler()
    {
        string? observedValue = null;
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => observedValue = e.EventValue);
        await testEventSource.RaiseTestEventAsync("myValue1");
        Assert.NotNull(observedValue);
        Assert.Equal("myValue1", observedValue);

        observer.Unobserve();
        await testEventSource.RaiseTestEventAsync("myValue2");
        Assert.Equal("myValue1", observedValue);
    }

    [Fact]
    public async Task TestDisposingEventDataCollectorRemovesObserver()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventDataCollector<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddDataCollector();
        Assert.Equal(1, testEventSource.TestObservableEvent.CurrentObserverCount);
        observer.Dispose();
        Assert.Equal(0, testEventSource.TestObservableEvent.CurrentObserverCount);
    }

    [Fact]
    [Trait("Rule", "E-4")]
    public async Task TestCannotAddMoreThanMaxObserversUsingStandardObservers()
    {
        TestWebDriverBiDiEventSource testEventSource = new(1);
        Assert.Equal(1u, testEventSource.TestObservableEvent.MaxObserverCount);
        Assert.Equal(0, testEventSource.TestObservableEvent.CurrentObserverCount);
        testEventSource.TestObservableEvent.AddObserver(e => { });
        Assert.Equal(1, testEventSource.TestObservableEvent.CurrentObserverCount);
        WebDriverBiDiException exception = Assert.ThrowsAny<WebDriverBiDiException>(() => testEventSource.TestObservableEvent.AddObserver(e => { }));
        Assert.Equal("This observable event only allows 1 observer.", exception.Message);

        testEventSource = new(2);
        Assert.Equal(2u, testEventSource.TestObservableEvent.MaxObserverCount);
        Assert.Equal(0, testEventSource.TestObservableEvent.CurrentObserverCount);
        testEventSource.TestObservableEvent.AddObserver(e => { });
        Assert.Equal(1, testEventSource.TestObservableEvent.CurrentObserverCount);
        testEventSource.TestObservableEvent.AddObserver(e => { });
        Assert.Equal(2, testEventSource.TestObservableEvent.CurrentObserverCount);
        exception = Assert.ThrowsAny<WebDriverBiDiException>(() => testEventSource.TestObservableEvent.AddObserver(e => { }));
        Assert.Equal("This observable event only allows 2 observers.", exception.Message);
    }

    [Fact]
    [Trait("Rule", "E-4")]
    public async Task TestCannotAddMoreThanMaxObserversUsingEventDataCollectors()
    {
        TestWebDriverBiDiEventSource testEventSource = new(1);
        Assert.Equal(1u, testEventSource.TestObservableEvent.MaxObserverCount);
        Assert.Equal(0, testEventSource.TestObservableEvent.CurrentObserverCount);
        testEventSource.TestObservableEvent.AddDataCollector();
        Assert.Equal(1, testEventSource.TestObservableEvent.CurrentObserverCount);
        Assert.Equal("This observable event only allows 1 observer.", Assert.ThrowsAny<WebDriverBiDiException>(() => testEventSource.TestObservableEvent.AddDataCollector()).Message);

        testEventSource = new(2);
        Assert.Equal(2u, testEventSource.TestObservableEvent.MaxObserverCount);
        Assert.Equal(0, testEventSource.TestObservableEvent.CurrentObserverCount);
        testEventSource.TestObservableEvent.AddDataCollector();
        Assert.Equal(1, testEventSource.TestObservableEvent.CurrentObserverCount);
        testEventSource.TestObservableEvent.AddDataCollector();
        Assert.Equal(2, testEventSource.TestObservableEvent.CurrentObserverCount);
        Assert.Equal("This observable event only allows 2 observers.", Assert.ThrowsAny<WebDriverBiDiException>(() => testEventSource.TestObservableEvent.AddDataCollector()).Message);
    }

    [Fact]
    [Trait("Rule", "E-4")]
    public async Task TestCannotAddMoreThanMaxObserversUsingMixedObservers()
    {
        TestWebDriverBiDiEventSource testEventSource = new(2);
        Assert.Equal(2u, testEventSource.TestObservableEvent.MaxObserverCount);
        Assert.Equal(0, testEventSource.TestObservableEvent.CurrentObserverCount);
        testEventSource.TestObservableEvent.AddObserver(e => { });
        Assert.Equal(1, testEventSource.TestObservableEvent.CurrentObserverCount);
        testEventSource.TestObservableEvent.AddDataCollector();
        Assert.Equal(2, testEventSource.TestObservableEvent.CurrentObserverCount);
        WebDriverBiDiException exception = Assert.ThrowsAny<WebDriverBiDiException>(() => testEventSource.TestObservableEvent.AddObserver(e => { }));
        Assert.Equal("This observable event only allows 2 observers.", exception.Message);
        Assert.Equal("This observable event only allows 2 observers.", Assert.ThrowsAny<WebDriverBiDiException>(() => testEventSource.TestObservableEvent.AddDataCollector()).Message);
    }

    [Fact]
    public void TestCannotAddNullObserver()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        Func<TestObservableEventArgs, Task> func = null!;
        Assert.Throws<ArgumentNullException>(() => testEventSource.TestObservableEvent.AddObserver(func));

        Action<TestObservableEventArgs> action = null!;
        Assert.Throws<ArgumentNullException>(() => testEventSource.TestObservableEvent.AddObserver(action));
    }

    [Fact]
    public async Task TestToStringReturnsDescriptionForEventObserver()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.TestObservableEvent.AddObserver(e => { }, ObservableEventHandlerOptions.RunHandlerSynchronously, "My first handler");
        string eventSourceString = testEventSource.TestObservableEvent.ToString();
        Assert.Equal("ObservableEvent<TestObservableEventArgs> with observers:\n    My first handler", eventSourceString);
    }

    [Fact]
    public async Task TestToStringReturnsDefaultDescriptionForEventObserver()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.TestObservableEvent.AddObserver(e => { });
        string eventSourceString = testEventSource.TestObservableEvent.ToString();
        Assert.StartsWith("ObservableEvent<TestObservableEventArgs> with observers:\n    EventObserver<TestObservableEventArgs> (id:", eventSourceString);
    }

    [Fact]
    public async Task TestToStringReturnsDescriptionForEventDataCollector()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.TestObservableEvent.AddDataCollector(description: "My first collector");
        string eventSourceString = testEventSource.TestObservableEvent.ToString();
        Assert.Equal("ObservableEvent<TestObservableEventArgs> with observers:\n    My first collector", eventSourceString);
    }

    [Fact]
    public async Task TestToStringReturnsDefaultDescriptionForEventDataCollector()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.TestObservableEvent.AddDataCollector();
        string eventSourceString = testEventSource.TestObservableEvent.ToString();
        Assert.StartsWith("ObservableEvent<TestObservableEventArgs> with observers:\n    EventDataCollector<TestObservableEventArgs> (id:", eventSourceString);
    }

    [Fact]
    public async Task TestEventName()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        Assert.Equal("testModule.testEvent", testEventSource.TestObservableEvent.EventName);
    }

    [Fact]
    [Trait("Rule", "E-14")]
    public async Task TestThrowingObserverDoesNotPreventSubsequentObserversFromBeingNotified()
    {
        string? observedValue = null;
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.TestObservableEvent.AddObserver(e => throw new InvalidOperationException("observer failure"));
        testEventSource.TestObservableEvent.AddObserver(e => observedValue = e.EventValue);

        Assert.Equal("observer failure", (await Assert.ThrowsAnyAsync<InvalidOperationException>(async () => await testEventSource.RaiseTestEventAsync("myValue"))).Message);
        Assert.Equal("myValue", observedValue);
    }

    [Fact]
    public async Task TestSingleExceptionFromMultiObserverNotificationPreservesStackTrace()
    {
        // With multiple observers, a lone collected exception is rethrown via
        // ExceptionDispatchInfo, so the throwing handler's frame survives in the stack
        // trace; a plain rethrow of the caught object would reset the trace at the
        // rethrow site, degrading diagnostics exactly when a second observer is added.
        static void ThrowingHandlerMethod(TestObservableEventArgs e) => throw new InvalidOperationException("observer failure");

        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.TestObservableEvent.AddObserver(ThrowingHandlerMethod);
        testEventSource.TestObservableEvent.AddObserver(e => { });

        InvalidOperationException exception = await Assert.ThrowsAnyAsync<InvalidOperationException>(async () => await testEventSource.RaiseTestEventAsync("myValue"));
        Assert.NotNull(exception.StackTrace);
        Assert.Contains(nameof(ThrowingHandlerMethod), exception.StackTrace);
    }

    [Fact]
    public async Task TestMultipleThrowingObserversProduceAggregateException()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.TestObservableEvent.AddObserver(e => throw new InvalidOperationException("first failure"));
        testEventSource.TestObservableEvent.AddObserver(e => throw new ArgumentException("second failure"));

        AggregateException? caught = null;
        try
        {
            await testEventSource.RaiseTestEventAsync("myValue");
        }
        catch (AggregateException ex)
        {
            caught = ex;
        }

        Assert.NotNull(caught);

        Assert.Equal(2, caught.InnerExceptions.Count);
        Assert.IsType<InvalidOperationException>(caught.InnerExceptions[0]);
        Assert.Equal("first failure", caught.InnerExceptions[0].Message);
        Assert.IsType<ArgumentException>(caught.InnerExceptions[1]);
        Assert.Equal("second failure", caught.InnerExceptions[1].Message);
    }

    [Fact]
    public async Task TestAllExceptionsOfSynchronouslyRunHandlerTaskAreThrownWithoutErrorReporter()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.TestObservableEvent.AddObserver(e => Task.WhenAll(
            Task.FromException(new InvalidOperationException("first failure")),
            Task.FromException(new ArgumentException("second failure"))));

        AggregateException exception = await Assert.ThrowsAsync<AggregateException>(async () => await testEventSource.RaiseTestEventAsync("myValue"));

        Assert.Equal(["first failure", "second failure"], exception.InnerExceptions.Select(inner => inner.Message));
    }

    [Fact]
    [Trait("Rule", "E-14")]
    public async Task TestThrowingAsyncObserverDoesNotPreventSubsequentObserversFromBeingNotified()
    {
        string? observedValue = null;
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.TestObservableEvent.AddObserver(e =>
        {
            return Task.FromException(new InvalidOperationException("async observer failure"));
        });
        testEventSource.TestObservableEvent.AddObserver(e => observedValue = e.EventValue);

        Assert.Equal("async observer failure", (await Assert.ThrowsAnyAsync<InvalidOperationException>(async () => await testEventSource.RaiseTestEventAsync("myValue"))).Message);
        Assert.Equal("myValue", observedValue);
    }

    [Fact]
    public async Task TestNoExceptionThrownWhenAllObserversSucceed()
    {
        string? firstValue = null;
        string? secondValue = null;
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.TestObservableEvent.AddObserver(e => firstValue = e.EventValue);
        testEventSource.TestObservableEvent.AddObserver(e => secondValue = e.EventValue);

        await testEventSource.RaiseTestEventAsync("myValue");

        Assert.Equal("myValue", firstValue);
        Assert.Equal("myValue", secondValue);
    }

    [Fact]
    [Trait("Rule", "E-3")]
    public async Task TestRemovingAlreadyRemovedObserverIsNoOp()
    {
        // Exercises the TryGetValue-returns-false branch in RemoveObserver: calling
        // RemoveObserver with an ID that is no longer in the dictionary must not
        // throw or corrupt observer count.
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        Assert.Equal(1, testEventSource.TestObservableEvent.CurrentObserverCount);

        testEventSource.TestObservableEvent.RemoveObserver(observer.Id);
        Assert.Equal(0, testEventSource.TestObservableEvent.CurrentObserverCount);

        // Second call with the same (now-absent) ID — TryGetValue returns false.
        testEventSource.TestObservableEvent.RemoveObserver(observer.Id);
        Assert.Equal(0, testEventSource.TestObservableEvent.CurrentObserverCount);
    }

    [Fact]
    [Trait("Rule", "E-6")]
    public async Task TestHandlersExecuteInAdditionOrder()
    {
        List<string> eventValues = [];
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => eventValues.Add("first"));
        testEventSource.TestObservableEvent.AddObserver(e => eventValues.Add("second"));

        await testEventSource.RaiseTestEventAsync("myValue");

        Assert.Equal(["first", "second"], eventValues);

        eventValues.Clear();
        observer.Unobserve();
        testEventSource.TestObservableEvent.AddObserver(e => eventValues.Add("first"));

        await testEventSource.RaiseTestEventAsync("myValue");

        Assert.Equal(["second", "first"], eventValues);
    }

    [Fact]
    [Trait("Rule", "E-9")]
    public async Task TestActionHandlerRunAsynchronouslyDoesNotBlockNotification()
    {
        // An Action<T> handler has no Task of its own to become asynchronous, so the
        // RunHandlerAsynchronously option must queue the whole handler to the thread pool.
        // Otherwise the option would be a no-op and the handler would block the caller.
        using ManualResetEventSlim releaseHandler = new(false);
        TaskCompletionSource handlerStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            e =>
            {
                handlerStarted.TrySetResult();
                releaseHandler.Wait();
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);

        observer.StartCapturingTasks();
        Task notifyTask = testEventSource.RaiseTestEventAsync("myValue");

        // Notification completes while the handler is still parked on the reset event; the
        // captured handler task is therefore still running when the wait returns.
        await notifyTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        await handlerStarted.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Task[] capturedTasks = await observer.WaitForCapturedTasksAsync(1, TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Task capturedTask = Assert.Single(capturedTasks);
        Assert.False(capturedTask.IsCompleted);

        releaseHandler.Set();
        await capturedTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.True(capturedTask.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task TestActionHandlerRunAsynchronouslyFaultIsReportedAsAsynchronousFault()
    {
        // Because the handler now runs on the thread pool, an exception it throws is a fault
        // of the queued task: notification itself does not throw, and the fault is surfaced
        // through the observer error reporter as an asynchronous, post-return fault.
        EventObserverErrorInfo? reportedErrorInfo = null;
        TaskCompletionSource reporterInvoked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.SetObserverErrorReporter(errorInfo =>
        {
            reportedErrorInfo = errorInfo;
            reporterInvoked.TrySetResult();
            return Task.CompletedTask;
        });

        // Declared explicitly as Action<T>: a bare `e => throw ...` lambda would bind to the
        // Func<T, Task> overload, which is not the overload under test here.
        Action<TestObservableEventArgs> throwingHandler = e => throw new InvalidOperationException("action handler failure");
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            throwingHandler,
            ObservableEventHandlerOptions.RunHandlerAsynchronously);

        await testEventSource.RaiseTestEventAsync("myValue");
        await reporterInvoked.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.NotNull(reportedErrorInfo);
        Assert.Equal(observer.Id, reportedErrorInfo.ObserverId);
        InvalidOperationException exception = Assert.IsType<InvalidOperationException>(reportedErrorInfo.Exception);
        Assert.Equal("action handler failure", exception.Message);
        Assert.True(reportedErrorInfo.IsAsynchronousHandler);
        Assert.True(reportedErrorInfo.FaultOccurredAfterHandlerReturned);
    }

    [Fact]
    public async Task TestSynchronousHandlerFailuresAreReportedWithEachObserversIdentity()
    {
        // With a reporter installed, each failing synchronously-run observer is reported individually, identified
        // as it would be were it run asynchronously, and notification neither throws nor stops at the failure.
        List<EventObserverErrorInfo> reports = [];
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.SetObserverErrorReporter(errorInfo =>
        {
            reports.Add(errorInfo);
            return Task.CompletedTask;
        });

        Action<TestObservableEventArgs> firstFailingHandler = e => throw new InvalidOperationException("first failure");
        Action<TestObservableEventArgs> secondFailingHandler = e => throw new ArgumentException("second failure");
        bool succeedingObserverNotified = false;
        EventObserver<TestObservableEventArgs> firstObserver = testEventSource.TestObservableEvent.AddObserver(firstFailingHandler, description: "first observer");
        testEventSource.TestObservableEvent.AddObserver(e => succeedingObserverNotified = true);
        EventObserver<TestObservableEventArgs> secondObserver = testEventSource.TestObservableEvent.AddObserver(secondFailingHandler, description: "second observer");

        await testEventSource.RaiseTestEventAsync("myValue");

        Assert.True(succeedingObserverNotified);
        Assert.Collection(
            reports,
            report =>
            {
                Assert.Equal("testModule.testEvent", report.ObservableEventName);
                Assert.Equal(firstObserver.Id, report.ObserverId);
                Assert.Equal("first observer", report.ObserverDescription);
                Assert.Equal("first failure", Assert.IsType<InvalidOperationException>(report.Exception).Message);
                Assert.False(report.IsAsynchronousHandler);
                Assert.False(report.FaultOccurredAfterHandlerReturned);
            },
            report =>
            {
                Assert.Equal(secondObserver.Id, report.ObserverId);
                Assert.Equal("second observer", report.ObserverDescription);
                Assert.IsType<ArgumentException>(report.Exception);
            });
    }

    [Fact]
    public async Task TestAsynchronousFuncHandlerThrowingBeforeReturningItsTaskIsReportedAfterReturn()
    {
        // A handler run asynchronously that throws before it returns its task is treated as having returned a
        // faulted task: the failure is not thrown back at the producer, and is reported as any other failure of an
        // asynchronously-run handler is.
        EventObserverErrorInfo? reportedErrorInfo = null;
        TaskCompletionSource reporterInvoked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.SetObserverErrorReporter(errorInfo =>
        {
            reportedErrorInfo = errorInfo;
            reporterInvoked.TrySetResult();
            return Task.CompletedTask;
        });

        Func<TestObservableEventArgs, Task> throwingHandler = e => throw new InvalidOperationException("thrown before returning");
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(throwingHandler, ObservableEventHandlerOptions.RunHandlerAsynchronously);

        await testEventSource.RaiseTestEventAsync("myValue");
        await reporterInvoked.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.NotNull(reportedErrorInfo);
        Assert.Equal(observer.Id, reportedErrorInfo.ObserverId);
        Assert.Equal("thrown before returning", Assert.IsType<InvalidOperationException>(reportedErrorInfo.Exception).Message);
        Assert.True(reportedErrorInfo.IsAsynchronousHandler);
        Assert.True(reportedErrorInfo.FaultOccurredAfterHandlerReturned);
    }

    [Fact]
    public async Task TestAsynchronousFuncHandlerThrowingBeforeReturningItsTaskDoesNotThrowWithoutReporter()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        Func<TestObservableEventArgs, Task> throwingHandler = e => throw new InvalidOperationException("thrown before returning");
        testEventSource.TestObservableEvent.AddObserver(throwingHandler, ObservableEventHandlerOptions.RunHandlerAsynchronously);

        await testEventSource.RaiseTestEventAsync("myValue");
    }

    [Fact]
    public async Task TestActionHandlerRunSynchronouslyExecutesInlineOnNotifyingThread()
    {
        int notifyingThreadId = Environment.CurrentManagedThreadId;
        int handlerThreadId = -1;
        bool handlerCompleted = false;
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.TestObservableEvent.AddObserver(e =>
        {
            handlerThreadId = Environment.CurrentManagedThreadId;
            handlerCompleted = true;
        });

        // Checked before this thread is given up by an await, after which it could itself run a handler that
        // had been queued to the thread pool.
        Task notifyTask = testEventSource.RaiseTestEventAsync("myValue");
        Assert.True(handlerCompleted);
        Assert.Equal(notifyingThreadId, handlerThreadId);
        await notifyTask;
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
    [Trait("Rule", "E-2")]
    public async Task TestObserverSetMutatedDuringDispatchDoesNotDisturbThatDispatch()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        ObservableEvent<TestObservableEventArgs> observable = testEventSource.TestObservableEvent;

        int steadyInvocations = 0;
        EventObserver<TestObservableEventArgs> steady1 = observable.AddObserver(_ => Interlocked.Increment(ref steadyInvocations));
        EventObserver<TestObservableEventArgs> mutator = observable.AddObserver(_ =>
        {
            EventObserver<TestObservableEventArgs> transient = observable.AddObserver(_ => Interlocked.Increment(ref steadyInvocations));
            transient.Unobserve();
        });
        EventObserver<TestObservableEventArgs> steady2 = observable.AddObserver(_ => Interlocked.Increment(ref steadyInvocations));

        await testEventSource.RaiseTestEventAsync("mutate");

        Assert.Equal(2, steadyInvocations);
        Assert.Equal(3, observable.CurrentObserverCount);

        await testEventSource.RaiseTestEventAsync("after");

        Assert.Equal(4, steadyInvocations);
        Assert.Equal(3, observable.CurrentObserverCount);

        steady1.Unobserve();
        mutator.Unobserve();
        steady2.Unobserve();
        Assert.Equal(0, observable.CurrentObserverCount);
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
    [Trait("Rule", "E-2")]
    public async Task TestAReportOfAFailureThatNobodyObservesIsNotKept()
    {
        ScriptedConnection connection = new();
        await using Transport transport = new(connection);
        LogRecorder logs = new(transport.OnLogMessage, entry => entry.Level == WebDriverBiDiLogLevel.Warn);
        transport.OnUnknownMessageReceived.AddObserver(_ => throw new InvalidOperationException("handler failure"));
        await transport.ConnectAsync(Url, TestToken);
        await DeliverAsync(connection, UnknownJson);
        await logs.WaitForAsync(entry => entry.Message.EndsWith("handler failure", StringComparison.Ordinal), TestToken);

        int reportCount = 0;
        transport.OnEventHandlerErrorOccurred.AddObserver(_ => Interlocked.Increment(ref reportCount));

        // Reports and log messages are delivered in one order, so a report that had been kept would come first.
        await logs.FlushAsync(connection.RaiseLogMessageEventAsync, TestToken);
        Assert.Equal(0, reportCount);
    }

    private static Task WithinBoundAsync(Task task) => task.WaitAsync(TestTimeouts.SafetyBound, TestToken);

    private static Task<T> WithinBoundAsync<T>(Task<T> task) => task.WaitAsync(TestTimeouts.SafetyBound, TestToken);

    private sealed class UnreadableException : Exception
    {
        public override string Message => throw new InvalidOperationException("Simulated failure");
    }
}
