namespace WebDriverBiDi;

using TestUtilities;

public class ObservableEventSourceTests
{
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
}
