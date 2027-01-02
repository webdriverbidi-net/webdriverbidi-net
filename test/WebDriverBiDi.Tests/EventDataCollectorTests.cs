namespace WebDriverBiDi;

using WebDriverBiDi.TestUtilities;

public class EventDataCollectorTests
{
    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TestCanCaptureEventData()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        await using EventDataCollector<TestObservableEventArgs> collector = testEventSource.TestObservableEvent.AddDataCollector();
        await testEventSource.RaiseTestEventAsync("myValue");
        IReadOnlyList<TestObservableEventArgs> eventArgsList = collector.TakeCollectedEventData();
        Assert.Single(eventArgsList);
        Assert.Equal("myValue", eventArgsList[0].EventValue);
    }

    [Fact]
    [Trait("Rule", "E-30")]
    public async Task TestCanFilterCapturedEventData()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        await using EventDataCollector<TestObservableEventArgs> collector = testEventSource.TestObservableEvent.AddDataCollector((e) => e.EventValue == "myValue1");
        await testEventSource.RaiseTestEventAsync("myValue1");
        await testEventSource.RaiseTestEventAsync("myValue2");
        IReadOnlyList<TestObservableEventArgs> eventArgsList = collector.TakeCollectedEventData();
        Assert.Single(eventArgsList);
        Assert.Equal("myValue1", eventArgsList[0].EventValue);
    }

    [Fact]
    [Trait("Rule", "E-31")]
    public async Task TestCanOnlyCaptureNewEventData()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        await using EventDataCollector<TestObservableEventArgs> collector = testEventSource.TestObservableEvent.AddDataCollector();
        await testEventSource.RaiseTestEventAsync("myValue1");
        await testEventSource.RaiseTestEventAsync("myValue2");
        IReadOnlyList<TestObservableEventArgs> eventArgsList = collector.TakeCollectedEventData();

        Assert.Equal(2, eventArgsList.Count);
        Assert.Equal("myValue1", eventArgsList[0].EventValue);
        Assert.Equal("myValue2", eventArgsList[1].EventValue);

        await testEventSource.RaiseTestEventAsync("myValue3");
        await testEventSource.RaiseTestEventAsync("myValue4");
        eventArgsList = collector.TakeCollectedEventData();

        Assert.Equal(2, eventArgsList.Count);
        Assert.Equal("myValue3", eventArgsList[0].EventValue);
        Assert.Equal("myValue4", eventArgsList[1].EventValue);
    }

    [Fact]
    [Trait("Rule", "E-32")]
    public async Task TestCanReturnZeroEvents()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        await using EventDataCollector<TestObservableEventArgs> collector = testEventSource.TestObservableEvent.AddDataCollector();
        IReadOnlyList<TestObservableEventArgs> eventArgsList = collector.TakeCollectedEventData();
        Assert.Empty(eventArgsList);
    }

    [Fact]
    public async Task TestDisposeAsyncRemovesCollector()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventDataCollector<TestObservableEventArgs> disposingCollector = testEventSource.TestObservableEvent.AddDataCollector();
        EventDataCollector<TestObservableEventArgs> collector = testEventSource.TestObservableEvent.AddDataCollector();
        await testEventSource.RaiseTestEventAsync("myValue1");
        IReadOnlyList<TestObservableEventArgs> eventArgsList = disposingCollector.TakeCollectedEventData();
        Assert.Single(eventArgsList);

        await disposingCollector.DisposeAsync();
        Assert.Equal(1, testEventSource.TestObservableEvent.CurrentObserverCount);

        await testEventSource.RaiseTestEventAsync("myValue2");
        Assert.Equal(2, collector.TakeCollectedEventData().Count);
    }

    [Fact]
    [Trait("Rule", "E-3")]
    public async Task TestDisposeAfterDisposeAsyncDoesNotThrow()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventDataCollector<TestObservableEventArgs> collector = testEventSource.TestObservableEvent.AddDataCollector();
        await collector.DisposeAsync();
        collector.Dispose();
    }

    [Fact]
    [Trait("Rule", "E-3")]
    public async Task TestDoubleDisposeAsyncDoesNotThrow()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventDataCollector<TestObservableEventArgs> collector = testEventSource.TestObservableEvent.AddDataCollector();
        await collector.DisposeAsync();
        await collector.DisposeAsync();
    }

    [Fact]
    public async Task TestDisposeAsyncAfterDisposeDoesNotThrow()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventDataCollector<TestObservableEventArgs> collector = testEventSource.TestObservableEvent.AddDataCollector();
        collector.Dispose();
        await collector.DisposeAsync();
    }

    [Fact]
    public async Task TestGettingCollectedDataAfterDisposeThrows()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventDataCollector<TestObservableEventArgs> collector = testEventSource.TestObservableEvent.AddDataCollector();
        collector.Dispose();
        Assert.ThrowsAny<ObjectDisposedException>(() => collector.TakeCollectedEventData());
    }

    [Fact]
    public async Task TestGettingCollectedDataAfterDisposeAsyncThrows()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventDataCollector<TestObservableEventArgs> collector = testEventSource.TestObservableEvent.AddDataCollector();
        await collector.DisposeAsync();
        Assert.ThrowsAny<ObjectDisposedException>(() => collector.TakeCollectedEventData());
    }

    [Fact]
    public async Task TestToStringReturnsDescription()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        await using EventDataCollector<TestObservableEventArgs> collector = testEventSource.TestObservableEvent.AddDataCollector(description: "My first data collector");
        Assert.Equal("My first data collector", collector.ToString());
    }

    [Fact]
    public async Task TestToStringReturnsDefaultDescription()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        await using EventDataCollector<TestObservableEventArgs> collector = testEventSource.TestObservableEvent.AddDataCollector();
        Assert.StartsWith("EventDataCollector<TestObservableEventArgs> (id:", collector.ToString());
    }

    [Fact]
    [Trait("Rule", "E-30")]
    [Trait("Rule", "E-33")]
    public async Task TestEventsYieldsBufferedItemsInOrder()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        await using EventDataCollector<TestObservableEventArgs> collector = testEventSource.TestObservableEvent.AddDataCollector();
        await testEventSource.RaiseTestEventAsync("value1");
        await testEventSource.RaiseTestEventAsync("value2");
        await testEventSource.RaiseTestEventAsync("value3");
        List<TestObservableEventArgs> received = [];
        await foreach (TestObservableEventArgs args in collector.Events)
        {
            received.Add(args);
            if (received.Count == 3)
            {
                break;
            }
        }

        Assert.Equal(3, received.Count);
        Assert.Equal("value1", received[0].EventValue);
        Assert.Equal("value2", received[1].EventValue);
        Assert.Equal("value3", received[2].EventValue);
    }

    [Fact]
    public async Task TestEventsRespectsFilter()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        await using EventDataCollector<TestObservableEventArgs> collector = testEventSource.TestObservableEvent.AddDataCollector((e) => e.EventValue == "myValue1");
        await testEventSource.RaiseTestEventAsync("myValue1");
        await testEventSource.RaiseTestEventAsync("myValue2");
        List<TestObservableEventArgs> received = [];
        await foreach (TestObservableEventArgs args in collector.Events)
        {
            received.Add(args);
            break;
        }

        Assert.Single(received);
        Assert.Equal("myValue1", received[0].EventValue);
    }

    [Fact]
    [Trait("Rule", "E-33")]
    public async Task TestEventsTerminatesAndDrainsBufferWhenCollectorDisposed()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventDataCollector<TestObservableEventArgs> collector = testEventSource.TestObservableEvent.AddDataCollector();
        await testEventSource.RaiseTestEventAsync("value1");
        await testEventSource.RaiseTestEventAsync("value2");

        // Dispose before iterating — buffered items remain readable but stream ends after draining
        await collector.DisposeAsync();

        List<TestObservableEventArgs> received = [];
        await foreach (TestObservableEventArgs args in collector.Events)
        {
            received.Add(args);
        }

        Assert.Equal(2, received.Count);
        Assert.Equal("value1", received[0].EventValue);
        Assert.Equal("value2", received[1].EventValue);
    }

    [Fact]
    public async Task TestEventsCancellationTokenCancelsIteration()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        await using EventDataCollector<TestObservableEventArgs> collector = testEventSource.TestObservableEvent.AddDataCollector();
        using CancellationTokenSource cts = new();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (TestObservableEventArgs _ in collector.Events.WithCancellation(cts.Token))
            {
            }
        });
    }

    [Fact]
    [Trait("Rule", "E-31")]
    public async Task TestEventsAndTakeCollectedEventDataShareBuffer()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        await using EventDataCollector<TestObservableEventArgs> collector = testEventSource.TestObservableEvent.AddDataCollector();
        await testEventSource.RaiseTestEventAsync("value1");
        await testEventSource.RaiseTestEventAsync("value2");

        // Consume the first item via Events
        List<TestObservableEventArgs> fromEvents = [];
        await foreach (TestObservableEventArgs args in collector.Events)
        {
            fromEvents.Add(args);
            break;
        }

        // TakeCollectedEventData only sees the remaining item
        IReadOnlyList<TestObservableEventArgs> fromDrain = collector.TakeCollectedEventData();

        Assert.Single(fromEvents);
        Assert.Single(fromDrain);
        Assert.Equal("value1", fromEvents[0].EventValue);
        Assert.Equal("value2", fromDrain[0].EventValue);
    }

    [Fact]
    [Trait("Rule", "E-6")]
    [Trait("Rule", "E-34")]
    public async Task TestCollectorAddedAfterAHandlerCollectsBeforeThatHandlerRuns()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventDataCollector<TestObservableEventArgs>? collector = null;
        List<string> collectedWhenHandlerRan = [];
        testEventSource.TestObservableEvent.AddObserver(e =>
        {
            foreach (TestObservableEventArgs args in collector!.TakeCollectedEventData())
            {
                collectedWhenHandlerRan.Add(args.EventValue);
            }
        });
        await using EventDataCollector<TestObservableEventArgs> addedCollector = testEventSource.TestObservableEvent.AddDataCollector();
        collector = addedCollector;

        await testEventSource.RaiseTestEventAsync("myValue");

        Assert.Equal(["myValue"], collectedWhenHandlerRan);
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
        Assert.Equal("good", Assert.Single(collector.TakeCollectedEventData()).EventValue);
        Assert.True(isHandlerCalled);
    }

    [Fact]
    [Trait("Rule", "E-38")]
    public async Task TestTheFailureOfASubscriberIsReportedAsThatOfItsCollector()
    {
        ReportRecorder reports = new();
        TestWebDriverBiDiEventSource source = new();
        source.SetObserverErrorReporter(reports.ReportAsync);
        source.TestObservableEvent.ToObservable().Subscribe(new DelegateObserver<TestObservableEventArgs>(
            onNext: _ => throw new InvalidOperationException("next failure"),
            onError: _ => throw new InvalidOperationException("terminal failure")));

        await source.RaiseTestEventAsync("value");

        EventObserverErrorInfo errorInfo = await WithinBoundAsync(reports.First);
        Assert.Equal("terminal failure", errorInfo.Exception.Message);
        Assert.StartsWith("EventDataCollector<TestObservableEventArgs>", errorInfo.ObserverDescription);
    }

    private static Task WithinBoundAsync(Task task) => task.WaitAsync(TestTimeouts.SafetyBound, TestToken);

    private static Task<T> WithinBoundAsync<T>(Task<T> task) => task.WaitAsync(TestTimeouts.SafetyBound, TestToken);
}
