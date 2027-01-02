namespace WebDriverBiDi;

using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Time.Testing;
using WebDriverBiDi.Protocol;
using WebDriverBiDi.TestUtilities;

[Collection("EventSourceTests")]
public class EventObserverTests
{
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
    [Trait("Rule", "E-24")]
    public async Task TestStopCapturingTasksLeavesAWaitTheTasksThatSatisfyIt()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource<EventObserverErrorInfo> reported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ObservableEventSource<TestEventArgs> eventSource = new("test.event");
        eventSource.SetObserverErrorReporter(errorInfo =>
        {
            reported.TrySetResult(errorInfo);
            return Task.CompletedTask;
        });
        int invocationCount = 0;
        EventObserver<TestEventArgs> observer = eventSource.Event.AddObserver(
            _ => Interlocked.Increment(ref invocationCount) == 1 ? Task.CompletedTask : Task.FromException(new InvalidOperationException("second failure")),
            ObservableEventHandlerOptions.RunHandlerAsynchronously);
        observer.StartCapturingTasks();
        Task<Task[]> waitTask = observer.WaitForCapturedTasksAsync(1, TestTimeouts.SafetyBound, cancellationToken);

        // The first event satisfies the wait, whether or not the wait has yet resumed when the capture is stopped.
        await eventSource.NotifyObserversAsync(new TestEventArgs());
        await eventSource.NotifyObserversAsync(new TestEventArgs());
        observer.StopCapturingTasks();

        Assert.Same(Task.CompletedTask, Assert.Single(await waitTask));

        // The other task reached no caller, so its failure is reported.
        EventObserverErrorInfo errorInfo = await reported.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        Assert.Equal("second failure", errorInfo.Exception.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Rule", "E-21")]
    public async Task TestInvocationIsNotCapturedByASessionStartedWhileItRuns(bool isEarlierSessionActive)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TaskCompletionSource handlerEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseHandler = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ObservableEventSource<TestEventArgs> eventSource = new("test.event");
        EventObserver<TestEventArgs> observer = eventSource.Event.AddObserver(async _ =>
        {
            handlerEntered.TrySetResult();
            await releaseHandler.Task;
        });
        if (isEarlierSessionActive)
        {
            observer.StartCapturingTasks();
        }

        Task notifyTask = eventSource.NotifyObserversAsync(new TestEventArgs());
        await handlerEntered.Task.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);
        observer.StopCapturingTasks();
        observer.StartCapturingTasks();
        releaseHandler.TrySetResult();
        await notifyTask.WaitAsync(TestTimeouts.SafetyBound, cancellationToken);

