namespace WebDriverBiDi;

using System.Collections.ObjectModel;
using System.Text;
using WebDriverBiDi.Protocol;
using WebDriverBiDi.TestUtilities;

[Collection("EventSourceTests")]
public partial class EventObserverTests
{
    private const string Url = "ws://localhost";
    private const string UnknownJson = """{ "type": "unknown" }""";

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TestAsynchronousHandlerCountIsPublishedInOrder()
    {
        TaskCompletionSource releaseHandlers = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ObservableEventSource<TestEventArgs> eventSource = new("test.event");
        eventSource.Event.AddObserver(_ => releaseHandlers.Task, ObservableEventHandlerOptions.RunHandlerAsynchronously);

        // Published while the first count is still being published, on another thread. That thread either publishes its
        // count at once, ahead of the first, or waits for the first to be published.
        Thread secondNotification = new(() => eventSource.NotifyObserversAsync(new TestEventArgs()).GetAwaiter().GetResult());
        using InterruptingCountListener listener = new(() =>
        {
            secondNotification.Start();
            Assert.True(SpinWait.SpinUntil(() => !secondNotification.IsAlive || secondNotification.ThreadState.HasFlag(ThreadState.WaitSleepJoin), TestTimeouts.SafetyBound));
        });
        await eventSource.NotifyObserversAsync(new TestEventArgs());
        Assert.True(secondNotification.Join(TestTimeouts.SafetyBound));

        IReadOnlyList<int> counts = listener.Counts;
        releaseHandlers.TrySetResult();

        // The counter is shared, so settle it before another test reads it.
        Assert.True(SpinWait.SpinUntil(() => listener.Counts.Count == counts.Count + 2, TestTimeouts.SafetyBound));
        Assert.Equal(2, counts.Count);
        Assert.Equal(counts[0] + 1, counts[1]);
    }

    [Fact]
    public async Task TestAsynchronousHandlerCountIncludesHandlersStartedWhileNothingListened()
    {
        TaskCompletionSource releaseHandlers = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ObservableEventSource<TestEventArgs> eventSource = new("test.event");
        eventSource.Event.AddObserver(_ => releaseHandlers.Task, ObservableEventHandlerOptions.RunHandlerAsynchronously);

        int countBefore;
        using (InterruptingCountListener earlierListener = new(() => { }))
        {
            await eventSource.NotifyObserversAsync(new TestEventArgs());
            countBefore = Assert.Single(earlierListener.Counts);
        }

        await eventSource.NotifyObserversAsync(new TestEventArgs());

        using InterruptingCountListener listener = new(() => { });
        await eventSource.NotifyObserversAsync(new TestEventArgs());
        int countAfter = Assert.Single(listener.Counts);
        releaseHandlers.TrySetResult();

        // The counter is shared, so settle it before another test reads it.
        Assert.True(SpinWait.SpinUntil(() => listener.Counts.Count == 4, TestTimeouts.SafetyBound));
        Assert.Equal(countBefore + 2, countAfter);
        Assert.Equal([countAfter, countAfter - 1, countAfter - 2, countAfter - 3], listener.Counts);
    }

    [Fact]
    public async Task TestObserverCanHandleObservableEvent()
    {
        string? observedValue = null;
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.TestObservableEvent.AddObserver(e => observedValue = e.EventValue);
        await testEventSource.RaiseTestEventAsync("myValue");
        Assert.NotNull(observedValue);
        Assert.Equal("myValue", observedValue);
    }

