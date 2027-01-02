// <copyright file="EventObserver{T}.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi;

using WebDriverBiDi.Internal;

/// <summary>
/// Implementation of an observer in the Observer pattern for events.
/// </summary>
/// <typeparam name="T">The type of event arguments containing information about the observable event.</typeparam>
/// <remarks>
/// <para>
/// Capture methods (<see cref="StartCapturingTasks"/>, <see cref="StopCapturingTasks"/>,
/// <see cref="WaitForCapturedTasksAsync"/>, <see cref="WaitForCapturedTasksCompleteAsync"/>, and
/// <see cref="GetCapturedTasks"/>) are thread-safe. Only one capture session may be active
/// at a time per observer.
/// </para>
/// <para>
/// <strong>Disposal:</strong> <see cref="Dispose()"/> and <see cref="DisposeAsync"/> remove the observer
/// from its event and end any active capture session. Capture methods called afterwards throw
/// <see cref="ObjectDisposedException"/>, and a <see cref="WaitForCapturedTasksAsync"/> or
/// <see cref="WaitForCapturedTasksCompleteAsync"/> call that is still waiting when the observer is
/// disposed completes with <see cref="ObjectDisposedException"/> rather than waiting for its timeout.
/// <see cref="Unobserve"/>, <see cref="StopCapturingTasks"/> and repeated disposal remain safe no-ops.
/// </para>
/// <para>
/// <strong>Typical capture flow:</strong> Call <see cref="StartCapturingTasks"/> before triggering
/// the action that produces events, then use <see cref="WaitForCapturedTasksAsync"/>
/// to wait for a specific number of handler tasks, or <see cref="WaitForCapturedTasksCompleteAsync"/> to wait for
/// handler tasks to complete, or <see cref="GetCapturedTasks"/> to collect whatever has arrived so far.
/// When <see cref="WaitForCapturedTasksAsync"/> or <see cref="WaitForCapturedTasksCompleteAsync"/>
/// collects the full requested batch, the capture session ends automatically; <see cref="StopCapturingTasks"/>
/// becomes a no-op and need not be called. Call <see cref="StopCapturingTasks"/> explicitly only when ending
/// the session early (e.g., on timeout or cancellation).
/// </para>
/// <example>
/// <code>
/// EventObserver&lt;NavigationEventArgs&gt; observer = driver.BrowsingContext.OnLoad.AddObserver(
///     e => Console.WriteLine($"Loaded: {e.Url}"));
/// observer.StartCapturingTasks();
/// await driver.BrowsingContext.NavigateAsync(navParams);
/// Task[] tasks = await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(30));
/// // When tasks.Length == 1, the capture session was automatically ended.
/// if (tasks.Length == 1) { /* page load event received */ }
/// </code>
/// </example>
/// </remarks>
public class EventObserver<T> : IDisposable, IAsyncDisposable
    where T : WebDriverBiDiEventArgs
{
    private readonly HandlerTaskCapture capture;
    private readonly Func<T, Task> handler;
    private readonly ObservableEventHandlerOptions handlerOptions;
    private readonly ObservableEvent<T> observableEvent;

    /// <summary>
    /// Initializes a new instance of the <see cref="EventObserver{T}"/> class.
    /// </summary>
    /// <param name="observableEvent">The observable event being observed.</param>
    /// <param name="handler">A function taking type T and returning a Task that is executed every time the event is observed.</param>
    /// <param name="handlerOptions">The options to use when executing the event handler.</param>
    /// <param name="description">The optional description of this observer.</param>
    /// <param name="timeProvider">The <see cref="TimeProvider"/> used to calculate timeouts.</param>
    /// <param name="sequence">The sequence in which the observer is added to the observable event.</param>
    /// <param name="priority">The priority with which the observer will be executed relative to other observers.</param>
    /// <remarks>
    /// The callback used to report handler errors is deliberately not captured
    /// here; it is read from <see cref="EventSourceState.ObserverErrorReporter"/> when a fault
    /// is actually reported, so that a reporter installed after this observer was added still
    /// applies to it.
    /// </remarks>
    internal EventObserver(ObservableEvent<T> observableEvent, Func<T, Task> handler, ObservableEventHandlerOptions handlerOptions, string description, TimeProvider timeProvider, uint sequence, EventObserverPriority priority = EventObserverPriority.NormalObserverPriority)
    {
        this.observableEvent = observableEvent;
        this.handler = handler;
        this.handlerOptions = handlerOptions;
        this.capture = new HandlerTaskCapture(timeProvider, observableEvent.SourceState.NoMoreEventsToken, this.ReportUnreturnedTask, typeof(EventObserver<T>).FullName);
        this.Priority = priority;
        this.Sequence = sequence;
        string kind = priority == EventObserverPriority.DataCollectorObserverPriority ? "EventDataCollector" : "EventObserver";
        this.Description = string.IsNullOrEmpty(description) ? $"{kind}<{typeof(T).Name}> (id: {this.Id})" : description;
    }

    /// <summary>
    /// Gets a value indicating whether a capture session is active on this observer.
    /// </summary>
    public bool IsCapturing => this.capture.IsActive;

    /// <summary>
    /// Gets the internal unique identifier of this observer.
    /// </summary>
    public string Id { get; } = Guid.NewGuid().ToString();

    /// <summary>
    /// Gets the priority with which this observer executes relative to other observers.
    /// </summary>
    internal EventObserverPriority Priority { get; private set; }

    /// <summary>
    /// Gets the sequence with which the observer is added to the observable event.
    /// </summary>
    internal uint Sequence { get; private set; }

    /// <summary>
    /// Gets the description of this observer.
    /// </summary>
    internal string Description { get; }

    private bool IsHandlerRunAsynchronously => this.handlerOptions == ObservableEventHandlerOptions.RunHandlerAsynchronously;

    /// <summary>
    /// Stops observing the event.
    /// </summary>
    /// <remarks>
    /// The handler can still be called for an occurrence already being delivered, and for occurrences of
    /// <see cref="BiDiDriver.OnLogMessage"/> and <see cref="BiDiDriver.OnEventHandlerErrorOccurred"/> raised before this
    /// call, which are delivered in the background.
    /// </remarks>
    public void Unobserve()
    {
        this.observableEvent.RemoveObserver(this.Id);
    }

    /// <summary>
    /// Begins an unbounded capture session on this observer. Every handler invocation
    /// that begins while the capture is active produces a <see cref="Task"/> that can be
    /// retrieved via <see cref="WaitForCapturedTasksAsync"/>, <see cref="WaitForCapturedTasksCompleteAsync"/>,
    /// or <see cref="GetCapturedTasks"/>. The session ends automatically when
    /// <see cref="WaitForCapturedTasksAsync"/> or <see cref="WaitForCapturedTasksCompleteAsync"/> collects the
    /// full requested batch; call <see cref="StopCapturingTasks"/> to end the session early.
    /// </summary>
    /// <exception cref="WebDriverBiDiException">Thrown when a capture session is already active on this observer.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when the observer has been disposed.</exception>
    /// <remarks>
    /// <para>
    /// This method is thread-safe. Only one capture session may be active at a time.
    /// </para>
    /// <para>
    /// Ownership of each captured <see cref="Task"/> transfers to the caller when it is read via
    /// <see cref="WaitForCapturedTasksAsync"/> or <see cref="GetCapturedTasks"/>.
    /// The caller is responsible for observing the result of each task, including any exceptions, to
    /// avoid unobserved task exceptions.
    /// </para>
    /// <para>
    /// Every invocation is captured, whether it succeeds or fails. A handler that throws before returning a task is
    /// treated as having returned a faulted one. The task of a handler registered with
    /// <see cref="ObservableEventHandlerOptions.RunHandlerSynchronously"/> is captured once it has completed, and that of one
    /// registered with <see cref="ObservableEventHandlerOptions.RunHandlerAsynchronously"/> as soon as it exists.
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// observer.StartCapturingTasks();
    /// await driver.BrowsingContext.NavigateAsync(navParams);
    /// Task[] tasks = await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10));
    /// // When tasks.Length == 1, the capture session was automatically ended.
    /// if (tasks.Length == 1) { await Task.WhenAll(tasks); }
    /// </code>
    /// </example>
    public void StartCapturingTasks()
    {
        this.capture.Start();
    }

    /// <summary>
    /// Ends the active capture session. Any tasks still in the capture buffer can no longer
    /// be retrieved via <see cref="WaitForCapturedTasksAsync"/> or <see cref="GetCapturedTasks"/> after this call,
    /// except by a wait already in progress, which still takes as many of them as it was asked for.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This method is thread-safe and is idempotent: calling it when no capture is active does nothing.
    /// </para>
    /// <para>
    /// Tasks still in the buffer were never handed to a caller, so a fault of any of them is reported
    /// through the observer-error pipeline, exactly as it would be for an observer with no capture
    /// session. To handle such faults yourself instead, retrieve the tasks with <see cref="GetCapturedTasks"/>
    /// before calling this method. Disposing the observer ends the session in the same way.
    /// </para>
    /// </remarks>
    public void StopCapturingTasks()
    {
        this.capture.Stop();
    }

    /// <summary>
    /// Asynchronously waits until the specified number of handler tasks have been captured,
    /// then returns them. Ownership of the returned tasks transfers to the caller.
    /// </summary>
    /// <param name="count">The number of handler tasks to wait for. Must be at least 1.</param>
    /// <param name="timeout">
    /// How long to wait before giving up. Must be non-negative and no greater than the maximum timer duration
    /// supported by the runtime, or <see cref="Timeout.InfiniteTimeSpan"/> to wait indefinitely.
    /// </param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/> that can be used to cancel the wait.</param>
    /// <returns>
    /// <para>
    /// An array of captured handler <see cref="Task"/> objects. The length of the returned array
    /// indicates whether the wait was fulfilled:
    /// </para>
    /// <list type="bullet">
    /// <item><description>
    /// If the array length equals <paramref name="count"/>, the wait was fulfilled — all expected
    /// handler invocations were captured before the timeout expired. When this is the only wait
    /// active on the observer, the capture session is automatically ended and a subsequent
    /// <see cref="StopCapturingTasks"/> call is a no-op; when another wait is concurrently active,
    /// the session is left open for that waiter to continue receiving tasks.
    /// </description></item>
    /// <item><description>
    /// If the array length is less than <paramref name="count"/>, the wait ended early, and only the
    /// tasks that arrived before then are returned. Either it timed out, in which case the capture
    /// session remains active and subsequent calls will continue collecting tasks, or
    /// <see cref="StopCapturingTasks"/> ended the capture session while the method was waiting, or the driver's
    /// session is over and the event can no longer occur, which ends the wait as a timeout does.
    /// </description></item>
    /// </list>
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="count"/> is zero, or when <paramref name="timeout"/> is negative (other than
    /// <see cref="Timeout.InfiniteTimeSpan"/>) or exceeds the maximum supported timer duration.
    /// </exception>
    /// <exception cref="InvalidOperationException">Thrown when no capture session is active.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when the observer has been disposed, or is disposed while this method is waiting.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
    /// <remarks>
    /// A wait that ends by cancellation or by disposal of the observer returns no tasks, so the tasks it had already
    /// taken from the capture buffer are not the caller's: a fault of any of them is reported through the
    /// observer-error pipeline, exactly as it would be for an observer with no capture session. A later wait
    /// never collects a task that this one took.
    /// </remarks>
    /// <example>
    /// <code>
    /// observer.StartCapturingTasks();
    /// await TriggerThreeEventsAsync();
    /// Task[] tasks = await observer.WaitForCapturedTasksAsync(3, TimeSpan.FromSeconds(10));
    /// // When tasks.Length == count, the capture session is automatically ended.
    /// if (tasks.Length == 3) { await Task.WhenAll(tasks); }
    /// </code>
    /// </example>
    public Task<Task[]> WaitForCapturedTasksAsync(uint count, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        return this.capture.WaitForTasksAsync(count, timeout, cancellationToken);
    }

    /// <summary>
    /// Asynchronously waits until the specified number of handler tasks have been captured and all of them have
    /// completed execution. This method discards the tasks after completion. If you need to inspect the tasks,
    /// use either <see cref="WaitForCapturedTasksAsync"/> or <see cref="GetCapturedTasks"/> instead.
    /// When the wait is fulfilled, exceptions from the captured handler tasks are owned by the caller and are
    /// propagated by this method through the returned task rather than being re-surfaced through transport-level
    /// event handler error behavior; when it is not, they are reported through that behavior instead (see the remarks).
    /// </summary>
    /// <param name="count">The number of handler tasks to wait for. Must be at least 1.</param>
    /// <param name="timeout">
    /// How long to wait for the handler tasks to be captured and for the handlers to complete their execution.
    /// Must be non-negative and no greater than the maximum timer duration supported by the runtime, or
    /// <see cref="Timeout.InfiniteTimeSpan"/> to wait indefinitely for both phases.
    /// </param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/> that can be used to cancel the wait.</param>
    /// <returns><see langword="true"/> if the expected number of handler tasks were captured and completed before
    /// the timeout expired; otherwise, <see langword="false"/>. When <see langword="true"/> is returned and no
    /// other wait is concurrently active on the observer, the capture session is automatically ended and a
    /// subsequent <see cref="StopCapturingTasks"/> call is a no-op.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="count"/> is zero, or when <paramref name="timeout"/> is negative (other than
    /// <see cref="Timeout.InfiniteTimeSpan"/>) or exceeds the maximum supported timer duration.
    /// </exception>
    /// <exception cref="InvalidOperationException">Thrown when no capture session is active.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when the observer has been disposed, or is disposed while this method is waiting.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
    /// <remarks>
    /// <para>
    /// A <see langword="false"/> return can arise from four distinct conditions:
    /// </para>
    /// <list type="bullet">
    /// <item><description>
    /// Fewer than <paramref name="count"/> events arrived before the timeout expired (the capture
    /// phase timed out). The capture session remains active; subsequent handler invocations continue
    /// to be buffered. The tasks captured before the timeout are not handed to the caller, so a fault
    /// of any of them is reported through the observer-error pipeline, exactly as it would be for an
    /// observer with no capture session, and a later wait never counts a task that this one took.
    /// </description></item>
    /// <item><description>
    /// All <paramref name="count"/> events arrived but one or more handlers had not finished executing
    /// before the remaining timeout budget was exhausted (the completion phase timed out). The capture
    /// session is automatically ended in this case. The caller never receives the tasks, so a handler
    /// fault, whether it occurred before the timeout or occurs after it, is reported through the
    /// observer-error pipeline. The same holds when <paramref name="cancellationToken"/> is cancelled
    /// or the observer is disposed while the handlers are running.
    /// </description></item>
    /// <item><description>
    /// <see cref="StopCapturingTasks"/> ended the capture session before <paramref name="count"/> events arrived.
    /// The tasks captured before then are treated as in the first case.
    /// </description></item>
    /// <item><description>
    /// The driver's session was over before <paramref name="count"/> events arrived, so that no more can. This ends the
    /// wait for them as a timeout does.
    /// </description></item>
    /// </list>
    /// <para>
    /// When all <paramref name="count"/> handlers finish and any of them failed or was canceled, this method throws the
    /// exception of the first of those, in the order the events arrived. The failure of
    /// every other handler is reported through the observer-error pipeline. To receive every failure yourself, use
    /// <see cref="WaitForCapturedTasksAsync"/>, which returns the tasks.
    /// </para>
    /// <para>
    /// If you need to distinguish between these conditions, use
    /// <see cref="WaitForCapturedTasksAsync"/> to obtain the handler tasks and then await
    /// <see cref="Task.WhenAll(Task[])"/> with your own timeout handling.
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// EventObserver&lt;BeforeRequestSentEventArgs&gt; observer = driver.Network.OnBeforeRequestSent.AddObserver(
    ///     async (e) => await ProcessRequestAsync(e),
    ///     ObservableEventHandlerOptions.RunHandlerAsynchronously);
    /// observer.StartCapturingTasks();
    /// await driver.BrowsingContext.NavigateAsync(navParams);
    /// bool occurred = await observer.WaitForCapturedTasksCompleteAsync(3, TimeSpan.FromSeconds(10));
    /// // When occurred is true, the capture session is automatically ended.
    /// if (occurred) { /* all 3 events received and handlers completed */ }
    /// </code>
    /// </example>
    public Task<bool> WaitForCapturedTasksCompleteAsync(uint count, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        return this.capture.WaitForTasksCompleteAsync(count, timeout, cancellationToken);
    }

    /// <summary>
    /// Synchronously gets all tasks currently available in the capture buffer and returns them.
    /// Does not wait for additional tasks to arrive. Ownership of the returned tasks transfers to the caller.
    /// </summary>
    /// <returns>
    /// All handler tasks available in the capture buffer at the time of the call, or an empty array if no capture session is
    /// active or another call is waiting for tasks.
    /// </returns>
    /// <exception cref="ObjectDisposedException">Thrown when the observer has been disposed.</exception>
    /// <remarks>
    /// <para>
    /// This method never waits. While a call of <see cref="WaitForCapturedTasksAsync"/> or
    /// <see cref="WaitForCapturedTasksCompleteAsync"/> is waiting, the tasks that arrive belong to that call, so this method
    /// returns none.
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// observer.StartCapturingTasks();
    /// await TriggerEventsAsync();
    /// Task[] tasks = observer.GetCapturedTasks();
    /// await Task.WhenAll(tasks);
    /// observer.StopCapturingTasks();
    /// </code>
    /// </example>
    public Task[] GetCapturedTasks()
    {
        return this.capture.TakeTasks();
    }

    /// <summary>
    /// Removes this observer from its observable event and releases all resources.
    /// Equivalent to calling <see cref="Unobserve"/> followed by resource cleanup.
    /// </summary>
    public void Dispose()
    {
        if (this.capture.TryBeginDisposal())
        {
            this.Unobserve();
            this.capture.FinishDisposal();
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Asynchronously removes this observer from its observable event and releases all resources.
    /// </summary>
    /// <returns>A <see cref="ValueTask"/> representing the asynchronous dispose operation.</returns>
    public ValueTask DisposeAsync()
    {
        this.Dispose();
        return default;
    }

    /// <summary>
    /// Gets the string representation of this event observer.
    /// </summary>
    /// <returns>The string representation of this event observer.</returns>
    public override string ToString()
    {
        return this.Description;
    }

    /// <summary>
    /// Notifies this observer that the observed event has occurred, and waits for a synchronously-run handler.
    /// </summary>
    /// <param name="notifyData">The object containing information about the event.</param>
    /// <param name="reporter">The reporter of a failure of this call, or <see langword="null"/> to use that of the event.</param>
    /// <returns>A <see cref="Task"/> representing the result of the asynchronous operation.</returns>
    internal async Task NotifyAsync(T notifyData, Func<EventObserverErrorInfo, Task>? reporter = null)
    {
        // An invocation belongs to the capture session active when it began, not to one started while it ran.
        HandlerTaskCapture.Session? invocationSession = this.capture.ActiveSession;
        Task executingTask = this.InvokeHandler(notifyData);
        if (this.IsHandlerRunAsynchronously)
        {
            this.TrackInvocation(invocationSession, this.DescribeInvocation(executingTask, notifyData, reporter));
            return;
        }

        Exception? exception = null;
        try
        {
            await executingTask.ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Awaiting a task throws only the first of its exceptions.
            exception = GetHandlerException(executingTask);
        }

        // Nearly every call ends here, so nothing is done before this that only the others need.
        if (exception is null && invocationSession is null)
        {
            return;
        }

        // Whoever receives a captured task owns its failure.
        CapturedTask invocation = this.DescribeInvocation(executingTask, notifyData, reporter);
        if (this.capture.TryCapture(invocationSession, invocation) || exception is null)
        {
            return;
        }

        // Without a reporter, the failure reaches the producer of the event.
        Task reportingTask = this.GetReporter(reporter) is Func<EventObserverErrorInfo, Task> failureReporter
            ? failureReporter(this.CreateErrorInfo(exception, invocation.ReportedEventName, false))
            : Task.FromException(exception);
        await reportingTask.ConfigureAwait(false);
    }

    /// <summary>
    /// Notifies this observer that the observed event has occurred, running its handler on the thread pool and waiting
    /// only until it has started. The invocation is captured by then, whichever way the handler is run.
    /// </summary>
    /// <param name="notifyData">The object containing information about the event.</param>
    /// <returns>A task that completes when the handler has been started.</returns>
    internal async Task StartHandlerAsync(T notifyData)
    {
        TaskCompletionSource<int> startedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        HandlerTaskCapture.Session? invocationSession = this.capture.ActiveSession;
        Task executingTask = Task.Run(() =>
        {
            startedSource.SetResult(0);
            return this.InvokeHandler(notifyData);
        });
        this.TrackInvocation(invocationSession, new CapturedTask(executingTask, this.observableEvent.EventName, null));
        await startedSource.Task.ConfigureAwait(false);
    }

    /// <summary>
    /// Reports the failure of a subscriber to whom the data collected by this observer is passed.
    /// </summary>
    /// <param name="exception">The exception the subscriber threw.</param>
    /// <returns>A task that represents the asynchronous operation. It never fails.</returns>
    internal Task ReportSubscriberFailureAsync(Exception exception)
    {
        return this.ReportFailureAsync(this.CreateErrorInfo(exception, this.observableEvent.EventName, true), null);
    }

    private static Exception? GetHandlerException(Task completedTask)
    {
        if (completedTask.Exception is AggregateException aggregateException)
        {
            return aggregateException.InnerExceptions.Count == 1 ? aggregateException.InnerExceptions[0] : aggregateException;
        }

        // The task has already completed, so this cannot block. A canceled task has no Exception;
        // getting its result throws the exception that canceled it.
        try
        {
            completedTask.GetAwaiter().GetResult();
            return null;
        }
        catch (OperationCanceledException exception)
        {
            return exception;
        }
    }

    // A captured task was given a continuation that does not report its fault, because its fault belongs to whoever retrieves
    // the task. This attaches the only one that reports it, so the same failure is never recorded twice.
    private void ReportUnreturnedTask(CapturedTask capturedTask)
    {
        this.AttachCompletionContinuation(capturedTask, true, decrementInFlightCount: false);
    }

    private void AttachCompletionContinuation(CapturedTask capturedTask, bool shouldReport, bool decrementInFlightCount)
    {
        _ = capturedTask.Task.ContinueWith(
            this.HandlerCompletedContinuation,
            new AsynchronousFaultState(capturedTask.ReportedEventName, capturedTask.Reporter, shouldReport, decrementInFlightCount),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private void HandlerCompletedContinuation(Task handlerTask, object? faultStateObject)
    {
        // The state object is always passed to the continuation by the Notify method,
        // so the null-forgiving operator is appropriate here.
        AsynchronousFaultState state = (AsynchronousFaultState)faultStateObject!;
        if (state.ShouldDecrementInFlight)
        {
            AsyncHandlerTaskMetrics.DecrementInFlight();
        }

        // Reading a faulted task's exception also marks it as observed.
        if (GetHandlerException(handlerTask) is not Exception exception || !state.ShouldReportAsyncFault)
        {
            return;
        }

        bool isAsynchronous = this.IsHandlerRunAsynchronously;
        _ = this.ReportFailureAsync(this.CreateErrorInfo(exception, state.ReportedEventName, isAsynchronous), state.Reporter);
    }

    // Calls the handler. One that throws, or returns no task, is treated as having returned a faulted task.
    private Task InvokeHandler(T notifyData)
    {
        try
        {
            return this.handler(notifyData) ?? throw new InvalidOperationException($"The handler for observer '{this.Description}' (ID: {this.Id}) returned a null Task. A handler must return the task representing its work, or Task.CompletedTask if it has none.");
        }
        catch (Exception ex)
        {
            return Task.FromException(ex);
        }
    }

    private CapturedTask DescribeInvocation(Task executingTask, T notifyData, Func<EventObserverErrorInfo, Task>? reporter)
    {
        return new CapturedTask(executingTask, notifyData.HandlerFailureEventName ?? this.observableEvent.EventName, reporter);
    }

    // Captures an invocation that nobody waits for, or has its failure reported when it ends. The choice never depends on
    // how soon it fails.
    private void TrackInvocation(HandlerTaskCapture.Session? session, CapturedTask invocation)
    {
        // The count is incremented before the continuation that decrements it is attached.
        bool isCounted = this.IsHandlerRunAsynchronously;
        if (isCounted)
        {
            AsyncHandlerTaskMetrics.IncrementInFlight();
        }

        bool isCaptured = this.capture.TryCapture(session, invocation);
        this.AttachCompletionContinuation(invocation, !isCaptured, isCounted);
    }

    private EventObserverErrorInfo CreateErrorInfo(Exception exception, string eventName, bool isAsynchronous)
    {
        return new EventObserverErrorInfo()
        {
            ObservableEventName = eventName,
            ObserverId = this.Id,
            ObserverDescription = this.Description,
            Exception = exception,
            IsAsynchronousHandler = isAsynchronous,
            FaultOccurredAfterHandlerReturned = isAsynchronous,
        };
    }

    // The reporter of the event is read only now, as a producer may install it after this observer was added.
    private Func<EventObserverErrorInfo, Task>? GetReporter(Func<EventObserverErrorInfo, Task>? deliveryReporter)
    {
        return deliveryReporter ?? this.observableEvent.SourceState.ObserverErrorReporter;
    }

    private async Task ReportFailureAsync(EventObserverErrorInfo errorInfo, Func<EventObserverErrorInfo, Task>? deliveryReporter)
    {
        try
        {
            await (this.GetReporter(deliveryReporter)?.Invoke(errorInfo) ?? Task.CompletedTask).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Nobody is left to tell that the reporter itself has failed.
        }
    }

    /// <summary>
    /// Internal data structure used to pass state into the asynchronous fault reporting continuation,
    /// allowing it to determine whether to report the fault and what event name to report it under.
    /// </summary>
    private class AsynchronousFaultState
    {
        public AsynchronousFaultState(string reportedEventName, Func<EventObserverErrorInfo, Task>? reporter, bool shouldReportAsyncFault, bool shouldDecrementInFlight)
        {
            this.ReportedEventName = reportedEventName;
            this.Reporter = reporter;
            this.ShouldReportAsyncFault = shouldReportAsyncFault;
            this.ShouldDecrementInFlight = shouldDecrementInFlight;
        }

        public bool ShouldDecrementInFlight { get; }

        public string ReportedEventName { get; }

        public Func<EventObserverErrorInfo, Task>? Reporter { get; }

        public bool ShouldReportAsyncFault { get; }
    }
}
