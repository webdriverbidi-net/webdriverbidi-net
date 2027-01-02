namespace WebDriverBiDi;

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Time.Testing;
using WebDriverBiDi.Protocol;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests of capturing the tasks of handler calls, and of waiting for them.
/// </summary>
public partial class EventObserverTests
{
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

        Assert.Empty(observer.TakeCapturedTasks());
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
        Assert.Empty(observer.TakeCapturedTasks());

        await eventSource.NotifyObserversAsync(new TestEventArgs());
        _ = Assert.Single(observer.TakeCapturedTasks());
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
    public async Task TestTakeCapturedTasksWithWithoutStartCaptureReturnsEmptyArray()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        Task[] tasks = observer.TakeCapturedTasks();
        Assert.Empty(tasks);
    }

    [Fact]
    [Trait("Rule", "E-29")]
    public async Task TestTakeCapturedTasksWithActiveCaptureAndNoTasksReturnsEmptyArray()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.StartCapturingTasks();
        Task[] tasks = observer.TakeCapturedTasks();
        Assert.Empty(tasks);
        observer.StopCapturingTasks();
    }

    [Fact]
    public async Task TestTakeCapturedTasksWithActiveCaptureReturnsPendingTasks()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");
        await testEventSource.RaiseTestEventAsync("myValue2");
        Task[] tasks = observer.TakeCapturedTasks();
        Assert.Equal(2, tasks.Length);
        observer.StopCapturingTasks();
    }

    [Fact]
    public async Task TestTakeCapturedTasksCanBeCalledRepeatedlyDuringACapture()
    {
        TestWebDriverBiDiEventSource testEventSource = new();
        EventObserver<TestObservableEventArgs> observer = testEventSource.TestObservableEvent.AddObserver(e => { });
        observer.StartCapturingTasks();
        await testEventSource.RaiseTestEventAsync("myValue1");
        _ = Assert.Single(observer.TakeCapturedTasks());

        await testEventSource.RaiseTestEventAsync("myValue2");
        await testEventSource.RaiseTestEventAsync("myValue3");

        // Run on another thread, so that a first call that never released the capture buffer fails this test
        // instead of blocking it.
        Task[] tasks = await Task.Run(observer.TakeCapturedTasks, TestContext.Current.CancellationToken).WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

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
        Assert.Empty(observer.TakeCapturedTasks());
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
        Task[] tasks = observer.TakeCapturedTasks();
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
        Task[] tasks = observer.TakeCapturedTasks();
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

        Task capturedTask = Assert.Single(observer.TakeCapturedTasks());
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

            Task capturedTask = Assert.Single(observer.TakeCapturedTasks());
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

        _ = Assert.Single(observer.TakeCapturedTasks());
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

        // TakeCapturedTasks should return nothing (no active capture) and not the extra events.
        Task[] remaining = observer.TakeCapturedTasks();

        Assert.Equal(2, firstBatch.Length);
        Assert.Empty(remaining);
        Assert.False(observer.IsCapturing);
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
        Assert.Throws<ObjectDisposedException>(() => observer.TakeCapturedTasks());
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken));

        // The idempotent members stay safe after disposal.
        observer.StopCapturingTasks();
        observer.Unobserve();
        observer.Dispose();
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
    public async Task TestTakeCapturedTasksReturnsNoneWhileAnotherCallWaits(bool isCompletionAwaited)
    {
        TestWebDriverBiDiEventSource source = new();
        EventObserver<TestObservableEventArgs> observer = source.TestObservableEvent.AddObserver(_ => { });
        observer.StartCapturingTasks();
        Task waitTask = isCompletionAwaited
            ? observer.WaitForCapturedTasksCompleteAsync(2, Timeout.InfiniteTimeSpan, TestToken)
            : observer.WaitForCapturedTasksAsync(2, Timeout.InfiniteTimeSpan, TestToken);

        await source.RaiseTestEventAsync("first");
        Assert.Empty(observer.TakeCapturedTasks());
        Assert.False(waitTask.IsCompleted);
        await source.RaiseTestEventAsync("second");

        await WithinBoundAsync(waitTask);
        Assert.True(waitTask is not Task<Task[]> tasks || (await tasks).Length == 2);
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
        Assert.Empty(observer.TakeCapturedTasks());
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
}