    [Fact]
    public async Task TestDisposeAfterDisposeAsyncDoesNotThrow()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        await observer.DisposeAsync();
        observer.Dispose();
    }

    [Fact]
    public async Task TestDoubleDisposeAsyncDoesNotThrow()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        await observer.DisposeAsync();
        await observer.DisposeAsync();
    }

    [Fact]
    public async Task TestDisposeAsyncAfterDisposeDoesNotThrow()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.Dispose();
        await observer.DisposeAsync();
    }

    [Fact]
    public async Task TestDisposeRemovesObserver()
    {
        string? observedValue = null;
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => observedValue = e.EventValue);
        await testEventSource.RaiseTestEventAsync("myValue1");
        Assert.Equal("myValue1", observedValue);

        observer.Dispose();
        Assert.Equal(0, testEventSource.TestObservableEvent.CurrentObserverCount);

        await testEventSource.RaiseTestEventAsync("myValue2");
        Assert.Equal("myValue1", observedValue);
    }

    [Fact]
    public async Task TestUsingPatternRemovesObserver()
    {
        string? observedValue = null;
        TestWebDriverBiDiEventSource testEventSource = new();

        using (EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => observedValue = e.EventValue))
        {
            await testEventSource.RaiseTestEventAsync("myValue1");

            Assert.Equal("myValue1", observedValue);
            Assert.Equal(1, testEventSource.TestObservableEvent.CurrentObserverCount);
        }

        Assert.Equal(0, testEventSource.TestObservableEvent.CurrentObserverCount);

        await testEventSource.RaiseTestEventAsync("myValue2");
        Assert.Equal("myValue1", observedValue);
    }

    [Fact]
    [Trait("Rule", "E-3")]
    public async Task TestDoubleDisposeDoesNotThrow()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.Dispose();
        observer.Dispose();
    }

    [Fact]
    public async Task TestDisposeAsyncRemovesObserver()
    {
        string? observedValue = null;
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => observedValue = e.EventValue);
        await testEventSource.RaiseTestEventAsync("myValue1");
        Assert.Equal("myValue1", observedValue);

        await observer.DisposeAsync();
        Assert.Equal(0, testEventSource.TestObservableEvent.CurrentObserverCount);

        await testEventSource.RaiseTestEventAsync("myValue2");
        Assert.Equal("myValue1", observedValue);
    }

    [Fact]
    public async Task TestAwaitUsingPatternRemovesObserver()
    {
        string? observedValue = null;
        TestWebDriverBiDiEventSource testEventSource = new();

        await using (EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => observedValue = e.EventValue))
        {
            await testEventSource.RaiseTestEventAsync("myValue1");

            Assert.Equal("myValue1", observedValue);
            Assert.Equal(1, testEventSource.TestObservableEvent.CurrentObserverCount);
        }

        Assert.Equal(0, testEventSource.TestObservableEvent.CurrentObserverCount);

        await testEventSource.RaiseTestEventAsync("myValue2");
        Assert.Equal("myValue1", observedValue);
    }

    [Fact]
    public async Task TestHandlerRunAsynchronouslyWithAsyncSuccessCompletesWithoutError()
    {
        bool handlerCompleted = false;
        TaskCompletionSource handlerReachedAsyncTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource resumeHandlerTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource handlerFinishedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.TestObservableEvent.AddObserver(
            async _ =>
            {
                handlerReachedAsyncTaskCompletionSource.TrySetResult();

                // The handler is suspended here until the test releases it, so that the
                // assertion below observes a handler that has started and has provably not
                // finished, rather than betting that a yielded continuation has not yet run.
                await resumeHandlerTaskCompletionSource.Task;
                handlerCompleted = true;
                handlerFinishedTaskCompletionSource.TrySetResult();
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);

        await testEventSource.RaiseTestEventAsync("myValue");

        // handlerReachedAsyncTaskCompletionSource is set before the first real await, so the
        // handler has started but has not yet set handlerCompleted.
        await handlerReachedAsyncTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.False(handlerCompleted);

        resumeHandlerTaskCompletionSource.SetResult();
        await handlerFinishedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.True(handlerCompleted);
    }

    [Fact]
    public async Task TestAsyncHandlerRaisesIncrementThenDecrementEventSourceEvent()
    {
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using TestEventListener listener = new();
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.TestObservableEvent.AddObserver(
            async _ => await taskCompletionSource.Task,
            ObservableEventHandlerOptions.RunHandlerAsynchronously);

        await testEventSource.RaiseTestEventAsync("myValue");

        // Wait for the increment event to land.
        List<System.Diagnostics.Tracing.EventWrittenEventArgs> incrementEvents = listener.WaitForEventCount("AsyncHandlerTaskCount", 1, TestTimeouts.SafetyBound);
        Assert.NotEmpty(incrementEvents);
        int? incrementPayload = incrementEvents[0].Payload is [int c] ? c : null;
        Assert.NotNull(incrementPayload);

        taskCompletionSource.TrySetResult();

        // Wait for the decrement event to land.
        List<System.Diagnostics.Tracing.EventWrittenEventArgs> allEvents = listener.WaitForEventCount("AsyncHandlerTaskCount", 2, TestTimeouts.SafetyBound);
        Assert.True(allEvents.Count >= 2);

        // The count is process-wide, so a handler left by an earlier test can lower it between the
        // two events; the second value is below the first either way.
        ReadOnlyCollection<object?>? firstPayload = allEvents[0].Payload;
        Assert.NotNull(firstPayload);
        int firstValue = Assert.IsType<int>(firstPayload[0]);
        ReadOnlyCollection<object?>? lastPayload = allEvents[^1].Payload;
        Assert.NotNull(lastPayload);
        int lastValue = Assert.IsType<int>(lastPayload[0]);
        Assert.True(lastValue < firstValue);
    }

    [Fact]
    public async Task TestAsyncHandlerFaultStillRaisesDecrementEventSourceEvent()
    {
        using TestEventListener listener = new();
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.TestObservableEvent.AddObserver(
            async _ =>
            {
                await Task.Yield();
                throw new InvalidOperationException("async fault");
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);

        await testEventSource.RaiseTestEventAsync("myValue");

        List<System.Diagnostics.Tracing.EventWrittenEventArgs> allEvents = listener.WaitForEventCount("AsyncHandlerTaskCount", 2, TestTimeouts.SafetyBound);
        Assert.True(allEvents.Count >= 2);
    }

    [Fact]
    public async Task TestSynchronouslyCompletedAsyncHandlerRaisesBalancedCounterEvents()
    {
        // The completion continuation is attached even when the handler task has already
        // completed by the time the observer processes it, so that a handler faulting in
        // that window cannot escape fault observation and error reporting (see
        // EventObserver{T}.NotifyAsync). A synchronously completed handler therefore
        // raises a balanced increment/decrement pair of counter events.
        using TestEventListener listener = new();
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.TestObservableEvent.AddObserver(
            _ => Task.CompletedTask,
            ObservableEventHandlerOptions.RunHandlerAsynchronously);

        await testEventSource.RaiseTestEventAsync("myValue");

        List<System.Diagnostics.Tracing.EventWrittenEventArgs> allEvents = listener.WaitForEventCount("AsyncHandlerTaskCount", 2, TestTimeouts.SafetyBound);
        Assert.Equal(2, allEvents.Count);
        ReadOnlyCollection<object?>? firstPayload = allEvents[0].Payload;
        Assert.NotNull(firstPayload);
        int firstValue = Assert.IsType<int>(firstPayload[0]);
        ReadOnlyCollection<object?>? lastPayload = allEvents[1].Payload;
        Assert.NotNull(lastPayload);
        int lastValue = Assert.IsType<int>(lastPayload[0]);
        Assert.True(lastValue < firstValue);
    }

    [Fact]
    public async Task TestSynchronousHandlerDoesNotRaiseCounterEvents()
    {
        using TestEventListener listener = new();
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.TestObservableEvent.AddObserver(
            _ => { },
            ObservableEventHandlerOptions.RunHandlerSynchronously);

        // A synchronous handler runs inline, so it has already completed when RaiseTestEventAsync returns:
        // any counter event it was going to write would have been written. There is nothing to wait for,
        // and the delay this replaces could only ever have hidden a failure, never caused one to be caught.
        await testEventSource.RaiseTestEventAsync("myValue");

        Assert.Empty(listener.GetEventsForEventName("AsyncHandlerTaskCount"));
    }

    [Theory]
    [InlineData(ObservableEventHandlerOptions.RunHandlerSynchronously, 0)]
    [InlineData(ObservableEventHandlerOptions.RunHandlerAsynchronously, 1)]
    public async Task TestOnlyADetachedHandlerOfAnEndEventIsCounted(ObservableEventHandlerOptions handlerOptions, int expectedIncrementCount)
    {
        using TestEventListener listener = new();
        TaskCompletionSource handlerCalled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Transport transport = new(new ScriptedConnection());
        transport.OnDisconnected.AddObserver(
            e =>
            {
                handlerCalled.SetResult();
                return Task.CompletedTask;
            },
            handlerOptions);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        await transport.DisposeAsync();
        await handlerCalled.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // A handler is counted before it is called. The decrement that follows may not have been written yet.
        Assert.Equal(expectedIncrementCount, listener.GetEventsForEventName("AsyncHandlerTaskCount").Take(1).Count());
    }

    [Fact]
    public async Task TestToStringReturnsDescription()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        await using EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { }, ObservableEventHandlerOptions.RunHandlerSynchronously, "My first handler");
        Assert.Equal("My first handler", observer.ToString());
    }

    [Fact]
    public async Task TestToStringReturnsDefaultDescription()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        await using EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        Assert.StartsWith("EventObserver<TestObservableEventArgs> (id:", observer.ToString());
    }

    // Waits (bounded) for a handler task to reach the Faulted state before a test forces GC to probe
    // for UnobservedTaskException. The library's ExecuteSynchronously fault continuation — the one that
    // observes the exception — runs during the task's transition to Faulted, before any continuation
    // registered later, so once this one runs the exception has already been observed and GC will not
    // raise. A continuation that never touches the task's Exception does not itself observe the
    // exception, so waiting this way neither polls nor defeats the very thing the test checks.
    private static async Task WaitUntilFaultedAsync(Task task, CancellationToken cancellationToken)
    {
        await task.ContinueWith(static _ => { }, TaskContinuationOptions.ExecuteSynchronously)
            .WaitAsync(TestTimeouts.SafetyBound, cancellationToken)
            .ConfigureAwait(false);

        Assert.True(task.IsFaulted, "The handler task did not transition to Faulted within the timeout.");
    }

    private static Task WithinBoundAsync(Task task) => task.WaitAsync(TestTimeouts.SafetyBound, TestToken);

    private static Task<T> WithinBoundAsync<T>(Task<T> task) => task.WaitAsync(TestTimeouts.SafetyBound, TestToken);

    private static async Task<TrackingMemoryOwner> DeliverAsync(ScriptedConnection connection, string json)
    {
        TrackingMemoryOwner owner = new(Encoding.UTF8.GetBytes(json));
        await connection.DeliverAsync(owner, owner.Length);
        return owner;
    }

    // Runs an action as the first count is published, before recording that count.
    private sealed class InterruptingCountListener : System.Diagnostics.Tracing.EventListener
    {
        private readonly object countsLock = new();
        private readonly List<int> counts = [];
        private Action? interruption;

        public InterruptingCountListener(Action interruption)
        {
            this.interruption = interruption;
            this.EnableEvents(WebDriverBiDiEventSource.RaiseEvent, System.Diagnostics.Tracing.EventLevel.Verbose);
        }

        public IReadOnlyList<int> Counts
        {
            get
            {
                lock (this.countsLock)
                {
                    return [.. this.counts];
                }
            }
        }

        protected override void OnEventWritten(System.Diagnostics.Tracing.EventWrittenEventArgs eventData)
        {
            if (eventData.EventName == "AsyncHandlerTaskCount")
            {
                Interlocked.Exchange(ref this.interruption, null)?.Invoke();
                lock (this.countsLock)
                {
                    this.counts.Add((int)eventData.Payload![0]!);
                }
            }
        }
    }
}
