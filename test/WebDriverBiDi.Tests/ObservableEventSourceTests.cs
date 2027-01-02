namespace WebDriverBiDi;

using WebDriverBiDi.Protocol;
using WebDriverBiDi.TestUtilities;

public partial class ObservableEventSourceTests
{
    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public void TestConstructorDefaults()
    {
        ObservableEventSource<TestObservableEventArgs> eventSource = new("testModule.testEvent");
        Assert.Equal("testModule.testEvent", eventSource.Event.EventName);
        Assert.Equal(0u, eventSource.Event.MaxObserverCount);
        Assert.Equal(0, eventSource.Event.CurrentObserverCount);
    }

    [Fact]
    public void TestConstructorWithMaxObserverCount()
    {
        ObservableEventSource<TestObservableEventArgs> eventSource = new("testModule.testEvent", 1);
        Assert.Equal(1u, eventSource.Event.MaxObserverCount);
        eventSource.Event.AddObserver(e => { });
        Assert.Throws<WebDriverBiDiException>(() => eventSource.Event.AddObserver(e => { }));
    }

    [Fact]
    public void TestEventIsSameInstance()
    {
        ObservableEventSource<TestObservableEventArgs> eventSource = new("testModule.testEvent");
        Assert.Same(eventSource.Event, eventSource.Event);
    }

    [Fact]
    public async Task TestNotifyObserversAsyncNotifiesEventObservers()
    {
        ObservableEventSource<TestObservableEventArgs> eventSource = new("testModule.testEvent");
        string? observedValue = null;
        eventSource.Event.AddObserver(e => observedValue = e.EventValue);

        await eventSource.NotifyObserversAsync(new TestObservableEventArgs("myValue"));

        Assert.Equal("myValue", observedValue);
    }

    [Fact]
    [Trait("Rule", "E-5")]
    public async Task TestNotifyObserversAsyncWithoutObserversReachesNobody()
    {
        ObservableEventSource<TestObservableEventArgs> eventSource = new("testModule.testEvent");
        List<string> observedValues = [];

        await eventSource.NotifyObserversAsync(new TestObservableEventArgs("unobserved"));
        eventSource.Event.AddObserver(e => observedValues.Add(e.EventValue));
        await eventSource.NotifyObserversAsync(new TestObservableEventArgs("observed"));

        Assert.Equal(["observed"], observedValues);
    }

    [Fact]
    public async Task TestNotifyObserversAsyncPropagatesFailureWithoutReporter()
    {
        ObservableEventSource<TestObservableEventArgs> eventSource = new("testModule.testEvent");
        Action<TestObservableEventArgs> throwingHandler = e => throw new InvalidOperationException("handler failure");
        eventSource.Event.AddObserver(throwingHandler);

        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => eventSource.NotifyObserversAsync(new TestObservableEventArgs("myValue")));
        Assert.Equal("handler failure", exception.Message);
    }

    [Fact]
    public async Task TestReporterSetAfterObserverAddedReceivesFailure()
    {
        ObservableEventSource<TestObservableEventArgs> eventSource = new("testModule.testEvent");
        Action<TestObservableEventArgs> throwingHandler = e => throw new InvalidOperationException("handler failure");
        EventObserver<TestObservableEventArgs> observer = eventSource.Event.AddObserver(throwingHandler);

        List<EventObserverErrorInfo> reports = [];
        eventSource.SetObserverErrorReporter(errorInfo =>
        {
            reports.Add(errorInfo);
            return Task.CompletedTask;
        });

        await eventSource.NotifyObserversAsync(new TestObservableEventArgs("myValue"));

        EventObserverErrorInfo report = Assert.Single(reports);
        Assert.Equal("testModule.testEvent", report.ObservableEventName);
        Assert.Equal(observer.Id, report.ObserverId);
        Assert.Equal("handler failure", Assert.IsType<InvalidOperationException>(report.Exception).Message);
    }

    [Fact]
    public async Task TestObserversMeasureTimeWithTheGivenProvider()
    {
        TestTimeProvider timeProvider = new();
        ObservableEventSource<TestObservableEventArgs> eventSource = new("testModule.testEvent", timeProvider: timeProvider);
        EventObserver<TestObservableEventArgs> observer = eventSource.Event.AddObserver(_ => { });
        observer.StartCapturingTasks();
        TimeSpan timeout = TimeSpan.FromHours(1);

        Task<Task[]> waitTask = observer.WaitForCapturedTasksAsync(1, timeout, TestContext.Current.CancellationToken);
        await timeProvider.AdvanceUntilCompletedAsync(waitTask, timeout, TestContext.Current.CancellationToken);

        Assert.Empty(await waitTask);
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
