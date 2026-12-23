namespace WebDriverBiDi.TestUtilities;

public class TestWebDriverBiDiEventSource
{
    private readonly ObservableEventSource<TestObservableEventArgs> eventSource;

    public TestWebDriverBiDiEventSource()
        : this(TimeProvider.System)
    {
    }

    public TestWebDriverBiDiEventSource(TimeProvider timeProvider)
        : this(timeProvider, 0)
    {
    }

    public TestWebDriverBiDiEventSource(uint maxObserverCount)
        : this(TimeProvider.System, maxObserverCount)
    {
    }

    public TestWebDriverBiDiEventSource(TimeProvider timeProvider, uint maxObserverCount)
    {
        this.eventSource = new ObservableEventSource<TestObservableEventArgs>("testModule.testEvent", maxObserverCount, timeProvider);
    }

    public ObservableEvent<TestObservableEventArgs> TestObservableEvent => this.eventSource.Event;

    public async Task RaiseTestEventAsync(string eventValue)
    {
        await this.eventSource.NotifyObserversAsync(new TestObservableEventArgs(eventValue));
    }

    public void SetObserverErrorReporter(Func<EventObserverErrorInfo, Task> reporter)
    {
        this.eventSource.SetObserverErrorReporter(reporter);
    }
}
