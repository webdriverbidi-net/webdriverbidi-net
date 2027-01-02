namespace WebDriverBiDi;

using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using WebDriverBiDi.Protocol;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests of handlers that fail, and of who is told.
/// </summary>
public partial class EventObserverTests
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

    [Theory]
    [InlineData(ObservableEventHandlerOptions.RunHandlerSynchronously)]
    [InlineData(ObservableEventHandlerOptions.RunHandlerAsynchronously)]
    [Trait("Rule", "E-15")]
    [Trait("Rule", "E-20")]
    public async Task TestTheFailureOfAnEndEventHandlerNamesTheWayItWasRun(ObservableEventHandlerOptions handlerOptions)
    {
        ScriptedTransport transport = new(new ScriptedConnection());
        TaskCompletionSource<EventObserverErrorInfo> reported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.OnEventHandlerErrorOccurred.AddObserver(e => reported.SetResult(e.ErrorInfo));
        EventObserver<TransportDisconnectedEventArgs> observer = transport.OnDisconnected.AddObserver(Fail, handlerOptions);
        await transport.ConnectAsync(Url, TestToken);

        await WithinBoundAsync(transport.DisposeAsync().AsTask());
        EventObserverErrorInfo errorInfo = await WithinBoundAsync(reported.Task);

        Assert.Equal(observer.Id, errorInfo.ObserverId);
        Assert.Equal("transport.disconnected", errorInfo.ObservableEventName);
        Assert.Equal(handlerOptions == ObservableEventHandlerOptions.RunHandlerAsynchronously, errorInfo.IsAsynchronousHandler);

        static Task Fail(TransportDisconnectedEventArgs e) => throw new InvalidOperationException("end handler failure");
    }

    [Fact]
    [Trait("Rule", "E-44")]
    public async Task TestTheEndOfTheSessionLeavesADetachedHandlerToFinishAndReportsItsFailure()
    {
        Gate handler = new();
        ScriptedConnection connection = new();
        ScriptedTransport transport = new(connection) { EventHandlerExceptionBehavior = TransportErrorBehavior.Collect };
        LogRecorder logs = new(transport.OnLogMessage);
        TaskCompletionSource<string> reported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.OnEventHandlerErrorOccurred.AddObserver(e => reported.SetResult(e.ErrorInfo.Exception.Message));
        transport.OnUnknownMessageReceived.AddObserver(
            async _ =>
            {
                await handler.PassAsync();
                throw new InvalidOperationException("late failure");
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);
        await transport.ConnectAsync(Url, TestToken);
        await DeliverAsync(connection, UnknownJson);
        await handler.Reached;

        await WithinBoundAsync(transport.DisconnectAsync(TestToken));
        Assert.False(reported.Task.IsCompleted);
        handler.Open();

        Assert.Equal("late failure", await WithinBoundAsync(reported.Task));
        await logs.WaitForAsync(entry => entry.Level == WebDriverBiDiLogLevel.Warn && entry.Message.Contains("after the session had ended"), TestToken);
        await transport.DisconnectAsync(TestToken);
    }

    [Fact]
    [Trait("Rule", "E-19")]
    public async Task TestTheFailureOfAFilterNamesItsCollector()
    {
        ReportRecorder reports = new();
        TestWebDriverBiDiEventSource source = new();
        source.SetObserverErrorReporter(reports.ReportAsync);
        source.TestObservableEvent.AddDataCollector(_ => throw new InvalidOperationException("filter failure"));

        await source.RaiseTestEventAsync("value");

        EventObserverErrorInfo errorInfo = await WithinBoundAsync(reports.First);
        Assert.Equal($"EventDataCollector<TestObservableEventArgs> (id: {errorInfo.ObserverId})", errorInfo.ObserverDescription);
    }

    [Fact]
    [Trait("Rule", "E-15")]
    public async Task TestTheFailureOfAHandlerOfEveryProtocolEventNamesTheOneItWasCalledFor()
    {
        ScriptedConnection connection = new();
        await using Transport transport = new(connection);
        transport.RegisterEventMessage<TestEventArgs>("protocol.event");
        TaskCompletionSource<EventObserverErrorInfo> reported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.OnEventHandlerErrorOccurred.AddObserver(e => reported.SetResult(e.ErrorInfo));
        EventObserver<EventReceivedEventArgs> observer = transport.OnEventReceived.AddObserver(_ => Task.FromException(new InvalidOperationException("handler failure")));
        await transport.ConnectAsync(Url, TestToken);

        await DeliverAsync(connection, """{ "type": "event", "method": "protocol.event", "params": { "paramName": "paramValue" } }""");

        EventObserverErrorInfo errorInfo = await WithinBoundAsync(reported.Task);
        Assert.Equal("protocol.event", errorInfo.ObservableEventName);
        Assert.Equal(observer.Id, errorInfo.ObserverId);
    }

    [Theory]
    [Trait("Rule", "E-38")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestTheFailureOfASubscriberIsReported(bool isLogSubscriber)
    {
        ScriptedConnection connection = new();
        await using Transport transport = new(connection);
        TaskCompletionSource<EventObserverErrorInfo> reported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.OnEventHandlerErrorOccurred.AddObserver(e => reported.SetResult(e.ErrorInfo));
        await transport.ConnectAsync(Url, TestToken);
        if (isLogSubscriber)
        {
            SubscribeFailing(transport.OnLogMessage);
            await connection.RaiseLogMessageEventAsync("message", WebDriverBiDiLogLevel.Warn);
        }
        else
        {
            SubscribeFailing(transport.OnUnknownMessageReceived);
            await DeliverAsync(connection, UnknownJson);
        }

        EventObserverErrorInfo errorInfo = await WithinBoundAsync(reported.Task);
        Assert.Equal("terminal failure", errorInfo.Exception.Message);
        Assert.Equal(isLogSubscriber ? transport.OnLogMessage.EventName : transport.OnUnknownMessageReceived.EventName, errorInfo.ObservableEventName);

        static void SubscribeFailing<T>(ObservableEvent<T> observableEvent)
            where T : WebDriverBiDiEventArgs
        {
            observableEvent.ToObservable().Subscribe(new DelegateObserver<T>(
                onNext: _ => throw new InvalidOperationException("next failure"),
                onError: _ => throw new InvalidOperationException("terminal failure")));
        }
    }

    [Theory]
    [InlineData(ObservableEventHandlerOptions.RunHandlerSynchronously)]
    [InlineData(ObservableEventHandlerOptions.RunHandlerAsynchronously)]
    [Trait("Rule", "E-17")]
    [Trait("Rule", "E-24")]
    public async Task TestACapturedFailureToHandleAReportIsNotReportedOnceItIsGivenBack(ObservableEventHandlerOptions handlerOptions)
    {
        ScriptedConnection connection = new();
        await using Transport transport = new(connection) { EventHandlerExceptionBehavior = TransportErrorBehavior.Collect };
        await transport.ConnectAsync(Url, TestToken);
        LogRecorder logs = new(transport.OnLogMessage);
        List<string> reportedFailures = [];
        transport.OnLogMessage.AddObserver(e =>
        {
            if (e.Message == "logged")
            {
                throw new InvalidOperationException("log handler failure");
            }
        });
        EventObserver<EventHandlerErrorOccurredEventArgs> failingObserver = transport.OnEventHandlerErrorOccurred.AddObserver(
            _ => Task.FromException(new InvalidOperationException("report handler failure")),
            handlerOptions);
        transport.OnEventHandlerErrorOccurred.AddObserver(e => reportedFailures.Add(e.ErrorInfo.Exception.Message));
        failingObserver.StartCapturingTasks();

        // The first flush waits for the log message, and the second for the report that its failed handler added.
        await connection.RaiseLogMessageEventAsync("logged", WebDriverBiDiLogLevel.Warn);
        await logs.FlushAsync(connection.RaiseLogMessageEventAsync, TestToken);
        await logs.FlushAsync(connection.RaiseLogMessageEventAsync, TestToken);
        failingObserver.StopCapturingTasks();
        await logs.FlushAsync(connection.RaiseLogMessageEventAsync, TestToken);

        Assert.Equal(["log handler failure"], reportedFailures);
        AggregateException exception = await Assert.ThrowsAsync<AggregateException>(() => transport.DisconnectAsync(TestToken));
        Assert.Equal(["log handler failure", "report handler failure"], exception.InnerExceptions.Select(inner => inner.Message));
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
}
