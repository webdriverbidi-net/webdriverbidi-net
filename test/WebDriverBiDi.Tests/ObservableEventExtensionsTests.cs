namespace WebDriverBiDi;

using System.Runtime.CompilerServices;
using WebDriverBiDi.TestUtilities;

public class ObservableEventExtensionsTests
{
    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TestToObservableReturnsIObservable()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        IObservable<TestObservableEventArgs> observable = testEventSource.TestObservableEvent.ToObservable();
        Assert.NotNull(observable);
    }

    [Fact]
    [Trait("Rule", "E-35")]
    public async Task TestSubscribeReceivesRaisedEvents()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        IObservable<TestObservableEventArgs> observable = testEventSource.TestObservableEvent.ToObservable();

        List<string> received = [];
        TaskCompletionSource<bool> twoReceived = new();
        using IDisposable subscription = observable.Subscribe(new DelegateObserver<TestObservableEventArgs>(
            onNext: e =>
            {
                received.Add(e.EventValue);
                if (received.Count == 2)
                {
                    twoReceived.TrySetResult(true);
                }
            }));

        await testEventSource.RaiseTestEventAsync("value1");
        await testEventSource.RaiseTestEventAsync("value2");
        await twoReceived.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Equal(2, received.Count);
        Assert.Equal("value1", received[0]);
        Assert.Equal("value2", received[1]);
    }

    [Fact]
    public async Task TestSubscribeReturnsIDisposable()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        IObservable<TestObservableEventArgs> observable = testEventSource.TestObservableEvent.ToObservable();
        IDisposable subscription = observable.Subscribe(new DelegateObserver<TestObservableEventArgs>());
        Assert.NotNull(subscription);
        Assert.IsType<IDisposable>(subscription, exactMatch: false);
        await testEventSource.RaiseTestEventAsync("value");
        subscription.Dispose();
    }

    [Fact]
    public async Task TestDisposingSubscriptionCallsOnCompleted()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        IObservable<TestObservableEventArgs> observable = testEventSource.TestObservableEvent.ToObservable();

        TaskCompletionSource<bool> completed = new();
        IDisposable subscription = observable.Subscribe(new DelegateObserver<TestObservableEventArgs>(
            onCompleted: () => completed.TrySetResult(true)));

        subscription.Dispose();
        await completed.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.True(completed.Task.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task TestDisposingSubscriptionStopsDeliveringEvents()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        IObservable<TestObservableEventArgs> observable = testEventSource.TestObservableEvent.ToObservable();

        List<string> received = [];
        TaskCompletionSource<bool> completed = new();
        IDisposable subscription = observable.Subscribe(new DelegateObserver<TestObservableEventArgs>(
            onNext: e => received.Add(e.EventValue),
            onCompleted: () => completed.TrySetResult(true)));

        await testEventSource.RaiseTestEventAsync("before");
        Assert.Equal(1, testEventSource.TestObservableEvent.CurrentObserverCount);

        subscription.Dispose();

        // OnCompleted is raised only after the delivery loop has finished iterating the
        // collector's event stream, so once it has fired that loop can never call OnNext
        // again; and disposing the subscription detaches the collector from the source,
        // so no later event can even be queued. Both facts are observable directly, with
        // no need to wait for a background task that could still be running.
        await completed.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Equal(0, testEventSource.TestObservableEvent.CurrentObserverCount);

        int countAfterDispose = received.Count;
        Assert.Equal(["before"], received);

        // NotifyObserversAsync awaits every attached observer, so when this returns any
        // delivery that could have happened has happened.
        await testEventSource.RaiseTestEventAsync("after");
        Assert.Equal(countAfterDispose, received.Count);
    }

    [Fact]
    [Trait("Rule", "E-37")]
    public async Task TestOnErrorCalledWhenOnNextThrows()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        IObservable<TestObservableEventArgs> observable = testEventSource.TestObservableEvent.ToObservable();

        TaskCompletionSource<Exception> errorReceived = new();
        InvalidOperationException thrown = new("observer failure");
        IDisposable subscription = observable.Subscribe(new DelegateObserver<TestObservableEventArgs>(
            onNext: _ => throw thrown,
            onError: ex => errorReceived.TrySetResult(ex)));

        await testEventSource.RaiseTestEventAsync("value");
        Exception received = await errorReceived.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Same(thrown, received);
    }

    [Fact]
    [Trait("Rule", "E-36")]
    public async Task TestOnCompletedNotCalledAfterOnError()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        bool isCompletedCalled = false;
        TaskCompletionSource errorReceived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        IDisposable subscription = testEventSource.TestObservableEvent.ToObservable().Subscribe(new DelegateObserver<TestObservableEventArgs>(
            onNext: _ => throw new InvalidOperationException("observer failure"),
            onError: _ => errorReceived.TrySetResult(),
            onCompleted: () => isCompletedCalled = true));

        await testEventSource.RaiseTestEventAsync("value");
        await errorReceived.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // Once the delivery loop has ended, no further call can be made.
        await Assert.IsType<ObservableEventSubscription<TestObservableEventArgs>>(subscription).CompletionTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.False(isCompletedCalled);
    }

    [Fact]
    [Trait("Rule", "E-37")]
    public async Task TestSubscriptionIsRemovedFromTheEventWhenOnNextThrows()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        IObservable<TestObservableEventArgs> observable = testEventSource.TestObservableEvent.ToObservable();
        IDisposable subscription = observable.Subscribe(new DelegateObserver<TestObservableEventArgs>(
            onNext: _ => throw new InvalidOperationException("observer failure"),
            onError: _ => { }));
        Assert.Equal(1, testEventSource.TestObservableEvent.CurrentObserverCount);

        await testEventSource.RaiseTestEventAsync("value");
        await Assert.IsType<ObservableEventSubscription<TestObservableEventArgs>>(subscription).CompletionTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Equal(0, testEventSource.TestObservableEvent.CurrentObserverCount);
    }

    [Fact]
    [Trait("Rule", "E-36")]
    public async Task TestOnErrorNotCalledWhenOnCompletedThrows()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        IObservable<TestObservableEventArgs> observable = testEventSource.TestObservableEvent.ToObservable();

        TaskCompletionSource completedInvoked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource errorInvoked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        IDisposable subscription = observable.Subscribe(new DelegateObserver<TestObservableEventArgs>(
            onCompleted: () =>
            {
                completedInvoked.TrySetResult();
                throw new InvalidOperationException("completion failure");
            },
            onError: _ => errorInvoked.TrySetResult()));

        // Disposing the subscription ends the delivery loop, which invokes OnCompleted.
        subscription.Dispose();
        await completedInvoked.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // The Rx grammar requires OnCompleted to be terminal: even though it threw, OnError must
        // not follow it. Once the delivery loop has ended no further observer call can be made, so
        // waiting for Completion makes the absence of OnError a deterministic fact.
        await Assert.IsType<ObservableEventSubscription<TestObservableEventArgs>>(subscription).CompletionTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.False(errorInvoked.Task.IsCompleted);
    }

    [Fact]
    [Trait("Rule", "E-18")]
    [Trait("Rule", "E-39")]
    public async Task TestOnCompletedThrowingDoesNotLeaveAnUnobservedTaskException()
    {
        // The delivery loop runs on a discarded task, so an exception escaping it is never
        // awaited by anyone: it would sit on the task until the finalizer raised
        // TaskScheduler.UnobservedTaskException, surfacing in whatever code happened to be
        // running when the garbage collector ran. A contract-violating OnCompleted must
        // therefore be swallowed rather than allowed to fault the loop.
        //
        // The subscription runs in a separate method so that nothing in this test roots the delivery task, and
        // the collection is asserted before the monitor, because a task that was never collected could not
        // have raised the event whatever the adapter did.
        using UnobservedTaskExceptionMonitor monitor = new("unobserved completion failure");

        WeakReference<Task> weakCompletion = await SubscribeAndCompleteWithThrowingObserverAsync();

        Assert.True(await UnobservedTaskExceptionMonitor.CollectAsync(weakCompletion), "The delivery task was not collected, so the check below would prove nothing.");
        Assert.False(monitor.Raised, monitor.Exception?.ToString());

        [MethodImpl(MethodImplOptions.NoInlining)]
        static async Task<WeakReference<Task>> SubscribeAndCompleteWithThrowingObserverAsync()
        {
            TestWebDriverBiDiEventSource testEventSource = new();
            IObservable<TestObservableEventArgs> observable = testEventSource.TestObservableEvent.ToObservable();

            TaskCompletionSource completedInvoked = new(TaskCreationOptions.RunContinuationsAsynchronously);
            IDisposable subscription = observable.Subscribe(new DelegateObserver<TestObservableEventArgs>(
                onCompleted: () =>
                {
                    completedInvoked.TrySetResult();
                    throw new InvalidOperationException("unobserved completion failure");
                }));

            // Disposing the subscription ends the delivery loop, which invokes OnCompleted.
            subscription.Dispose();
            await completedInvoked.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

            // The signal above is raised from inside OnCompleted, so the delivery loop has not
            // necessarily finished unwinding yet. Wait for it to reach its final state before
            // returning, or the collection races the fault and the assertion passes for the
            // wrong reason. The wait is a continuation that never reads the task's Exception, so it
            // does not itself observe a fault and cannot mask the very thing the test checks.
            Task completion = Assert.IsType<ObservableEventSubscription<TestObservableEventArgs>>(subscription).CompletionTask;
            await completion.ContinueWith(static _ => { }, TaskContinuationOptions.ExecuteSynchronously)
                .WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
            return new WeakReference<Task>(completion);
        }
    }

    [Fact]
    [Trait("Rule", "E-35")]
    public async Task TestMultipleSubscribersEachReceiveAllEvents()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        IObservable<TestObservableEventArgs> observable = testEventSource.TestObservableEvent.ToObservable();

        List<string> received1 = [];
        List<string> received2 = [];
        TaskCompletionSource<bool> sub1Done = new();
        TaskCompletionSource<bool> sub2Done = new();

        using IDisposable subscription1 = observable.Subscribe(new DelegateObserver<TestObservableEventArgs>(
            onNext: e =>
            {
                received1.Add(e.EventValue);
                if (received1.Count == 2)
                {
                    sub1Done.TrySetResult(true);
                }
            }));

        using IDisposable subscription2 = observable.Subscribe(new DelegateObserver<TestObservableEventArgs>(
            onNext: e =>
            {
                received2.Add(e.EventValue);
                if (received2.Count == 2)
                {
                    sub2Done.TrySetResult(true);
                }
            }));

        await testEventSource.RaiseTestEventAsync("value1");
        await testEventSource.RaiseTestEventAsync("value2");
        await Task.WhenAll(
            sub1Done.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken),
            sub2Done.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));

        Assert.Equal(2, received1.Count);
        Assert.Equal(2, received2.Count);
    }

    [Fact]
    public async Task TestToObservableOnSameSourceProducesIndependentObservables()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        IObservable<TestObservableEventArgs> observable1 = testEventSource.TestObservableEvent.ToObservable();
        IObservable<TestObservableEventArgs> observable2 = testEventSource.TestObservableEvent.ToObservable();

        TaskCompletionSource<string> result1 = new();
        TaskCompletionSource<string> result2 = new();

        using IDisposable sub1 = observable1.Subscribe(new DelegateObserver<TestObservableEventArgs>(
            onNext: e => result1.TrySetResult(e.EventValue)));
        using IDisposable sub2 = observable2.Subscribe(new DelegateObserver<TestObservableEventArgs>(
            onNext: e => result2.TrySetResult(e.EventValue)));

        await testEventSource.RaiseTestEventAsync("value");
        await Task.WhenAll(
            result1.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken),
            result2.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));

        Assert.Equal("value", await result1.Task);
        Assert.Equal("value", await result2.Task);
    }

    [Fact]
    [Trait("Rule", "E-39")]
    public async Task TestSubscriptionCompletionEndsAfterOnCompleted()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        IObservable<TestObservableEventArgs> observable = testEventSource.TestObservableEvent.ToObservable();

        bool completedBeforeCompletion = false;
        ObservableEventSubscription<TestObservableEventArgs>? subscription = null;
        subscription = Assert.IsType<ObservableEventSubscription<TestObservableEventArgs>>(observable.Subscribe(new DelegateObserver<TestObservableEventArgs>(
            onCompleted: () => completedBeforeCompletion = !subscription!.CompletionTask.IsCompleted)));

        // Delivery is still running while the subscription is live.
        Assert.False(subscription.CompletionTask.IsCompleted);

        subscription.Dispose();
        await subscription.CompletionTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // Completion follows OnCompleted, never precedes it.
        Assert.True(subscription.CompletionTask.IsCompletedSuccessfully);
        Assert.True(completedBeforeCompletion);
    }

    [Fact]
    [Trait("Rule", "E-39")]
    public async Task TestSubscriptionCompletionEndsAfterOnError()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        IObservable<TestObservableEventArgs> observable = testEventSource.TestObservableEvent.ToObservable();

        IDisposable subscription = observable.Subscribe(new DelegateObserver<TestObservableEventArgs>(
            onNext: _ => throw new InvalidOperationException("observer failure"),
            onError: _ => throw new InvalidOperationException("error handler failure")));

        await testEventSource.RaiseTestEventAsync("value");

        // OnNext threw, so the loop reported the error and ended on its own, without disposal;
        // the error handler's own exception is discarded rather than faulting the task.
        Task completion = Assert.IsType<ObservableEventSubscription<TestObservableEventArgs>>(subscription).CompletionTask;
        await completion.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.True(completion.IsCompletedSuccessfully);

        // Disposing after the loop already released the collector is harmless.
        subscription.Dispose();
        subscription.Dispose();
    }

    [Fact]
    public void TestToObservableThrowsForNullSource()
    {
        ObservableEvent<TestObservableEventArgs> source = null!;
        ArgumentNullException exception = Assert.ThrowsAny<ArgumentNullException>(() => source.ToObservable());
        Assert.Equal("source", exception.ParamName);
    }

    [Fact]
    public void TestSubscribeThrowsForNullObserver()
    {
        // Left unguarded, the subscription is created and counts against MaxObserverCount, and the
        // failure surfaces only at the first event: the delivery loop catches the
        // NullReferenceException, reports it to the null observer, swallows that failure too, and
        // disposes the collector, so the caller holds a subscription that delivers nothing.
        TestWebDriverBiDiEventSource testEventSource = new();
        IObservable<TestObservableEventArgs> observable = testEventSource.TestObservableEvent.ToObservable();

        ArgumentNullException exception = Assert.ThrowsAny<ArgumentNullException>(() => observable.Subscribe(null!));
        Assert.Equal("observer", exception.ParamName);
        Assert.Equal(0, testEventSource.TestObservableEvent.CurrentObserverCount);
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
        Assert.Equal(2, other.TakeCollectedEventData().Count);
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
        _ = Assert.Single(reports.TakeCollectedEventData());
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
}