        Assert.Empty(observer.GetCapturedTasks());
    }

    [Theory]
    [InlineData(ObservableEventHandlerOptions.RunHandlerSynchronously)]
    [InlineData(ObservableEventHandlerOptions.RunHandlerAsynchronously)]
    [Trait("Rule", "E-21")]
    public async Task TestInvocationIsNotCapturedByASessionItsHandlerStarts(ObservableEventHandlerOptions handlerOptions)
    {
        ObservableEventSource<TestEventArgs> eventSource = new("test.event");
        EventObserver<TestEventArgs>? observer = null;
        observer = eventSource.Event.AddObserver(
            _ =>
            {
                // Before the handler returns its task, unlike a session started while that task runs.
                if (!observer!.IsCapturing)
                {
                    observer.StartCapturingTasks();
                }

                return Task.CompletedTask;
            },
            handlerOptions);

        await eventSource.NotifyObserversAsync(new TestEventArgs());
        Assert.True(observer.IsCapturing);
        Assert.Empty(observer.GetCapturedTasks());

        await eventSource.NotifyObserversAsync(new TestEventArgs());
        _ = Assert.Single(observer.GetCapturedTasks());
    }

    [Fact]
    public async Task TestFailureOfTaskCapturedInASuppressedFlowIsReported()
    {
        TaskCompletionSource<EventObserverErrorInfo> reported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ObservableEventSource<TestEventArgs> eventSource = new("test.event");
        eventSource.SetObserverErrorReporter(errorInfo =>
        {
            reported.TrySetResult(errorInfo);
            return Task.CompletedTask;
        });
        EventObserver<TestEventArgs> observer = eventSource.Event.AddObserver(
            _ => Task.FromException(new InvalidOperationException("handler failure")),
            ObservableEventHandlerOptions.RunHandlerAsynchronously);
        observer.StartCapturingTasks();

        // There is no context to restore when the task is handed back.
        Task notifyTask;
        using (ExecutionContext.SuppressFlow())
        {
            notifyTask = eventSource.NotifyObserversAsync(new TestEventArgs());
        }

        await notifyTask;
        observer.StopCapturingTasks();

        EventObserverErrorInfo errorInfo = await reported.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Equal("handler failure", errorInfo.Exception.Message);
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
    public async Task TestIsCapturingReturnsFalseWhenNotCapturing()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        Assert.False(observer.IsCapturing);
    }

    [Fact]
    public async Task TestIsCapturingReturnsTrueWhenCapturing()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.StartCapturingTasks();
        Assert.True(observer.IsCapturing);
        observer.StopCapturingTasks();
    }

    [Fact]
    [Trait("Rule", "E-23")]
    public async Task TestStartCapturingWithActiveCaptureThrows()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.StartCapturingTasks();
        Assert.Contains("already has an active capture session", Assert.ThrowsAny<WebDriverBiDiException>(() => observer.StartCapturingTasks()).Message);
        observer.StopCapturingTasks();
    }

    [Fact]
    public async Task TestStopCapturingWithoutStartCapturingIsNoOp()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.StopCapturingTasks();
        Assert.False(observer.IsCapturing);
    }

    [Fact]
    public async Task TestCallingStopCapturingRepeatedlyDoesNotThrow()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.StartCapturingTasks();
        observer.StopCapturingTasks();
        observer.StopCapturingTasks();
    }

    [Fact]
    public async Task TestWaitForCapturedTasksAsyncCountZeroThrows()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.StartCapturingTasks();
        Assert.Contains("must be greater than 0", (await Assert.ThrowsAnyAsync<ArgumentException>(async () => await observer.WaitForCapturedTasksAsync(0, TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken))).Message);
        observer.StopCapturingTasks();
    }

    [Fact]
    public async Task TestWaitForCapturedTasksAsyncWithoutStartCapturingThrows()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        Assert.Contains("No capture session is active", (await Assert.ThrowsAnyAsync<InvalidOperationException>(async () => await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken))).Message);
    }

    [Fact]
    [Trait("Rule", "E-25")]
    public async Task TestWaitForCapturedTasksAsync()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");
        await testEventSource.RaiseTestEventAsync("myValue2");
        Task[] tasks = await observer.WaitForCapturedTasksAsync(2, TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);
        Assert.Equal(2, tasks.Length);
        observer.StopCapturingTasks();
    }

    [Fact]
    public async Task TestWaitForCapturedTasksAsyncWithLargeCountReturnsTasksCapturedBeforeTimeout()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue");

        Task[] tasks = await observer.WaitForCapturedTasksAsync(uint.MaxValue, TimeSpan.Zero, TestContext.Current.CancellationToken);

        _ = Assert.Single(tasks);
    }

    [Fact]
    [Trait("Rule", "E-25")]
    public async Task TestWaitForCapturedTasksAsyncCanTimeout()
    {
        TimeSpan timeout = TimeSpan.FromSeconds(1);
        FakeTimeProvider fakeTimeProvider = new();
        TestWebDriverBiDiEventSource testEventSource = new(fakeTimeProvider);
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");

        // WaitForCapturedTasksAsync is now suspended at WaitToReadAsync with 1 of 2 tasks
        // collected and its CTS timer registered with fakeTimeProvider.
        Task<Task[]> waitTask = observer.WaitForCapturedTasksAsync(2, timeout, TestContext.Current.CancellationToken);
        fakeTimeProvider.Advance(timeout + TimeSpan.FromMilliseconds(1));
        Task[] tasks = await waitTask;

        _ = Assert.Single(tasks);
        Assert.True(observer.IsCapturing);
        observer.StopCapturingTasks();
    }

    [Fact]
    [Trait("Rule", "E-28")]
    public async Task TestWaitForCapturedTasksAsyncCanBeCancelled()
    {
        CancellationTokenSource cancellationTokenSource = new();
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");
        Task waitTask = observer.WaitForCapturedTasksAsync(2, Timeout.InfiniteTimeSpan, cancellationTokenSource.Token);
        cancellationTokenSource.Cancel();
        Assert.Contains("Wait cancelled waiting for captured event handler tasks", (await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await waitTask)).Message);
        Assert.True(observer.IsCapturing);
        observer.StopCapturingTasks();
    }

    [Fact]
    public async Task TestWaitThatWasNeverAbleToReadDoesNotKeepTheCaptureOpen()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.StartCapturingTasks();
        using CancellationTokenSource canceledTokenSource = new();
        canceledTokenSource.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await observer.WaitForCapturedTasksAsync(1, Timeout.InfiniteTimeSpan, canceledTokenSource.Token));

        await testEventSource.RaiseTestEventAsync("myValue");
        Task[] tasks = await observer.WaitForCapturedTasksAsync(1, TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // The wait that was fulfilled is the only one left, so it ends the capture.
        _ = Assert.Single(tasks);
        Assert.False(observer.IsCapturing);
    }

    [Fact]
    public async Task TestGetCapturedTasksWithWithoutStartCaptureReturnsEmptyArray()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        Task[] tasks = observer.GetCapturedTasks();
        Assert.Empty(tasks);
    }

    [Fact]
    [Trait("Rule", "E-29")]
    public async Task TestGetCapturedTasksWithActiveCaptureAndNoTasksReturnsEmptyArray()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.StartCapturingTasks();
        Task[] tasks = observer.GetCapturedTasks();
        Assert.Empty(tasks);
        observer.StopCapturingTasks();
    }

    [Fact]
    public async Task TestGetCapturedTasksWithActiveCaptureReturnsPendingTasks()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");
        await testEventSource.RaiseTestEventAsync("myValue2");
        Task[] tasks = observer.GetCapturedTasks();
        Assert.Equal(2, tasks.Length);
        observer.StopCapturingTasks();
    }

    [Fact]
    public async Task TestGetCapturedTasksCanBeCalledRepeatedlyDuringACapture()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");
        _ = Assert.Single(observer.GetCapturedTasks());

        await testEventSource.RaiseTestEventAsync("myValue2");
        await testEventSource.RaiseTestEventAsync("myValue3");

        // Run on another thread, so that a first call that never released the capture buffer fails this test
        // instead of blocking it.
        Task[] tasks = await Task.Run(observer.GetCapturedTasks, TestContext.Current.CancellationToken).WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Equal(2, tasks.Length);
        observer.StopCapturingTasks();
    }

    [Fact]
    public async Task TestWaitForCapturedTasksCompleteAsync()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");
        await testEventSource.RaiseTestEventAsync("myValue2");
        bool fulfilled = await observer.WaitForCapturedTasksCompleteAsync(2, TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);
        Assert.True(fulfilled);
        observer.StopCapturingTasks();
    }

    [Fact]
    public async Task TestWaitForCapturedTasksCompleteAsyncWithAsyncHandlersThatCompleteBeforeTimeout()
    {
        TaskCompletionSource bothStartedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int startedCount = 0;
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            async e =>
            {
                if (Interlocked.Increment(ref startedCount) == 2)
                {
                    bothStartedTaskCompletionSource.TrySetResult();
                }

                await Task.Yield();
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);

        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");
        await testEventSource.RaiseTestEventAsync("myValue2");

        // Ensure both handlers have started so that whenAllTask is not yet complete
        // when WaitForCapturedTasksCompleteAsync enters the IsCompleted check, exercising
        // the Task.Delay / Task.WhenAny branch with whenAllTask completing first.
        await bothStartedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        bool fulfilled = await observer.WaitForCapturedTasksCompleteAsync(2, TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.True(fulfilled);
        Assert.False(observer.IsCapturing);
    }

    [Fact]
    public async Task TestWaitForCapturedTasksCompleteAsyncCanTimeout()
    {
        TimeSpan timeout = TimeSpan.FromSeconds(1);
        FakeTimeProvider fakeTimeProvider = new();
        TestWebDriverBiDiEventSource testEventSource = new(fakeTimeProvider);
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");

        Task<bool> waitTask = observer.WaitForCapturedTasksCompleteAsync(2, timeout, TestContext.Current.CancellationToken);
        fakeTimeProvider.Advance(timeout + TimeSpan.FromMilliseconds(1));
        bool fulfilled = await waitTask;

        Assert.False(fulfilled);
        Assert.True(observer.IsCapturing);
        observer.StopCapturingTasks();
    }

    [Fact]
    [Trait("Rule", "E-24")]
    [Trait("Rule", "E-27")]
    public async Task TestFaultOfTaskTakenByCompleteWaitThatTimesOutIsReported()
    {
        // The capture phase took one failed handler task before it timed out. The caller receives only false, so the
        // task is not the caller's, and its fault must reach the observer-error pipeline rather than no one.
        TimeSpan timeout = TimeSpan.FromSeconds(1);
        FakeTimeProvider fakeTimeProvider = new();
        TestWebDriverBiDiEventSource testEventSource = new(fakeTimeProvider);
        TaskCompletionSource<EventObserverErrorInfo> reported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        testEventSource.SetObserverErrorReporter(errorInfo =>
        {
            reported.TrySetResult(errorInfo);
            return Task.CompletedTask;
        });
        InvalidOperationException fault = new("Simulated handler failure");
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            e => Task.FromException(fault),
            ObservableEventHandlerOptions.RunHandlerAsynchronously);
        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");

        Task<bool> waitTask = observer.WaitForCapturedTasksCompleteAsync(2, timeout, TestContext.Current.CancellationToken);
        fakeTimeProvider.Advance(timeout + TimeSpan.FromMilliseconds(1));

        Assert.False(await waitTask);
        EventObserverErrorInfo errorInfo = await reported.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Same(fault, errorInfo.Exception);
        Assert.Equal(observer.Id, errorInfo.ObserverId);
        Assert.True(errorInfo.IsAsynchronousHandler);
        Assert.True(observer.IsCapturing);
        observer.StopCapturingTasks();
    }

    [Fact]
    [Trait("Rule", "E-24")]
    [Trait("Rule", "E-28")]
    public async Task TestFaultOfTaskTakenByWaitThatIsCancelledIsReported()
    {
        // A cancelled wait returns no tasks, so a failed handler task it had already taken from the buffer must be
        // reported rather than dropped.
        using CancellationTokenSource cancellationTokenSource = new();
        TestWebDriverBiDiEventSource testEventSource = new();
        TaskCompletionSource<EventObserverErrorInfo> reported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        testEventSource.SetObserverErrorReporter(errorInfo =>
        {
            reported.TrySetResult(errorInfo);
            return Task.CompletedTask;
        });
        InvalidOperationException fault = new("Simulated handler failure");
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            e => Task.FromException(fault),
            ObservableEventHandlerOptions.RunHandlerAsynchronously);
        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");

        // The wait takes the buffered task synchronously, before it first yields, so the task is in hand when the
        // token is cancelled.
        Task<Task[]> waitTask = observer.WaitForCapturedTasksAsync(2, Timeout.InfiniteTimeSpan, cancellationTokenSource.Token);
        cancellationTokenSource.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await waitTask);
        EventObserverErrorInfo errorInfo = await reported.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Same(fault, errorInfo.Exception);
        observer.StopCapturingTasks();
    }

    [Fact]
    [Trait("Rule", "E-24")]
    [Trait("Rule", "E-28")]
    public async Task TestFaultOfTaskTakenByWaitThatIsEndedByDisposalIsReported()
    {
        // Disposal ends a waiting wait with ObjectDisposedException and no tasks, so a failed handler task it had
        // already taken from the buffer must be reported rather than dropped.
        TestWebDriverBiDiEventSource testEventSource = new();
        TaskCompletionSource<EventObserverErrorInfo> reported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        testEventSource.SetObserverErrorReporter(errorInfo =>
        {
            reported.TrySetResult(errorInfo);
            return Task.CompletedTask;
        });
        InvalidOperationException fault = new("Simulated handler failure");
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            e => Task.FromException(fault),
            ObservableEventHandlerOptions.RunHandlerAsynchronously);
        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");

        Task<Task[]> waitTask = observer.WaitForCapturedTasksAsync(2, Timeout.InfiniteTimeSpan, TestContext.Current.CancellationToken);
        observer.Dispose();

        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await waitTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));
        EventObserverErrorInfo errorInfo = await reported.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Same(fault, errorInfo.Exception);
    }

    [Fact]
    [Trait("Rule", "E-24")]
    public async Task TestFaultOfTaskLeftInBufferByStopCapturingTasksIsReported()
    {
        // Stopping the session discards what is still buffered; those tasks were never handed to a caller.
        TestWebDriverBiDiEventSource testEventSource = new();
        TaskCompletionSource<EventObserverErrorInfo> reported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        testEventSource.SetObserverErrorReporter(errorInfo =>
        {
            reported.TrySetResult(errorInfo);
            return Task.CompletedTask;
        });
        InvalidOperationException fault = new("Simulated handler failure");
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            e => Task.FromException(fault),
            ObservableEventHandlerOptions.RunHandlerAsynchronously);
        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");

        observer.StopCapturingTasks();

        EventObserverErrorInfo errorInfo = await reported.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Same(fault, errorInfo.Exception);
        Assert.Empty(observer.GetCapturedTasks());
    }

    [Fact]
    [Trait("Rule", "E-24")]
    public async Task TestFaultOfTaskLeftInBufferByDisposalIsReported()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        TaskCompletionSource<EventObserverErrorInfo> reported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        testEventSource.SetObserverErrorReporter(errorInfo =>
        {
            reported.TrySetResult(errorInfo);
            return Task.CompletedTask;
        });
        InvalidOperationException fault = new("Simulated handler failure");
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            e => Task.FromException(fault),
            ObservableEventHandlerOptions.RunHandlerAsynchronously);
        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");

        observer.Dispose();

        EventObserverErrorInfo errorInfo = await reported.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Same(fault, errorInfo.Exception);
    }

    [Fact]
    public async Task TestFaultOfHandlerStillRunningWhenCompleteWaitTimesOutIsReported()
    {
        // The full batch was captured, but the completion phase timed out while the handler was still running. The
        // caller receives only false, so the handler's later fault must be reported rather than discarded.
        TimeSpan timeout = TimeSpan.FromSeconds(1);
        FakeTimeProvider fakeTimeProvider = new();
        TestWebDriverBiDiEventSource testEventSource = new(fakeTimeProvider);
        TaskCompletionSource<EventObserverErrorInfo> reported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        testEventSource.SetObserverErrorReporter(errorInfo =>
        {
            reported.TrySetResult(errorInfo);
            return Task.CompletedTask;
        });
        TaskCompletionSource handlerResult = new(TaskCreationOptions.RunContinuationsAsynchronously);
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            e => handlerResult.Task,
            ObservableEventHandlerOptions.RunHandlerAsynchronously);
        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");

        Task<bool> waitTask = observer.WaitForCapturedTasksCompleteAsync(1, timeout, TestContext.Current.CancellationToken);
        fakeTimeProvider.Advance(timeout + TimeSpan.FromMilliseconds(1));
        Assert.False(await waitTask);

        InvalidOperationException fault = new("Simulated late handler failure");
        handlerResult.SetException(fault);

        EventObserverErrorInfo errorInfo = await reported.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Same(fault, errorInfo.Exception);
    }

    [Fact]
    [Trait("Rule", "E-27")]
    public async Task TestFaultOfHandlerStillRunningWhenTimeExpiredDuringCaptureIsReported()
    {
        // The clock advances past the timeout between the two times the wait reads it, so no time is left for the
        // handler once its task has been captured.
        TimeSpan timeout = TimeSpan.FromSeconds(1);
        FakeTimeProvider fakeTimeProvider = new()
        {
            AutoAdvanceAmount = timeout + TimeSpan.FromMilliseconds(1)
        };
        TestWebDriverBiDiEventSource testEventSource = new(fakeTimeProvider);
        TaskCompletionSource<EventObserverErrorInfo> reported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        testEventSource.SetObserverErrorReporter(errorInfo =>
        {
            reported.TrySetResult(errorInfo);
            return Task.CompletedTask;
        });
        TaskCompletionSource handlerResult = new(TaskCreationOptions.RunContinuationsAsynchronously);
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            e => handlerResult.Task,
            ObservableEventHandlerOptions.RunHandlerAsynchronously);
        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");

        Assert.False(await observer.WaitForCapturedTasksCompleteAsync(1, timeout, TestContext.Current.CancellationToken));

        InvalidOperationException fault = new("Simulated late handler failure");
        handlerResult.SetException(fault);

        EventObserverErrorInfo errorInfo = await reported.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Same(fault, errorInfo.Exception);
    }

    [Fact]
    public async Task TestFaultOfHandlerStillRunningWhenCompleteWaitIsCancelledIsReported()
    {
        using CancellationTokenSource cancellationTokenSource = new();
        TestWebDriverBiDiEventSource testEventSource = new();
        TaskCompletionSource<EventObserverErrorInfo> reported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        testEventSource.SetObserverErrorReporter(errorInfo =>
        {
            reported.TrySetResult(errorInfo);
            return Task.CompletedTask;
        });
        TaskCompletionSource handlerResult = new(TaskCreationOptions.RunContinuationsAsynchronously);
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            e => handlerResult.Task,
            ObservableEventHandlerOptions.RunHandlerAsynchronously);
        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");

        // The capture phase completes synchronously with the buffered task, so the wait is in its completion phase
        // when the token is cancelled.
        Task<bool> waitTask = observer.WaitForCapturedTasksCompleteAsync(1, Timeout.InfiniteTimeSpan, cancellationTokenSource.Token);
        cancellationTokenSource.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await waitTask);

        InvalidOperationException fault = new("Simulated late handler failure");
        handlerResult.SetException(fault);

        EventObserverErrorInfo errorInfo = await reported.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Same(fault, errorInfo.Exception);
    }

    [Fact]
    public async Task TestFaultOfHandlerAwaitedByFulfilledCompleteWaitIsNotReported()
    {
        // A fulfilled wait hands its tasks to the caller by awaiting them; the fault surfaces through the wait, and
        // is not reported to the observer-error pipeline as well.
        TestWebDriverBiDiEventSource testEventSource = new();
        int reportCount = 0;
        testEventSource.SetObserverErrorReporter(errorInfo =>
        {
            Interlocked.Increment(ref reportCount);
            return Task.CompletedTask;
        });
        InvalidOperationException fault = new("Simulated handler failure");
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            e => Task.FromException(fault),
            ObservableEventHandlerOptions.RunHandlerAsynchronously);
        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");

        InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(async () => await observer.WaitForCapturedTasksCompleteAsync(1, Timeout.InfiniteTimeSpan, TestContext.Current.CancellationToken));

        // The task was already faulted when it was captured, so every continuation of it has run.
        Assert.Same(fault, thrown);
        Assert.Equal(0, reportCount);
    }

    [Fact]
    public async Task TestFaultOfTaskReturnedByWaitThatTimesOutIsNotReported()
    {
        // A wait that times out returns the tasks it took, so they are the caller's, and their faults are not
        // reported to the observer-error pipeline as well.
        TimeSpan timeout = TimeSpan.FromSeconds(1);
        FakeTimeProvider fakeTimeProvider = new();
        TestWebDriverBiDiEventSource testEventSource = new(fakeTimeProvider);
        int reportCount = 0;
        testEventSource.SetObserverErrorReporter(errorInfo =>
        {
            Interlocked.Increment(ref reportCount);
            return Task.CompletedTask;
        });
        InvalidOperationException fault = new("Simulated handler failure");
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            e => Task.FromException(fault),
            ObservableEventHandlerOptions.RunHandlerAsynchronously);
        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");

        Task<Task[]> waitTask = observer.WaitForCapturedTasksAsync(2, timeout, TestContext.Current.CancellationToken);
        fakeTimeProvider.Advance(timeout + TimeSpan.FromMilliseconds(1));
        Task[] tasks = await waitTask;

        // The task is already faulted and its continuation ran when it was captured, so the count is settled.
        Task returned = Assert.Single(tasks);
        Assert.Same(fault, (await Assert.ThrowsAsync<InvalidOperationException>(async () => await returned)));
        Assert.Equal(0, reportCount);
        observer.StopCapturingTasks();
    }

    [Fact]
    public async Task TestWaitForCapturedTasksCompleteAsyncCanBeCancelledWaitingForTaskCapture()
    {
        CancellationTokenSource cancellationTokenSource = new();
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");
        Task waitTask = observer.WaitForCapturedTasksCompleteAsync(2, Timeout.InfiniteTimeSpan, cancellationTokenSource.Token);
        cancellationTokenSource.Cancel();
        Assert.Contains("Wait cancelled waiting for captured event handler tasks", (await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await waitTask)).Message);
        Assert.True(observer.IsCapturing);
        observer.StopCapturingTasks();
    }

    [Fact]
    public async Task TestWaitForCapturedTasksCompleteAsyncCanBeCancelledWaitingForTaskCompletion()
    {
        TaskCompletionSource bothStartedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int startedCount = 0;
        CancellationTokenSource cancellationTokenSource = new();

        // The handler bodies stay pending (on a cancellable delay) so the completion wait is genuinely
        // waiting when it is cancelled. Their tasks are stored so the test can drain them at the end
        // instead of leaving them running past the test — a leaked handler's completion decrements the
        // process-global async-handler counter and leaks an AsyncHandlerTaskCount event into a later
        // test in this serialized collection.
        using CancellationTokenSource handlerCancellationTokenSource = new();
        List<Task> handlerTasks = [];
        object handlerTasksLock = new();

        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            e =>
            {
                Task body = HandlerBodyAsync();
                lock (handlerTasksLock)
                {
                    handlerTasks.Add(body);
                }

                return body;

                async Task HandlerBodyAsync()
                {
                    if (Interlocked.Increment(ref startedCount) == 2)
                    {
                        bothStartedTaskCompletionSource.TrySetResult();
                    }

                    await Task.Delay(Timeout.InfiniteTimeSpan, handlerCancellationTokenSource.Token);
                }
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);

        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");
        await testEventSource.RaiseTestEventAsync("myValue2");

        // Ensure both handlers have started before cancelling.
        await bothStartedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Task waitTask = observer.WaitForCapturedTasksCompleteAsync(2, Timeout.InfiniteTimeSpan, cancellationTokenSource.Token);
        cancellationTokenSource.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await waitTask);

        // WaitForAsync auto-closes the channel once count tasks are collected, so
        // IsCapturing is false by the time the task-completion wait is cancelled.
        Assert.False(observer.IsCapturing);

        await DrainHandlerTasksAsync(handlerCancellationTokenSource, handlerTasks, handlerTasksLock);
    }

    [Fact]
    public async Task TestWaitForCapturedTasksCompleteAsyncReturnsFalseWhenNoRemainingTimeAfterCapture()
    {
        TimeSpan timeout = TimeSpan.FromSeconds(1);
        FakeTimeProvider fakeTimeProvider = new();
        TestWebDriverBiDiEventSource testEventSource = new(fakeTimeProvider);
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });

        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");

        // WaitForCapturedTasksAsync is now suspended waiting for a second task that never arrives.
        // Advancing the fake clock fires its CTS, causing it to time out and return the 1 task it
        // collected. tasksToWait.Length (1) != count (2), so WaitForCapturedTasksCompleteAsync
        // returns false via the final line without entering the remainingTime branch.
        Task<bool> waitTask = observer.WaitForCapturedTasksCompleteAsync(2, timeout, TestContext.Current.CancellationToken);
        fakeTimeProvider.Advance(timeout + TimeSpan.FromMilliseconds(1));
        bool fulfilled = await waitTask;

        Assert.False(fulfilled);
        observer.StopCapturingTasks();
    }

    [Fact]
    public async Task TestWaitForCapturedTasksCompleteAsyncReturnsFalseWhenExecutionTimesOut()
    {
        TaskCompletionSource bothStartedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int startedCount = 0;

        // The handler bodies stay pending (on a cancellable delay) so the completion wait times out while
        // they are still running. Their tasks are stored so the test can drain them at the end rather than
        // leaving them running past the test and leaking an AsyncHandlerTaskCount decrement into a later
        // test in this serialized collection.
        using CancellationTokenSource handlerCancellationTokenSource = new();
        List<Task> handlerTasks = [];
        object handlerTasksLock = new();

        // Virtual time: the handlers never finish by design, so the completion phase can only end by
        // timing out. Driving that on the system clock spends the timeout in real seconds for no added
        // confidence, and the fake-clock pattern is already used elsewhere in this file.
        TimeSpan timeout = TimeSpan.FromSeconds(1);
        TestTimeProvider timeProvider = new();
        TestWebDriverBiDiEventSource testEventSource = new(timeProvider);
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            e =>
            {
                Task body = HandlerBodyAsync();
                lock (handlerTasksLock)
                {
                    handlerTasks.Add(body);
                }

                return body;

                async Task HandlerBodyAsync()
                {
                    if (Interlocked.Increment(ref startedCount) == 2)
                    {
                        bothStartedTaskCompletionSource.TrySetResult();
                    }

                    await Task.Delay(Timeout.InfiniteTimeSpan, handlerCancellationTokenSource.Token);
                }
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);

        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");
        await testEventSource.RaiseTestEventAsync("myValue2");

        // Ensure both handlers have started before waiting, so capture completes
        // immediately and the remaining timeout is spent waiting for slow execution.
        await bothStartedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Task<bool> waitTask = observer.WaitForCapturedTasksCompleteAsync(2, timeout, TestContext.Current.CancellationToken);
        await timeProvider.AdvanceUntilCompletedAsync(waitTask, timeout + TimeSpan.FromMilliseconds(1), TestContext.Current.CancellationToken);
        bool fulfilled = await waitTask;
        Assert.False(fulfilled);

        // Capture session is auto-closed once count tasks are collected.
        Assert.False(observer.IsCapturing);

        await DrainHandlerTasksAsync(handlerCancellationTokenSource, handlerTasks, handlerTasksLock);
    }

    [Fact]
    [Trait("Rule", "E-27")]
    public async Task TestWaitForCapturedTasksCompleteAsyncExecutionTimeoutHonorsCustomTimeProvider()
    {
        // The completion phase's delay must be created against the observer's
        // TimeProvider, like the capture phase, so both phases of the wait are
        // controllable with virtual time. Against a wall-clock delay this test
        // would hang until the test framework's timeout, because advancing the
        // fake provider would never elapse the completion wait.
        TimeSpan timeout = TimeSpan.FromSeconds(1);
        FakeTimeProvider fakeTimeProvider = new();
        TaskCompletionSource bothStartedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int startedCount = 0;

        // The handler bodies stay pending (on a cancellable delay) so the completion wait times out while
        // they are still running. Their tasks are stored so the test can drain them at the end rather than
        // leaving them running past the test and leaking an AsyncHandlerTaskCount decrement into a later
        // test in this serialized collection.
        using CancellationTokenSource handlerCancellationTokenSource = new();
        List<Task> handlerTasks = [];
        object handlerTasksLock = new();
        TestWebDriverBiDiEventSource testEventSource = new(fakeTimeProvider);
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            e =>
            {
                Task body = HandlerBodyAsync();
                lock (handlerTasksLock)
                {
                    handlerTasks.Add(body);
                }

                return body;

                async Task HandlerBodyAsync()
                {
                    if (Interlocked.Increment(ref startedCount) == 2)
                    {
                        bothStartedTaskCompletionSource.TrySetResult();
                    }

                    await Task.Delay(Timeout.InfiniteTimeSpan, handlerCancellationTokenSource.Token);
                }
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);

        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");
        await testEventSource.RaiseTestEventAsync("myValue2");

        // Ensure both handlers have started before waiting, so capture completes
        // immediately and the remaining timeout is spent waiting for slow execution.
        await bothStartedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // With both tasks already buffered, the wait proceeds synchronously through the
        // capture phase and creates the completion-phase delay against the fake provider
        // before yielding, so advancing the provider afterward deterministically elapses it.
        Task<bool> waitTask = observer.WaitForCapturedTasksCompleteAsync(2, timeout, TestContext.Current.CancellationToken);
        fakeTimeProvider.Advance(timeout + TimeSpan.FromMilliseconds(1));
        bool fulfilled = await waitTask;
        Assert.False(fulfilled);

        // Capture session is auto-closed once count tasks are collected.
        Assert.False(observer.IsCapturing);

        await DrainHandlerTasksAsync(handlerCancellationTokenSource, handlerTasks, handlerTasksLock);
    }

    [Fact]
    public async Task TestRacedDrainReportsAlreadyFaultedCapturedTask()
    {
        // An async-mode handler task that is already faulted when the handler returns is
        // captured like any other and is never rethrown to the producer. When a fulfilled
        // wait's auto-close drains such a task from the buffer, the reporting continuation
        // the drain attaches is the single surfacing of that failure, through the
        // observer-error pipeline.
        List<EventObserverErrorInfo> reportedErrors = [];
        TaskCompletionSource errorReported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.SetObserverErrorReporter(errorInfo =>
        {
            lock (reportedErrors)
            {
                reportedErrors.Add(errorInfo);
            }

            errorReported.TrySetResult();
            return Task.CompletedTask;
        });

        int invocationCount = 0;
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            e =>
            {
                if (Interlocked.Increment(ref invocationCount) == 2)
                {
                    return Task.FromException(new WebDriverBiDiException("synchronously faulted handler"));
                }

                return Task.CompletedTask;
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);

        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("first");

        // The second event's handler task is already faulted when it returns, but the producer
        // does not await an asynchronously-run handler, so the raise itself completes normally.
        await testEventSource.RaiseTestEventAsync("second");

        // Both tasks are buffered; the wait consumes the first and auto-closes, draining
        // the faulted second task as a surplus task.
        Task[] capturedTasks = await observer.WaitForCapturedTasksAsync(1, TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        _ = Assert.Single(capturedTasks);

        // The drain is the only route by which the surplus task's fault can surface, so it is
        // reported exactly once, attributed to the observer that produced it.
        await errorReported.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        lock (reportedErrors)
        {
            EventObserverErrorInfo reportedError = Assert.Single(reportedErrors);
            Assert.Equal(observer.Id, reportedError.ObserverId);
            Assert.Equal("synchronously faulted handler", reportedError.Exception.Message);
        }

        observer.Dispose();
    }

    [Theory]
    [InlineData("success,fault,cancel,fault", 1, new[] { 2, 3 })]
    [InlineData("cancel,fault", 0, new[] { 1 })]
    [InlineData("success,cancel,cancel", 1, new[] { 2 })]
    [InlineData("success,fault", 1, new int[0])]
    [Trait("Rule", "E-27")]
    public async Task TestWaitForCapturedTasksCompleteAsyncReportsFailuresItDoesNotThrow(string outcomes, int thrownIndex, int[] reportedIndexes)
    {
        Exception?[] failures = [.. outcomes.Split(',').Select((outcome, index) => outcome switch
        {
            "fault" => new WebDriverBiDiException($"fault {index}"),
            "cancel" => new OperationCanceledException($"cancel {index}"),
            _ => (Exception?)null,
        })];
        ConcurrentQueue<EventObserverErrorInfo> reportedErrors = [];
        TaskCompletionSource allReported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.SetObserverErrorReporter(errorInfo =>
        {
            reportedErrors.Enqueue(errorInfo);
            if (reportedErrors.Count == reportedIndexes.Length)
            {
                allReported.TrySetResult();
            }

            return Task.CompletedTask;
        });

        int invocationCount = -1;
        using EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            async e =>
            {
                Exception? failure = failures[Interlocked.Increment(ref invocationCount)];
                await Task.CompletedTask;
                if (failure is not null)
                {
                    throw failure;
                }
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);
        observer.StartCapturingTasks();
        for (int i = 0; i < failures.Length; i++)
        {
            await testEventSource.RaiseTestEventAsync($"event {i}");
        }

        Exception thrown = await Assert.ThrowsAnyAsync<Exception>(async () => await observer.WaitForCapturedTasksCompleteAsync((uint)failures.Length, TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));

        Assert.Same(failures[thrownIndex], thrown);
        if (reportedIndexes.Length > 0)
        {
            await allReported.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        }

        Assert.Equal(reportedIndexes.Select(index => failures[index]), reportedErrors.Select(errorInfo => errorInfo.Exception));
        Assert.All(reportedErrors, errorInfo => Assert.Equal(observer.Id, errorInfo.ObserverId));
    }

    [Theory]
    [InlineData("fault,fault", "fault 0", new[] { "fault 1" })]
    [InlineData("cancel,cancel", "cancel 0", new[] { "cancel 1" })]
    [InlineData("cancel,fault,fault", "cancel 0", new[] { "fault 1", "fault 2" })]
    [InlineData("fault,cancel,success,fault", "fault 0", new[] { "cancel 1", "fault 3" })]
    [Trait("Rule", "E-27")]
    public async Task TestWaitForCapturedTasksCompleteAsyncThrowsFirstFailureInArrivalOrderWhenHandlersFinishInReverse(string outcomes, string expectedThrown, string[] expectedReported)
    {
        // The handlers finish while the wait is in progress, the last to arrive first, so the first to fail is not the
        // one the method throws. Each cancellation has a token of its own, to tell them apart.
        string[] outcomeNames = outcomes.Split(',');
        TaskCompletionSource[] handlers = [.. outcomeNames.Select(_ => new TaskCompletionSource())];
        CancellationTokenSource[] cancellationTokenSources = [.. outcomeNames.Select(_ => new CancellationTokenSource())];
        string Describe(Exception exception) => exception is OperationCanceledException canceled
            ? $"cancel {Array.FindIndex(cancellationTokenSources, source => source.Token == canceled.CancellationToken)}"
            : exception.Message;

        ConcurrentQueue<string> reportedErrors = [];
        TaskCompletionSource allReported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.SetObserverErrorReporter(errorInfo =>
        {
            reportedErrors.Enqueue(Describe(errorInfo.Exception));
            if (reportedErrors.Count == expectedReported.Length)
            {
                allReported.TrySetResult();
            }

            return Task.CompletedTask;
        });

        int invocationCount = -1;
        using EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            _ => handlers[Interlocked.Increment(ref invocationCount)].Task,
            ObservableEventHandlerOptions.RunHandlerAsynchronously);
        observer.StartCapturingTasks();
        for (int i = 0; i < handlers.Length; i++)
        {
            await testEventSource.RaiseTestEventAsync($"event {i}");
        }

        Task<bool> waitTask = observer.WaitForCapturedTasksCompleteAsync((uint)handlers.Length, TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        for (int i = handlers.Length - 1; i >= 0; i--)
        {
            switch (outcomeNames[i])
            {
                case "fault":
                    handlers[i].SetException(new WebDriverBiDiException($"fault {i}"));
                    break;
                case "cancel":
                    handlers[i].SetCanceled(cancellationTokenSources[i].Token);
                    break;
                default:
                    handlers[i].SetResult();
                    break;
            }
        }

        Exception thrown = await Assert.ThrowsAnyAsync<Exception>(async () => await waitTask);
        await allReported.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Equal(expectedThrown, Describe(thrown));
        Assert.Equal(expectedReported, reportedErrors);
    }

    [Fact]
    public async Task TestWaitForCapturedTasksAsyncWithZeroTimeoutReturnsTasksAlreadyCaptured()
    {
        // A zero timeout means "take whatever is already here", as it does for every other timeout in
        // the library. The wait used to create an already-canceled token and hand it to the semaphore
        // and the channel, so it could never return a task it was already holding.
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });

        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");
        await testEventSource.RaiseTestEventAsync("myValue2");

        Task[] tasks = await observer.WaitForCapturedTasksAsync(2, TimeSpan.Zero, TestContext.Current.CancellationToken);

        Assert.Equal(2, tasks.Length);
        Assert.All(tasks, task => Assert.True(task.IsCompletedSuccessfully));

        // The wait was fulfilled, so the capture session ends as it does for any other fulfilled wait.
        Assert.False(observer.IsCapturing);
    }

    [Fact]
    public async Task TestWaitForCapturedTasksAsyncWithZeroTimeoutReturnsFewerTasksThanRequested()
    {
        // Fewer buffered than asked for is the timed-out shape of the result: what is there is
        // returned, and the session stays open for a later call.
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });

        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");

        Task[] tasks = await observer.WaitForCapturedTasksAsync(3, TimeSpan.Zero, TestContext.Current.CancellationToken);

        // The single element is a Task, so its value is discarded explicitly: taking it as a value
        // would leave a Task unawaited, and asserting on the length instead trips xUnit2013.
        _ = Assert.Single(tasks);
        Assert.True(observer.IsCapturing);
        observer.StopCapturingTasks();
    }

    [Fact]
    public async Task TestWaitForCapturedTasksAsyncWithZeroTimeoutReturnsNothingWhenNothingIsCaptured()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });

        observer.StartCapturingTasks();

        Task[] tasks = await observer.WaitForCapturedTasksAsync(1, TimeSpan.Zero, TestContext.Current.CancellationToken);

        Assert.Empty(tasks);
        Assert.True(observer.IsCapturing);
        observer.StopCapturingTasks();
    }

    [Fact]
    public async Task TestWaitForCapturedTasksAsyncWithZeroTimeoutStillHonorsACanceledToken()
    {
        // The fast path must not swallow the caller's cancellation: a token canceled before the call
        // is an instruction not to do the work, not a zero-length budget.
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });

        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");

        using CancellationTokenSource cancellationTokenSource = new();
        cancellationTokenSource.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await observer.WaitForCapturedTasksAsync(1, TimeSpan.Zero, cancellationTokenSource.Token));
        observer.StopCapturingTasks();
    }

    [Fact]
    public async Task TestWaitForCapturedTasksCompleteAsyncWithZeroTimeoutReportsCompletedHandlers()
    {
        // Both phases behave the same way at zero: the capture phase takes what is buffered, and the
        // completion phase reports what is already true rather than spending a budget it does not have.
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });

        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");
        await testEventSource.RaiseTestEventAsync("myValue2");

        bool fulfilled = await observer.WaitForCapturedTasksCompleteAsync(2, TimeSpan.Zero, TestContext.Current.CancellationToken);

        Assert.True(fulfilled);
        Assert.False(observer.IsCapturing);
    }

    [Fact]
    public async Task TestWaitForCapturedTasksCompleteAsyncReportsCompletedHandlersEvenWhenTimeExpiredDuringCapture()
    {
        // The budget is spent by the time the capture phase returns, but the handlers ran
        // synchronously and are already complete, so there is nothing left to wait for. Answering
        // false here would report a failure that did not happen, and the caller could not check for
        // itself: the capture session has been ended and its tasks consumed by this call.
        TimeSpan timeout = TimeSpan.FromSeconds(1);

        // AutoAdvanceAmount advances the fake clock on every GetTimestamp() call.
        // The first call captures startTimestamp; the second (inside GetElapsedTime) reads
        // a value that is already timeout + 1 ms ahead, so remainingTime is guaranteed negative
        // without touching WaitForCapturedTasksAsync's own CancellationTokenSource.
        FakeTimeProvider fakeTimeProvider = new()
        {
            AutoAdvanceAmount = timeout + TimeSpan.FromMilliseconds(1)
        };
        TestWebDriverBiDiEventSource testEventSource = new(fakeTimeProvider);
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });

        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");
        await testEventSource.RaiseTestEventAsync("myValue2");

        bool fulfilled = await observer.WaitForCapturedTasksCompleteAsync(2, timeout, TestContext.Current.CancellationToken);

        Assert.True(fulfilled);
        Assert.False(observer.IsCapturing);
    }

    [Fact]
    public async Task TestWaitForCapturedTasksCompleteAsyncReturnsFalseWhenTimeExpiredWithHandlersStillRunning()
    {
        // The same spent budget, but with handlers that have not finished: the completion phase has
        // no time left to wait for them, so the wait was genuinely not fulfilled.
        TimeSpan timeout = TimeSpan.FromSeconds(1);
        FakeTimeProvider fakeTimeProvider = new()
        {
            AutoAdvanceAmount = timeout + TimeSpan.FromMilliseconds(1)
        };
        TaskCompletionSource bothStartedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource bothFinishedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource gateTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int startedCount = 0;
        int finishedCount = 0;
        TestWebDriverBiDiEventSource testEventSource = new(fakeTimeProvider);
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            async e =>
            {
                if (Interlocked.Increment(ref startedCount) == 2)
                {
                    bothStartedTaskCompletionSource.TrySetResult();
                }

                await gateTaskCompletionSource.Task.ConfigureAwait(false);
                if (Interlocked.Increment(ref finishedCount) == 2)
                {
                    bothFinishedTaskCompletionSource.TrySetResult();
                }
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);

        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");
        await testEventSource.RaiseTestEventAsync("myValue2");

        // Both handlers are parked on the gate, so the captured tasks are incomplete when the wait
        // consults the budget.
        await bothStartedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        bool fulfilled = await observer.WaitForCapturedTasksCompleteAsync(2, timeout, TestContext.Current.CancellationToken);

        Assert.False(fulfilled);
        Assert.False(observer.IsCapturing);

        // Let the handlers finish, so the in-flight counter is settled before the next test in this
        // serialized collection runs.
        gateTaskCompletionSource.SetResult();
        await bothFinishedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestWaitForCapturedTasksCompleteAsyncCancelsDelayWhenHandlersCompleteBeforeTimeout()
    {
        // Handlers are blocked on a gate until both have started, ensuring whenAllTask is not
        // yet complete when WaitForCapturedTasksCompleteAsync reaches the IsCompleted check.
        // Releasing the gate lets them finish while the timeout delay is still pending, so
        // whenAllTask wins WhenAny — exercising the else branch that cancels the delay.
        TaskCompletionSource bothStartedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource gateTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int startedCount = 0;
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            async e =>
            {
                if (Interlocked.Increment(ref startedCount) == 2)
                {
                    bothStartedTaskCompletionSource.TrySetResult();
                }

                await gateTaskCompletionSource.Task.ConfigureAwait(false);
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);

        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");
        await testEventSource.RaiseTestEventAsync("myValue2");

        // Wait until both handlers are running so whenAllTask.IsCompleted is false.
        await bothStartedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Task<bool> waitTask = observer.WaitForCapturedTasksCompleteAsync(2, TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // Release the gate after WaitForCapturedTasksCompleteAsync is inside WhenAny, letting
        // whenAllTask win the race and take the else branch to cancel the delay task.
        gateTaskCompletionSource.TrySetResult();

        bool fulfilled = await waitTask;
        Assert.True(fulfilled);
        Assert.False(observer.IsCapturing);
    }

    [Fact]
    public async Task TestWaitForCapturedTasksCompleteAsyncWithInfiniteTimeoutReturnsTrueWhenHandlersAlreadyComplete()
    {
        // An infinite timeout must not be treated as an exhausted completion budget: with
        // synchronous handlers the captured tasks are already complete, so the method must
        // report success rather than computing a negative remaining time.
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");
        await testEventSource.RaiseTestEventAsync("myValue2");

        bool fulfilled = await observer.WaitForCapturedTasksCompleteAsync(2, Timeout.InfiniteTimeSpan, TestContext.Current.CancellationToken);

        Assert.True(fulfilled);
        Assert.False(observer.IsCapturing);
    }

    [Fact]
    public async Task TestWaitForCapturedTasksCompleteAsyncWithInfiniteTimeoutWaitsForHandlersToComplete()
    {
        // Handlers are blocked on a gate so that the completion phase actually has to wait.
        // With an infinite timeout, the completion race uses an infinite delay, and the
        // handlers finishing must win that race and yield a true result.
        TaskCompletionSource bothStartedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource gateTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int startedCount = 0;
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            async e =>
            {
                if (Interlocked.Increment(ref startedCount) == 2)
                {
                    bothStartedTaskCompletionSource.TrySetResult();
                }

                await gateTaskCompletionSource.Task.ConfigureAwait(false);
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);

        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");
        await testEventSource.RaiseTestEventAsync("myValue2");
        await bothStartedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Task<bool> waitTask = observer.WaitForCapturedTasksCompleteAsync(2, Timeout.InfiniteTimeSpan, TestContext.Current.CancellationToken);
        Assert.False(waitTask.IsCompleted);

        gateTaskCompletionSource.TrySetResult();

        bool fulfilled = await waitTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.True(fulfilled);
        Assert.False(observer.IsCapturing);
    }

    [Fact]
    public async Task TestWaitForCapturedTasksCompleteAsyncWithInfiniteTimeoutCanBeCancelledWaitingForTaskCompletion()
    {
        // With an infinite timeout the completion phase can only end through handler
        // completion or cancellation; verify cancellation still unblocks the wait.
        TaskCompletionSource bothStartedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int startedCount = 0;
        CancellationTokenSource cancellationTokenSource = new();

        // The handler bodies stay pending (on a cancellable delay) so the completion wait is genuinely
        // waiting when it is cancelled. Their tasks are stored so the test can drain them at the end
        // instead of leaving them running past the test — a leaked handler's completion decrements the
        // process-global async-handler counter and leaks an AsyncHandlerTaskCount event into a later
        // test in this serialized collection.
        using CancellationTokenSource handlerCancellationTokenSource = new();
        List<Task> handlerTasks = [];
        object handlerTasksLock = new();

        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            e =>
            {
                Task body = HandlerBodyAsync();
                lock (handlerTasksLock)
                {
                    handlerTasks.Add(body);
                }

                return body;

                async Task HandlerBodyAsync()
                {
                    if (Interlocked.Increment(ref startedCount) == 2)
                    {
                        bothStartedTaskCompletionSource.TrySetResult();
                    }

                    await Task.Delay(Timeout.InfiniteTimeSpan, handlerCancellationTokenSource.Token);
                }
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);

        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");
        await testEventSource.RaiseTestEventAsync("myValue2");
        await bothStartedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Task<bool> waitTask = observer.WaitForCapturedTasksCompleteAsync(2, Timeout.InfiniteTimeSpan, cancellationTokenSource.Token);
        cancellationTokenSource.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await waitTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));
        Assert.False(observer.IsCapturing);

        await DrainHandlerTasksAsync(handlerCancellationTokenSource, handlerTasks, handlerTasksLock);
    }

    [Fact]
    public async Task TestWaitForCapturedTasksAsyncWithTimeoutExceedingMaximumThrows()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.StartCapturingTasks();
        ArgumentOutOfRangeException exception = await Assert.ThrowsAnyAsync<ArgumentOutOfRangeException>(async () => await observer.WaitForCapturedTasksAsync(1, TimeSpan.MaxValue, TestContext.Current.CancellationToken));
        Assert.Equal("timeout", exception.ParamName);
        Assert.Contains("no greater than", exception.Message);
        Assert.True(observer.IsCapturing);
        observer.StopCapturingTasks();
    }

    [Fact]
    public async Task TestWaitForCapturedTasksAsyncWithNegativeTimeoutThrows()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.StartCapturingTasks();
        ArgumentOutOfRangeException exception = await Assert.ThrowsAnyAsync<ArgumentOutOfRangeException>(async () => await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(-1), TestContext.Current.CancellationToken));
        Assert.Equal("timeout", exception.ParamName);
        Assert.True(observer.IsCapturing);
        observer.StopCapturingTasks();
    }

    [Fact]
    public async Task TestWaitForCapturedTasksCompleteAsyncWithTimeoutExceedingMaximumThrows()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.StartCapturingTasks();
        ArgumentOutOfRangeException exception = await Assert.ThrowsAnyAsync<ArgumentOutOfRangeException>(async () => await observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.MaxValue, TestContext.Current.CancellationToken));
        Assert.Equal("timeout", exception.ParamName);
        Assert.True(observer.IsCapturing);
        observer.StopCapturingTasks();
    }

    [Fact]
    public async Task TestWaitForCapturedTasksAsyncPropagatesHandlerException()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            (e) => Task.FromException(new InvalidOperationException("capture failure")),
            ObservableEventHandlerOptions.RunHandlerAsynchronously);

        observer.StartCapturingTasks();

        // The raise itself completes normally: the fault of an asynchronously-run handler's
        // task belongs to whoever takes ownership of the captured task, not to the producer.
        await testEventSource.RaiseTestEventAsync("myValue");

        Assert.Equal("capture failure", (await Assert.ThrowsAnyAsync<InvalidOperationException>(async () => await observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken))).Message);
        observer.StopCapturingTasks();
    }

    [Fact]
    public async Task TestDisposeWithActiveCaptureDoesNotThrow()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.StartCapturingTasks();
        Assert.True(observer.IsCapturing);
        observer.Dispose();
        Assert.Equal(0, testEventSource.TestObservableEvent.CurrentObserverCount);
    }

    [Fact]
    public async Task TestDisposeAsyncWithActiveCaptureDoesNotThrow()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.StartCapturingTasks();
        Assert.True(observer.IsCapturing);
        await observer.DisposeAsync();
        Assert.Equal(0, testEventSource.TestObservableEvent.CurrentObserverCount);
    }

    [Fact]
    public async Task TestCapturingTasksFromSynchronousHandler()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            (e) => { },
            ObservableEventHandlerOptions.RunHandlerSynchronously);
        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue");
        Task[] tasks = observer.GetCapturedTasks();
        _ = Assert.Single(tasks);
        Assert.True(tasks[0].IsCompletedSuccessfully);
        observer.StopCapturingTasks();
    }

    [Fact]
    public async Task TestCapturingTasksFromAsynchronousHandler()
    {
        bool handlerCompleted = false;
        TaskCompletionSource handlerGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            async (e) =>
            {
                taskCompletionSource.TrySetResult();
                await handlerGate.Task;
                handlerCompleted = true;
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);
        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue");
        await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Task[] tasks = observer.GetCapturedTasks();
        _ = Assert.Single(tasks);
        Assert.False(tasks[0].IsCompleted);
        handlerGate.SetResult();
        await tasks[0];
        Assert.True(handlerCompleted);
        observer.StopCapturingTasks();
    }

    [Fact]
    public async Task TestAsynchronousHandlerExceptionCanBeCaptured()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            async e =>
            {
                await Task.Yield();
                throw new InvalidOperationException("async capture failure");
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);

        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue");

        Task capturedTask = Assert.Single(observer.GetCapturedTasks());
        await WaitUntilFaultedAsync(capturedTask, TestContext.Current.CancellationToken);

        AggregateException? aggregateException = capturedTask.Exception;
        Assert.NotNull(aggregateException);
        InvalidOperationException innerException = Assert.IsType<InvalidOperationException>(aggregateException.InnerException);
        Assert.Equal("async capture failure", innerException.Message);

        observer.StopCapturingTasks();
    }

    [Fact]
    [Trait("Rule", "E-18")]
    public async Task TestCapturedAsynchronousHandlerFaultDoesNotCauseUnobservedTaskException()
    {
        // Capture hands a handler task's fault to the caller, but a caller that never reads it must not leave
        // the fault for the finalizer to report: the observer observes the fault itself when the task
        // completes. Reading the task's exception would observe it too, which is why this test is separate
        // from the one that checks what was captured. The scenario runs in a separate method so that nothing
        // in this test roots the task, and the collection is asserted before the monitor, because a task that
        // was never collected could not have raised the event whatever the observer did.
        using UnobservedTaskExceptionMonitor monitor = new("captured async handler failure");

        WeakReference<Task> weakCapturedTask = await CaptureFaultedHandlerTaskAsync();

        Assert.True(await UnobservedTaskExceptionMonitor.CollectAsync(weakCapturedTask), "The captured handler task was not collected, so the check below would prove nothing.");
        Assert.False(monitor.Raised, monitor.Exception?.ToString());

        [MethodImpl(MethodImplOptions.NoInlining)]
        static async Task<WeakReference<Task>> CaptureFaultedHandlerTaskAsync()
        {
            TestWebDriverBiDiEventSource testEventSource = new();
            EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
                async e =>
                {
                    await Task.Yield();
                    throw new InvalidOperationException("captured async handler failure");
                },
                ObservableEventHandlerOptions.RunHandlerAsynchronously);

            observer.StartCapturingTasks();
            await testEventSource.RaiseTestEventAsync("myValue");

            Task capturedTask = Assert.Single(observer.GetCapturedTasks());
            await WaitUntilFaultedAsync(capturedTask, TestContext.Current.CancellationToken);
            observer.StopCapturingTasks();
            return new WeakReference<Task>(capturedTask);
        }
    }

    [Fact]
    [Trait("Rule", "E-26")]
    public async Task TestConcurrentWaitForForCapturedTasksAsyncCallsGetUniqueBatches()
    {
        // Two concurrent callers each asking for 3 tasks should receive unique,
        // non-interleaved batches — one gets tasks 1-3, the other gets tasks 4-6.
        //
        // Determinism guarantee: waitingReaderCount++ executes synchronously under
        // captureLock before the first await in WaitForCapturedTasksAsync. Starting
        // both waiters before raising any events guarantees waitingReaderCount == 2
        // when the first task is written to the channel.
        TestWebDriverBiDiEventSource testEventSource = new();

        // Local function typed as Task so the Func<T,Task> overload is chosen rather than
        // Action<T>. An Action<T> wrapper always returns Task.CompletedTask (a singleton), which
        // would collapse all tasks in the HashSet to a count of 1. Task.FromResult(Guid.NewGuid())
        // creates a distinct Task<Guid> object on every invocation.
        static Task DistinctTaskHandler(TestObservableEventArgs _) => Task.FromResult(Guid.NewGuid());

        await using EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(DistinctTaskHandler);
        observer.StartCapturingTasks();

        Task<Task[]> waiter1 = observer.WaitForCapturedTasksAsync(3, TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Task<Task[]> waiter2 = observer.WaitForCapturedTasksAsync(3, TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        for (int i = 0; i < 6; i++)
        {
            await testEventSource.RaiseTestEventAsync($"value{i}");
        }

        Task[][] results = await Task.WhenAll(waiter1, waiter2);
        Task[] batch1 = results[0];
        Task[] batch2 = results[1];

        Assert.Equal(3, batch1.Length);
        Assert.Equal(3, batch2.Length);

        // Every task should appear exactly once across both batches.
        HashSet<Task> allTasks = [.. batch1, .. batch2];
        Assert.Equal(6, allTasks.Count);

        // The last fulfilled wait ends the session, even though the other had only just finished.
        Assert.False(observer.IsCapturing);
    }

    [Fact]
    public async Task TestWaitForCapturedTasksAsyncUnblocksOnStopCapturing()
    {
        // WaitForAsync blocked waiting for 3 tasks should return early (with however
        // many arrived so far) when StopCapturing is called from another thread.
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(_ => { });
        observer.StartCapturingTasks();

        // Raise only 1 event, then start a waiter that needs 3.
        await testEventSource.RaiseTestEventAsync("value1");
        Task<Task[]> waitTask = observer.WaitForCapturedTasksAsync(3, Timeout.InfiniteTimeSpan, TestContext.Current.CancellationToken);

        // Only stopping the capture session can end the wait, which has no timeout.
        observer.StopCapturingTasks();

        Task[] tasks = await waitTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        _ = Assert.Single(tasks);
    }

    [Fact]
    public async Task TestWaitForAsyncAutoCloseWithStopCapturingAfterCountReached()
    {
        // StopCapturingTasks is called after WaitForCapturedTasksAsync has already collected its count and
        // auto-closed the capture session. Both tasks are buffered before the wait begins, so the wait
        // completes synchronously, before StopCapturingTasks runs; there is no race, and the auto-close's
        // check that the channel is still the one it started with is true here. Stopping a session the wait
        // has already closed must be harmless.
        TestWebDriverBiDiEventSource testEventSource = new();
        static Task DistinctTaskHandler(TestObservableEventArgs _) => Task.FromResult(Guid.NewGuid());
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(DistinctTaskHandler);
        observer.StartCapturingTasks();

        for (int i = 0; i < 2; i++)
        {
            await testEventSource.RaiseTestEventAsync($"value{i}");
        }

        // WaitForAsync(2) will collect both tasks and then try to auto-close.
        // StopCapturing() races with that auto-close from the calling thread.
        Task<Task[]> waitTask = observer.WaitForCapturedTasksAsync(2, TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.True(waitTask.IsCompleted, "The wait should have completed synchronously from the buffered tasks.");
        Assert.False(observer.IsCapturing);
        observer.StopCapturingTasks();

        Task[] tasks = await waitTask;

        Assert.Equal(2, tasks.Length);
        Assert.False(observer.IsCapturing);
    }

    [Fact]
    public async Task TestFaultedTaskCapturedAfterWaitForCapturedTasksAsyncDoesNotCauseUnobservedTaskException()
    {
        // A task that races into the channel buffer after WaitForAsync has collected its Nth task (but before
        // TryComplete closes the writer) is never returned to any caller, so nothing outside the observer will
        // ever read its fault. It must still not be left for the finalizer to report. Two continuations observe
        // it: the one attached when the handler was notified, and the reporting continuation the drain attaches.
        // Either one alone is enough to keep the fault from going unobserved, so this test fails only when both
        // are missing; that the drain actually reports the fault is covered by
        // TestRacedDrainReportsAlreadyFaultedCapturedTask and by
        // BiDiDriverTests.TestRacedCapturedTaskFaultIsReportedViaEventHandlerError.
        //
        // The scenario runs in a separate method so that nothing in this test roots the raced task, and the
        // collection is asserted before the monitor, because a task that was never collected could not have
        // raised the event whatever the drain did.
        using UnobservedTaskExceptionMonitor monitor = new("raced task fault after drain");

        WeakReference<Task> weakRacedTask = await FaultRacedTaskAfterDrainAsync();

        Assert.True(await UnobservedTaskExceptionMonitor.CollectAsync(weakRacedTask), "The raced handler task was not collected, so the check below would prove nothing.");
        Assert.False(monitor.Raised, monitor.Exception?.ToString());

        [MethodImpl(MethodImplOptions.NoInlining)]
        static async Task<WeakReference<Task>> FaultRacedTaskAfterDrainAsync()
        {
            TestWebDriverBiDiEventSource testEventSource = new();

            TaskCompletionSource handlerStartedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
            TaskCompletionSource allowFaultTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
            TaskCompletionSource handlerFaultedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

            Task? racedTask = null;
            async Task RacedHandlerAsync(TestObservableEventArgs e)
            {
                if (e.EventValue == "raced")
                {
                    handlerStartedTaskCompletionSource.TrySetResult();
                    try
                    {
                        await allowFaultTaskCompletionSource.Task;
                        throw new InvalidOperationException("raced task fault after drain");
                    }
                    finally
                    {
                        handlerFaultedTaskCompletionSource.TrySetResult();
                    }
                }
            }

            // The observer handler is a synchronous wrapper so the scenario can keep a reference to the raced
            // handler's task and wait for its faulted state instead of racing a fixed delay.
            EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
                e =>
                {
                    Task handlerTask = RacedHandlerAsync(e);
                    if (e.EventValue == "raced")
                    {
                        racedTask = handlerTask;
                    }

                    return handlerTask;
                },
                ObservableEventHandlerOptions.RunHandlerAsynchronously);

            observer.StartCapturingTasks();

            // Raise the event that WaitForAsync(1) will collect.
            await testEventSource.RaiseTestEventAsync("collected");

            // Raise the raced event — its task will be in-flight when the channel closes.
            await testEventSource.RaiseTestEventAsync("raced");
            await handlerStartedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

            // WaitForAsync collects 1 task, auto-closes the channel, and drains the raced task.
            Task[] tasks = await observer.WaitForCapturedTasksAsync(1, TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
            _ = Assert.Single(tasks);

            // Let the raced handler fault and wait for the finally block to run.
            allowFaultTaskCompletionSource.TrySetResult();
            await handlerFaultedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

            // handlerFaultedTaskCompletionSource fires from the finally block, which runs
            // before the async state machine calls SetException to transition the task to
            // Faulted. Wait (bounded) for that transition, which also runs the drain's
            // ExecuteSynchronously fault continuation, rather than betting a fixed delay is long enough.
            await WaitUntilFaultedAsync(racedTask!, TestContext.Current.CancellationToken);
            return new WeakReference<Task>(racedTask!);
        }
    }

    [Fact]
    public async Task TestWaitForCapturedTasksAsyncAlreadyFaultedRacedTaskDoesNotCauseUnobservedTaskException()
    {
        // If the raced task is already faulted by the time the drain runs, the direct
        // observation path in the drain's reporting continuation is taken.
        // Verify that path also prevents UnobservedTaskException.
        //
        // The scenario runs in a separate method so that nothing in this test roots the raced task, and the
        // collection is asserted before the monitor, because a task that was never collected could not have
        // raised the event whatever the drain did.
        using UnobservedTaskExceptionMonitor monitor = new("already faulted raced task");

        WeakReference<Task> weakRacedTask = await DrainAlreadyFaultedRacedTaskAsync();

        Assert.True(await UnobservedTaskExceptionMonitor.CollectAsync(weakRacedTask), "The raced handler task was not collected, so the check below would prove nothing.");
        Assert.False(monitor.Raised, monitor.Exception?.ToString());

        [MethodImpl(MethodImplOptions.NoInlining)]
        static async Task<WeakReference<Task>> DrainAlreadyFaultedRacedTaskAsync()
        {
            TestWebDriverBiDiEventSource testEventSource = new();

            // The observer handler keeps a reference to the raced handler's task, so the scenario can hand a weak
            // reference to it back to the test.
            Task? racedTask = null;
            EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
                e =>
                {
                    if (e.EventValue != "raced")
                    {
                        return Task.CompletedTask;
                    }

                    racedTask = Task.FromException(new InvalidOperationException("already faulted raced task"));
                    return racedTask;
                },
                ObservableEventHandlerOptions.RunHandlerAsynchronously);

            observer.StartCapturingTasks();

            // Raise both events so both tasks land in the buffer before WaitForAsync reads.
            await testEventSource.RaiseTestEventAsync("collected");

            // The raced handler returns an already-faulted task, which the raise does not rethrow.
            await testEventSource.RaiseTestEventAsync("raced");

            // WaitForAsync collects 1 task, auto-closes, and drains the already-faulted raced task.
            Task[] tasks = await observer.WaitForCapturedTasksAsync(1, TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
            _ = Assert.Single(tasks);
            Assert.NotNull(racedTask);
            return new WeakReference<Task>(racedTask);
        }
    }

    [Fact]
    public async Task TestWaitForCapturedTasksCompleteTimeoutWithLateFaultDoesNotCauseUnobservedTaskException()
    {
        // When the completion phase times out, WaitForCapturedTasksCompleteAsync abandons
        // the Task.WhenAll wrapper it built over the captured tasks. The wrapper holds its
        // own aggregate of any handler faults, so it must be observed before abandonment;
        // otherwise a handler faulting after the timeout raises UnobservedTaskException.
        //
        // The scenario runs in a separate method so that nothing in this test roots the handler task, and the
        // collection is asserted before the monitor. The wrapper is reachable only through the handler task's
        // continuations, so once the handler task has been collected the wrapper has been too.
        using UnobservedTaskExceptionMonitor monitor = new("late fault after completion timeout");

        WeakReference<Task> weakFaultingTask = await FaultHandlerAfterCompletionTimeoutAsync();

        Assert.True(await UnobservedTaskExceptionMonitor.CollectAsync(weakFaultingTask), "The handler task was not collected, so the check below would prove nothing.");
        Assert.False(monitor.Raised, monitor.Exception?.ToString());

        [MethodImpl(MethodImplOptions.NoInlining)]
        static async Task<WeakReference<Task>> FaultHandlerAfterCompletionTimeoutAsync()
        {
            TaskCompletionSource allowFaultTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
            TaskCompletionSource handlerFaultedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

            // Virtual time, for the same reason as the execution-timeout test above: the handler is held
            // open deliberately, so the completion phase can only end by timing out.
            TimeSpan timeout = TimeSpan.FromSeconds(1);
            TestTimeProvider timeProvider = new();
            TestWebDriverBiDiEventSource testEventSource = new(timeProvider);
            Task? faultingTask = null;
            async Task FaultingHandlerAsync(TestObservableEventArgs _)
            {
                try
                {
                    await allowFaultTaskCompletionSource.Task;
                }
                finally
                {
                    handlerFaultedTaskCompletionSource.TrySetResult();
                }

                throw new InvalidOperationException("late fault after completion timeout");
            }

            // The observer handler is a synchronous wrapper so the scenario can keep a reference to the
            // handler's task and later poll its faulted state instead of racing a fixed delay.
            EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
                e => faultingTask = FaultingHandlerAsync(e),
                ObservableEventHandlerOptions.RunHandlerAsynchronously);

            observer.StartCapturingTasks();
            await testEventSource.RaiseTestEventAsync("myValue");

            // The event is captured but the handler is still blocked, so the completion phase
            // times out and the method returns false, abandoning the WhenAll wrapper.
            Task<bool> completionTask = observer.WaitForCapturedTasksCompleteAsync(1, timeout, TestContext.Current.CancellationToken);
            await timeProvider.AdvanceUntilCompletedAsync(completionTask, timeout + TimeSpan.FromMilliseconds(1), TestContext.Current.CancellationToken);
            bool completed = await completionTask;
            Assert.False(completed);

            // Let the handler fault after the wait has been abandoned.
            allowFaultTaskCompletionSource.TrySetResult();
            await handlerFaultedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

            // handlerFaultedTaskCompletionSource fires from the finally block, which runs
            // before the async state machine calls SetException to transition the task to
            // Faulted. Wait (bounded) for that transition, which also runs the wrapper's
            // ExecuteSynchronously fault continuation, rather than betting a fixed delay is long enough.
            await WaitUntilFaultedAsync(faultingTask!, TestContext.Current.CancellationToken);
            return new WeakReference<Task>(faultingTask!);
        }
    }

    [Fact]
    public async Task TestWaitForCapturedTasksAsyncDoesNotRemovePendingTasksWhenConcurrentWaiterIsActive()
    {
        // When two WaitForAsync callers are both active (waitingReaderCount == 2),
        // the first to finish must NOT drain the channel — those tasks belong to the
        // second waiter.
        //
        // Determinism guarantee: waitingReaderCount++ executes synchronously under
        // captureLock before the first await in WaitForCapturedTasksAsync. Starting
        // both waiters before raising any events guarantees waitingReaderCount == 2
        // when the first task is written to the channel.
        TestWebDriverBiDiEventSource testEventSource = new();
        static Task DistinctTaskHandler(TestObservableEventArgs _) => Task.FromResult(Guid.NewGuid());

        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(DistinctTaskHandler);
        observer.StartCapturingTasks();

        Task<Task[]> waiter1 = observer.WaitForCapturedTasksAsync(2, TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Task<Task[]> waiter2 = observer.WaitForCapturedTasksAsync(2, TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        for (int i = 0; i < 4; i++)
        {
            await testEventSource.RaiseTestEventAsync($"value{i}");
        }

        Task[][] results = await Task.WhenAll(waiter1, waiter2);

        Assert.Equal(2, results[0].Length);
        Assert.Equal(2, results[1].Length);
        HashSet<Task> all = [.. results[0], .. results[1]];
        Assert.Equal(4, all.Count);
        Assert.False(observer.IsCapturing);
    }

    [Fact]
    public async Task TestWaitCanceledBeforeItReadsLeavesTheCapturedTasks()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(_ => { });
        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("first");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await observer.WaitForCapturedTasksAsync(1, TestTimeouts.SafetyBound, new CancellationToken(true)));

        _ = Assert.Single(observer.GetCapturedTasks());
        observer.StopCapturingTasks();
    }

    [Fact]
    [Trait("Rule", "E-25")]
    public async Task TestFulfilledWaitLeavesTheCaptureOpenForAnotherWait()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(_ => { });
        observer.StartCapturingTasks();
        Task<Task[]> firstWait = observer.WaitForCapturedTasksAsync(1, TestTimeouts.SafetyBound, cancellationToken);
        Task<Task[]> secondWait = observer.WaitForCapturedTasksAsync(1, TestTimeouts.SafetyBound, cancellationToken);

        await testEventSource.RaiseTestEventAsync("first");
        _ = Assert.Single(await firstWait);
        Assert.True(observer.IsCapturing);

        await testEventSource.RaiseTestEventAsync("second");
        _ = Assert.Single(await secondWait);
        Assert.False(observer.IsCapturing);
    }

    [Fact]
    [Trait("Rule", "E-25")]
    public async Task TestWaitForCapturedTasksAsyncAutoClosesChannelAfterCountReached()
    {
        // After WaitForAsync(N) collects N tasks, subsequent handler invocations should not
        // accumulate in the channel — the capture session is auto-closed.
        TestWebDriverBiDiEventSource testEventSource = new();
        static Task DistinctTaskHandler(TestObservableEventArgs _) => Task.FromResult(Guid.NewGuid());
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(DistinctTaskHandler);
        observer.StartCapturingTasks();

        // Raise 3 events, wait for 2 — the Nth read auto-closes the channel.
        for (int i = 0; i < 3; i++)
        {
            await testEventSource.RaiseTestEventAsync($"value{i}");
        }

        Task[] firstBatch = await observer.WaitForCapturedTasksAsync(2, TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // Raise further events — these must not be captured because the channel is closed.
        for (int i = 3; i < 6; i++)
        {
            await testEventSource.RaiseTestEventAsync($"value{i}");
        }

        // GetCapturedTasks should return nothing (no active capture) and not the extra events.
        Task[] remaining = observer.GetCapturedTasks();

        Assert.Equal(2, firstBatch.Length);
        Assert.Empty(remaining);
        Assert.False(observer.IsCapturing);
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
    public async Task TestHandlerRunAsynchronouslyWithAlreadyFaultedTaskDoesNotPropagateToProducer()
    {
        // The producer does not await a handler registered to run asynchronously, so the
        // failure of the task that handler returns is never thrown at the raise, however
        // early the task faults — including a task that is already faulted when returned.
        // Were the outcome decided by inspecting the task's state after the handler returns,
        // it would depend on thread scheduling for handlers that fault very quickly.
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.TestObservableEvent.AddObserver(
            _ => Task.FromException(new InvalidOperationException("sync fire-and-forget failure")),
            ObservableEventHandlerOptions.RunHandlerAsynchronously);

        await testEventSource.RaiseTestEventAsync("myValue");
    }

    [Fact]
    public async Task TestHandlerRunAsynchronouslyWithAlreadyFaultedTaskDoesNotPreventSubsequentObservers()
    {
        string? observedValue = null;
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.TestObservableEvent.AddObserver(
            _ => Task.FromException(new InvalidOperationException("sync fire-and-forget failure")),
            ObservableEventHandlerOptions.RunHandlerAsynchronously);
        testEventSource.TestObservableEvent.AddObserver(e => observedValue = e.EventValue);

        await testEventSource.RaiseTestEventAsync("myValue");
        Assert.Equal("myValue", observedValue);
    }

    [Fact]
    [Trait("Rule", "E-18")]
    public async Task TestHandlerRunAsynchronouslyWithAsyncExceptionDoesNotCauseUnobservedTaskException()
    {
        // The scenario runs in a separate method so that nothing in this test roots the handler task, and the
        // collection is asserted before the monitor, because a task that was never collected could not have
        // raised the event whatever the observer did.
        using UnobservedTaskExceptionMonitor monitor = new("async fire-and-forget failure");

        WeakReference<Task> weakHandlerTask = await FaultFireAndForgetHandlerAsync();

        Assert.True(await UnobservedTaskExceptionMonitor.CollectAsync(weakHandlerTask), "The handler task was not collected, so the check below would prove nothing.");
        Assert.False(monitor.Raised, monitor.Exception?.ToString());

        [MethodImpl(MethodImplOptions.NoInlining)]
        static async Task<WeakReference<Task>> FaultFireAndForgetHandlerAsync()
        {
            TaskCompletionSource taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
            TestWebDriverBiDiEventSource testEventSource = new();
            Task? handlerTask = null;
            async Task FaultingHandlerAsync(TestObservableEventArgs _)
            {
                await Task.Yield();
                taskCompletionSource.TrySetResult();
                throw new InvalidOperationException("async fire-and-forget failure");
            }

            // The observer handler is a synchronous wrapper so the scenario can keep a reference to the
            // handler's task and wait for its faulted state instead of racing a fixed delay.
            testEventSource.TestObservableEvent.AddObserver(
                e => handlerTask = FaultingHandlerAsync(e),
                ObservableEventHandlerOptions.RunHandlerAsynchronously);

            await testEventSource.RaiseTestEventAsync("myValue");

            // Wait for the handler to signal just before throwing, then wait (bounded) for its task to
            // reach the Faulted state — which also runs the ExecuteSynchronously fault continuation that
            // observes the exception — rather than betting a fixed delay is long enough.
            await taskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
            await WaitUntilFaultedAsync(handlerTask!, TestContext.Current.CancellationToken);
            return new WeakReference<Task>(handlerTask!);
        }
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
    public async Task TestAsyncHandlerReturningNullTaskIsReportedAndKeepsTheCounterBalanced()
    {
        // A Func<T, Task> handler that returns null used to increment the in-flight counter and then
        // throw a NullReferenceException attaching the decrement continuation, so the count stayed
        // raised for the life of the process and the producer saw the failure. It is now treated as a
        // handler that threw: reported to the observer-error reporter, naming the observer, and counted
        // by a matched increment/decrement pair rather than an increment alone.
        EventObserverErrorInfo? reportedErrorInfo = null;
        TaskCompletionSource reporterInvokedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        using TestEventListener listener = new();
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.SetObserverErrorReporter(errorInfo =>
        {
            reportedErrorInfo = errorInfo with { };
            reporterInvokedTaskCompletionSource.TrySetResult();
            return Task.CompletedTask;
        });

        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            _ => null!,
            ObservableEventHandlerOptions.RunHandlerAsynchronously,
            "null task observer");

        await testEventSource.RaiseTestEventAsync("myValue");
        await reporterInvokedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.NotNull(reportedErrorInfo);
        Assert.Equal(observer.Id, reportedErrorInfo.ObserverId);
        Assert.Equal("null task observer", reportedErrorInfo.ObserverDescription);
        Assert.True(reportedErrorInfo.IsAsynchronousHandler);
        InvalidOperationException exception = Assert.IsType<InvalidOperationException>(reportedErrorInfo.Exception);
        Assert.Contains("returned a null Task", exception.Message);
        Assert.Contains("null task observer", exception.Message);

        // The failure takes the faulted-task route, so the counter is incremented and decremented as
        // it is for any other asynchronous handler failure -- the point being that the two are paired.
        // Before the guard, the increment happened and the decrement could not, because the
        // continuation carrying it cannot be attached to a null task.
        List<System.Diagnostics.Tracing.EventWrittenEventArgs> counterEvents = listener.WaitForEventCount("AsyncHandlerTaskCount", 2, TestTimeouts.SafetyBound);
        Assert.Equal(2, counterEvents.Count);
        int incrementedValue = Assert.IsType<int>(Assert.IsType<ReadOnlyCollection<object?>>(counterEvents[0].Payload)[0]);
        int decrementedValue = Assert.IsType<int>(Assert.IsType<ReadOnlyCollection<object?>>(counterEvents[1].Payload)[0]);
        Assert.True(decrementedValue < incrementedValue);
    }

    [Fact]
    public async Task TestAllExceptionsOfSynchronouslyRunHandlerTaskAreReported()
    {
        EventObserverErrorInfo? reportedErrorInfo = null;
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.SetObserverErrorReporter(errorInfo =>
        {
            reportedErrorInfo = errorInfo with { };
            return Task.CompletedTask;
        });
        testEventSource.TestObservableEvent.AddObserver(e => Task.WhenAll(
            Task.FromException(new InvalidOperationException("first failure")),
            Task.FromException(new ArgumentException("second failure"))));

        await testEventSource.RaiseTestEventAsync("myValue");

        Assert.NotNull(reportedErrorInfo);
        AggregateException exception = Assert.IsType<AggregateException>(reportedErrorInfo.Exception);
        Assert.Equal(["first failure", "second failure"], exception.InnerExceptions.Select(inner => inner.Message));
    }

    [Fact]
    public async Task TestSynchronousHandlerReturningNullTaskIsReported()
    {
        // The synchronously-run path awaited the null task, so the failure was a
        // NullReferenceException naming nothing. It now carries the observer's identity, as every
        // other synchronous handler failure does.
        EventObserverErrorInfo? reportedErrorInfo = null;
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.SetObserverErrorReporter(errorInfo =>
        {
            reportedErrorInfo = errorInfo with { };
            return Task.CompletedTask;
        });

        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            _ => null!,
            ObservableEventHandlerOptions.RunHandlerSynchronously,
            "null task observer");

        // A synchronously-run handler is awaited by the notification, so the reporter has already run
        // when this returns.
        await testEventSource.RaiseTestEventAsync("myValue");

        Assert.NotNull(reportedErrorInfo);
        Assert.Equal(observer.Id, reportedErrorInfo.ObserverId);
        Assert.False(reportedErrorInfo.IsAsynchronousHandler);
        Assert.IsType<InvalidOperationException>(reportedErrorInfo.Exception);
    }

    [Fact]
    public async Task TestSynchronousHandlerReturningNullTaskWithoutAReporterReachesTheProducer()
    {
        // Without a reporter there is nowhere to route a synchronously-run handler's failure, so it
        // reaches the producer -- as a throwing handler's does -- rather than being swallowed.
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.TestObservableEvent.AddObserver(
            _ => null!,
            ObservableEventHandlerOptions.RunHandlerSynchronously);

        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await testEventSource.RaiseTestEventAsync("myValue"));
        Assert.Contains("returned a null Task", exception.Message);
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
    public async Task TestAsyncFaultAfterHandlerReturnInvokesErrorReporter()
    {
        EventObserverErrorInfo? reportedErrorInfo = null;
        TaskCompletionSource reporterInvokedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.SetObserverErrorReporter(errorInfo =>
        {
            reportedErrorInfo = errorInfo with { };
            reporterInvokedTaskCompletionSource.TrySetResult();
            return Task.CompletedTask;
        });

        TaskCompletionSource handlerFaultedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            async _ =>
            {
                await Task.Yield();
                handlerFaultedTaskCompletionSource.TrySetResult();
                throw new InvalidOperationException("async reporter test failure");
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously,
            "test observer description");

        await testEventSource.RaiseTestEventAsync("value");

        await handlerFaultedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        await reporterInvokedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.NotNull(reportedErrorInfo);
        Assert.Equal("testModule.testEvent", reportedErrorInfo.ObservableEventName);
        Assert.Equal(observer.Id, reportedErrorInfo.ObserverId);
        Assert.Equal("test observer description", reportedErrorInfo.ObserverDescription);
        InvalidOperationException exception = Assert.IsType<InvalidOperationException>(reportedErrorInfo.Exception);
        Assert.Equal("async reporter test failure", exception.Message);
        Assert.True(reportedErrorInfo.IsAsynchronousHandler);
        Assert.True(reportedErrorInfo.FaultOccurredAfterHandlerReturned);
    }

    [Fact]
    public async Task TestCanceledAsyncHandlerInvokesErrorReporter()
    {
        TaskCompletionSource<EventObserverErrorInfo> reportedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.SetObserverErrorReporter(errorInfo =>
        {
            reportedTaskCompletionSource.TrySetResult(errorInfo with { });
            return Task.CompletedTask;
        });

        OperationCanceledException cancellation = new("the request timed out");
        testEventSource.TestObservableEvent.AddObserver(
            async _ =>
            {
                await Task.Yield();
                throw cancellation;
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);

        await testEventSource.RaiseTestEventAsync("value");

        EventObserverErrorInfo reportedErrorInfo = await reportedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Same(cancellation, reportedErrorInfo.Exception);
        Assert.True(reportedErrorInfo.FaultOccurredAfterHandlerReturned);
    }

    [Fact]
    public async Task TestAlreadyFaultedTaskOnAsyncHandlerInvokesErrorReporter()
    {
        // A task that is already faulted when an asynchronously-run handler returns it reaches
        // the error reporter exactly as a fault arriving later does. The producer never sees
        // such a failure, so the reporter is the only place it can surface, and it carries the
        // identity of the observer that produced it.
        EventObserverErrorInfo? reportedErrorInfo = null;
        TaskCompletionSource reporterInvokedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.SetObserverErrorReporter(errorInfo =>
        {
            reportedErrorInfo = errorInfo;
            reporterInvokedTaskCompletionSource.TrySetResult();
            return Task.CompletedTask;
        });

        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            _ => Task.FromException(new InvalidOperationException("sync fault on async handler")),
            ObservableEventHandlerOptions.RunHandlerAsynchronously);

        await testEventSource.RaiseTestEventAsync("value");
        await reporterInvokedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.NotNull(reportedErrorInfo);
        Assert.Equal(observer.Id, reportedErrorInfo.ObserverId);
        Assert.Equal("sync fault on async handler", reportedErrorInfo.Exception.Message);
        Assert.True(reportedErrorInfo.IsAsynchronousHandler);
        Assert.True(reportedErrorInfo.FaultOccurredAfterHandlerReturned);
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

    [Fact]
    [Trait("Rule", "E-28")]
    public async Task TestDisposeWhileWaitingForCapturedTasksEndsWaitWithObjectDisposedException()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.StartCapturingTasks();

        // Only disposal can end the wait, which has no timeout.
        Task<Task[]> waitTask = observer.WaitForCapturedTasksAsync(1, Timeout.InfiniteTimeSpan, TestContext.Current.CancellationToken);
        observer.Dispose();

        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await waitTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));
        Assert.Equal(0, testEventSource.TestObservableEvent.CurrentObserverCount);
    }

    [Fact]
    [Trait("Rule", "E-28")]
    public async Task TestDisposeAsyncWhileWaitingForCapturedTasksCompleteEndsWaitWithObjectDisposedException()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.StartCapturingTasks();

        Task<bool> waitTask = observer.WaitForCapturedTasksCompleteAsync(1, Timeout.InfiniteTimeSpan, TestContext.Current.CancellationToken);
        await observer.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await waitTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));
    }

    [Fact]
    [Trait("Rule", "E-28")]
    public async Task TestDisposeWhileCapturedHandlersAreRunningEndsWaitAndReportsTheirFaults()
    {
        TaskCompletionSource<EventObserverErrorInfo> reportedTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource handlerTaskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebDriverBiDiEventSource testEventSource = new();
        testEventSource.SetObserverErrorReporter(errorInfo =>
        {
            reportedTaskCompletionSource.TrySetResult(errorInfo with { });
            return Task.CompletedTask;
        });
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(
            _ => handlerTaskCompletionSource.Task,
            ObservableEventHandlerOptions.RunHandlerAsynchronously);
        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("value");

        // The event has been captured, so the wait goes straight on to waiting for the handler, without a limit.
        Task<bool> waitTask = observer.WaitForCapturedTasksCompleteAsync(1, Timeout.InfiniteTimeSpan, TestContext.Current.CancellationToken);
        observer.Dispose();
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await waitTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));

        // The caller never received the handler's task, so its failure is reported instead.
        InvalidOperationException failure = new("handler failure after disposal");
        handlerTaskCompletionSource.SetException(failure);
        EventObserverErrorInfo reportedErrorInfo = await reportedTaskCompletionSource.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Same(failure, reportedErrorInfo.Exception);
    }

    [Fact]
    public async Task TestFulfilledWaitIsUnaffectedByLaterDisposal()
    {
        // Disposal only turns an unfulfilled wait into an exception; tasks already collected are returned.
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("value");

        Task[] tasks = await observer.WaitForCapturedTasksAsync(1, TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        observer.Dispose();

        _ = Assert.Single(tasks);
        await Task.WhenAll(tasks);
    }

    [Fact]
    public async Task TestCaptureMethodsAfterDisposeThrowObjectDisposedException()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.Dispose();

        Assert.Throws<ObjectDisposedException>(() => observer.StartCapturingTasks());
        Assert.Throws<ObjectDisposedException>(() => observer.GetCapturedTasks());
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken));

        // The idempotent members stay safe after disposal.
        observer.StopCapturingTasks();
        observer.Unobserve();
        observer.Dispose();
    }

    // Cancels the pending handler bodies and awaits their tasks so their in-flight decrement runs before
    // the test returns. The decrement runs in an ExecuteSynchronously continuation attached to each handler
    // task before this await's continuation, so once these awaits complete the process-global async-handler
    // counter is settled and cannot leak an AsyncHandlerTaskCount event into a later test in the collection.
    private static async Task DrainHandlerTasksAsync(CancellationTokenSource handlerCancellationTokenSource, List<Task> handlerTasks, object handlerTasksLock)
    {
        await handlerCancellationTokenSource.CancelAsync();

        Task[] tasksToDrain;
        lock (handlerTasksLock)
        {
            tasksToDrain = [.. handlerTasks];
        }

        foreach (Task handlerTask in tasksToDrain)
        {
            try
            {
                await handlerTask;
            }
            catch (OperationCanceledException)
            {
            }
        }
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
