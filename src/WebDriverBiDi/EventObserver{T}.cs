// <copyright file="EventObserver{T}.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi;

using System.Threading.Channels;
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
    private readonly object captureLock = new();
    private readonly SemaphoreSlim captureReadSemaphore = new(1, 1);
    private readonly TaskCompletionSource<bool> disposalCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Func<T, Task> handler;
    private readonly ObservableEventHandlerOptions handlerOptions;
    private readonly ObservableEvent<T> observableEvent;
    private readonly TimeProvider timeProvider;

    // Written under the capture lock, and read without it by each notification.
    private CaptureSession? captureSession;
    private int isDisposedFlag = 0;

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
        this.timeProvider = timeProvider;
        this.Priority = priority;
        this.Sequence = sequence;
        string kind = priority == EventObserverPriority.DataCollectorObserverPriority ? "EventDataCollector" : "EventObserver";
        this.Description = string.IsNullOrEmpty(description) ? $"{kind}<{typeof(T).Name}> (id: {this.Id})" : description;
    }

    /// <summary>
    /// Gets a value indicating whether a capture session is active on this observer.
    /// </summary>
    public bool IsCapturing
    {
        get
        {
            lock (this.captureLock)
            {
                return this.captureSession is not null;
            }
        }
    }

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
        lock (this.captureLock)
        {
            this.ThrowIfDisposed();
            if (this.captureSession is not null)
            {
                throw new WebDriverBiDiException("This observer already has an active capture session. Call StopCapturingTasks before starting a new one.");
            }

            Interlocked.Exchange(ref this.captureSession, new CaptureSession());
        }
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
        CapturedTask[] unretrievedTasks;
        lock (this.captureLock)
        {
            unretrievedTasks = this.CloseCaptureSession();
        }

        this.ReportUnreturnedTasks(unretrievedTasks);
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
    public async Task<Task[]> WaitForCapturedTasksAsync(uint count, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        CapturedTask[] capturedTasks = await this.WaitForCapturedTasksCoreAsync(count, timeout, cancellationToken).ConfigureAwait(false);
        Task[] tasks = new Task[capturedTasks.Length];
        for (int i = 0; i < capturedTasks.Length; i++)
        {
            tasks[i] = capturedTasks[i].Task;
        }

        return tasks;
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
    public async Task<bool> WaitForCapturedTasksCompleteAsync(uint count, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        long startTimestamp = this.timeProvider.GetTimestamp();
        CapturedTask[] capturedTasks = await this.WaitForCapturedTasksCoreAsync(count, timeout, cancellationToken).ConfigureAwait(false);
        if (capturedTasks.Length < count)
        {
            // The capture phase timed out, or the session was stopped. The tasks it took are not handed to the caller, who learns only that the
            // wait failed, so they are given back to the observer-error pipeline.
            this.ReportUnreturnedTasks(capturedTasks);
            return false;
        }

        Task[] tasksToWait = new Task[capturedTasks.Length];
        for (int i = 0; i < capturedTasks.Length; i++)
        {
            tasksToWait[i] = capturedTasks[i].Task;
        }

        // Whether the handlers have already finished is settled before the budget is consulted;
        // zero timeout behaves as it does elsewhere, reporting what is already true.
        Task whenAllTask = Task.WhenAll(tasksToWait);
        if (!whenAllTask.IsCompleted)
        {
            bool isInfiniteTimeout = timeout == Timeout.InfiniteTimeSpan;
            TimeSpan remainingTime = isInfiniteTimeout ? Timeout.InfiniteTimeSpan : timeout - this.timeProvider.GetElapsedTime(startTimestamp);
            if (!isInfiniteTimeout && remainingTime <= TimeSpan.Zero)
            {
                // Abandoning an incomplete wrapper leaves its aggregate unobserved, exactly as the
                // timeout branch below does, so it is observed on the way out here too. The caller never
                // receives the tasks, so they are given back to the observer-error pipeline.
                ObserveFaultOf(whenAllTask);
                this.ReportUnreturnedTasks(capturedTasks);
                return false;
            }

            using CancellationTokenSource linkedTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

            // The delay must be created against this observer's TimeProvider, matching the
            // capture phase above, so that both phases of the wait are controllable with
            // virtual time (for example, by a test using a fake provider).
            Task cancellationTask = TimeoutUtilities.DelayAsync(this.timeProvider, remainingTime, linkedTokenSource.Token);
            Task completedTask = await Task.WhenAny(whenAllTask, this.disposalCompletionSource.Task, cancellationTask).ConfigureAwait(false);
            linkedTokenSource.Cancel();
            if (completedTask != whenAllTask)
            {
                ObserveFaultOf(whenAllTask);
                this.ReportUnreturnedTasks(capturedTasks);
                cancellationToken.ThrowIfCancellationRequested();
                this.ThrowIfDisposed();
                return false;
            }
        }

        Task taskToAwait = whenAllTask;
        if (whenAllTask.Status != TaskStatus.RanToCompletion)
        {
            // The await below throws the failure of only one handler, the first in the order of arrival. The caller never
            // receives the others, so they are given back to the observer-error pipeline. That handler's own task is
            // awaited, because the wrapper throws the first failure to happen, and a fault before a cancellation.
            int thrownTaskIndex = Array.FindIndex(tasksToWait, task => task.Status != TaskStatus.RanToCompletion);
            this.ReportUnreturnedTasks(capturedTasks.Where((_, index) => index != thrownTaskIndex));
            ObserveFaultOf(whenAllTask);
            taskToAwait = tasksToWait[thrownTaskIndex];
        }

        // Propagate exceptions in event handlers.
        await taskToAwait.ConfigureAwait(false);

        return true;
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
        CapturedTask[] capturedTasks;
        lock (this.captureLock)
        {
            this.ThrowIfDisposed();
            capturedTasks = this.captureSession?.TakeUnclaimedTasks() ?? [];
        }

        return [.. capturedTasks.Select(capturedTask => capturedTask.Task)];
    }

    /// <summary>
    /// Removes this observer from its observable event and releases all resources.
    /// Equivalent to calling <see cref="Unobserve"/> followed by resource cleanup.
    /// </summary>
    public void Dispose()
    {
        if (this.SetDisposed())
        {
            this.DisposeObserver();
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
        CaptureSession? invocationSession = this.GetCaptureSession();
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
        if (this.CaptureTask(invocationSession, invocation) || exception is null)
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
        CaptureSession? invocationSession = this.GetCaptureSession();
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

    private static void ObserveFaultOf(Task whenAllTask)
    {
        // The WhenAll wrapper is a distinct task holding its own aggregate of any handler faults; the
        // individual handler tasks are observed by the continuations attached during notification, but
        // abandoning the wrapper unobserved would raise TaskScheduler.UnobservedTaskException if a handler
        // faults after this method has given up waiting. Every path that abandons the wrapper calls this.
        _ = whenAllTask.ContinueWith(
            static t => _ = t.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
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

    /// <summary>
    /// Waits as <see cref="WaitForCapturedTasksAsync"/> describes, returning each captured task with the event name a
    /// fault of it is attributed to.
    /// </summary>
    /// <param name="count">The number of handler tasks to wait for.</param>
    /// <param name="timeout">How long to wait before giving up.</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/> that can be used to cancel the wait.</param>
    /// <returns>The captured tasks, fewer than <paramref name="count"/> when the wait timed out or the capture session was stopped.</returns>
    /// <remarks>
    /// Taking a task from the capture buffer takes ownership of it, and that ownership passes on only to a caller
    /// who receives the task. A wait that ends by cancellation or disposal returns nothing, so every task it took is
    /// given back to the observer-error pipeline, exactly as a task that raced into the buffer after a full batch
    /// is: otherwise a fault of such a task would reach no one.
    /// </remarks>
    private async Task<CapturedTask[]> WaitForCapturedTasksCoreAsync(uint count, TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (count < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(count), "Count must be greater than 0.");
        }

        if (!TimeoutUtilities.IsValidTimeout(timeout))
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), TimeoutUtilities.GetInvalidTimeoutMessage("Timeout"));
        }

        // Not sized from count, which may be far larger than the number of tasks that arrive.
        List<CapturedTask> collectedTasks = [];

        // Create the cancellation token sources, which can throw, before taking the lock that
        // counts this wait.
        using CancellationTokenSource timeoutCancellationTokenSource = TimeoutUtilities.CreateCancellationTokenSource(this.timeProvider, timeout);
        using CancellationTokenSource linkedCancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCancellationTokenSource.Token);

        // Ends only the wait for more tasks, and not the wait for another call to finish reading.
        using CancellationTokenSource arrivalTokenSource = CancellationTokenSource.CreateLinkedTokenSource(linkedCancellationTokenSource.Token, this.observableEvent.SourceState.NoMoreEventsToken);

        CaptureSession session;
        lock (this.captureLock)
        {
            this.ThrowIfDisposed();
            if (this.captureSession is null)
            {
                throw new InvalidOperationException("No capture session is active. Call StartCapturingTasks before calling WaitForCapturedTasksAsync or WaitForCapturedTasksCompleteAsync.");
            }

            session = this.captureSession;
            session.WaitCount++;
        }

        bool isCountedAsWaiting = true;
        try
        {
            // Taking the semaphore without waiting, and draining the buffer before waiting on it,
            // makes the zero-timeout case return what is already in the buffer; a caller who
            // requests a cancel is still honored, because the token is tested before the fast
            // path and by every wait after it.
            cancellationToken.ThrowIfCancellationRequested();
            if (!this.captureReadSemaphore.Wait(0))
            {
                await this.captureReadSemaphore.WaitAsync(linkedCancellationTokenSource.Token).ConfigureAwait(false);
            }

            try
            {
                while (collectedTasks.Count < count)
                {
                    // Read first, so that everything captured before the event ended is taken.
                    bool hasEventEnded = this.observableEvent.SourceState.NoMoreEventsToken.IsCancellationRequested;
                    while (collectedTasks.Count < count && session.TryTakeTask(out CapturedTask capturedTask))
                    {
                        collectedTasks.Add(capturedTask);
                    }

                    if (collectedTasks.Count == count || hasEventEnded)
                    {
                        break;
                    }

                    bool hasData;
                    try
                    {
                        hasData = await session.WaitForTaskAsync(arrivalTokenSource.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (!linkedCancellationTokenSource.IsCancellationRequested)
                    {
                        // The event has ended.
                        continue;
                    }

                    if (!hasData)
                    {
                        // Channel was completed externally (StopCapturingTasks called while we were
                        // blocked waiting). WaitToReadAsync returns false only when the buffer is
                        // empty AND the writer is completed, so there is nothing left to remove.
                        break;
                    }
                }
            }
            finally
            {
                // This wait stops counting as active before it lets the next one read. Otherwise the last wait
                // could still see this one counted, and leave the session open with no wait left to close it.
                isCountedAsWaiting = false;
                CapturedTask[] racedTasks = this.EndWait(session, collectedTasks.Count == count);

                this.captureReadSemaphore.Release();

                // Tasks that reached the buffer after the last read are not returned to the caller, so they are
                // given back to the observer-error pipeline.
                this.ReportUnreturnedTasks(racedTasks);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            this.ReportUnreturnedTasks(collectedTasks);
            throw new OperationCanceledException("Wait cancelled waiting for captured event handler tasks.", cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Timeout — fall through and return however many tasks arrived before the timeout
        }
        finally
        {
            // A wait that ended before it could read has not been uncounted above.
            if (isCountedAsWaiting)
            {
                this.ReportUnreturnedTasks(this.EndWait(session, false));
            }
        }

        // Disposal closes the capture channel, which wakes this method exactly as
        // StopCapturingTasks does. A caller whose wait was ended by disposal, rather than
        // fulfilled, is told so instead of receiving a partial result to inspect.
        if (collectedTasks.Count < count && Interlocked.CompareExchange(ref this.isDisposedFlag, 0, 0) == 1)
        {
            this.ReportUnreturnedTasks(collectedTasks);
            throw new ObjectDisposedException(this.GetType().FullName);
        }

        return [.. collectedTasks];
    }

    /// <summary>
    /// Gives tasks taken from the capture buffer, but never handed to a caller, back to the observer-error pipeline.
    /// </summary>
    /// <param name="capturedTasks">The tasks taken.</param>
    /// <remarks>
    /// A captured task was given a continuation that does not report its fault, because capture transfers ownership
    /// of the fault to whoever retrieves the task. A task that no caller retrieved is reported by the continuation
    /// attached here instead, attributed to the event that produced the invocation. This is the only route by which
    /// its fault is reported, so the same failure is never recorded twice.
    /// </remarks>
    private void ReportUnreturnedTasks(IEnumerable<CapturedTask> capturedTasks)
    {
        foreach (CapturedTask capturedTask in capturedTasks)
        {
            this.AttachCompletionContinuation(capturedTask, true, decrementInFlightCount: false);
        }
    }

    private bool SetDisposed()
    {
        return Interlocked.Exchange(ref this.isDisposedFlag, 1) == 0;
    }

    private CapturedTask[] EndWait(CaptureSession session, bool isFulfilled)
    {
        lock (this.captureLock)
        {
            session.WaitCount--;

            // A session ends with the wait it fulfills, so that later invocations are not captured by it, unless
            // another wait is still entitled to what remains.
            if (isFulfilled && session.WaitCount == 0 && session == this.captureSession)
            {
                return this.CloseCaptureSession();
            }

            return session == this.captureSession ? [] : session.TakeUnclaimedTasks();
        }
    }

    /// <summary>
    /// Ends the active capture session, if any, and takes the tasks in its buffer that no wait has a claim to. Called
    /// under the capture lock.
    /// </summary>
    /// <returns>
    /// The tasks no caller will receive, which the caller gives back to the observer-error pipeline after releasing the
    /// lock, so that no reporter runs while the lock is held.
    /// </returns>
    private CapturedTask[] CloseCaptureSession()
    {
        if (this.captureSession is not CaptureSession session)
        {
            return [];
        }

        Interlocked.Exchange(ref this.captureSession, null);
        session.Close();
        return session.TakeUnclaimedTasks();
    }

    private void DisposeObserver()
    {
        this.Unobserve();
        this.disposalCompletionSource.SetResult(true);
        CapturedTask[] unretrievedTasks;
        lock (this.captureLock)
        {
            unretrievedTasks = this.CloseCaptureSession();
        }

        this.ReportUnreturnedTasks(unretrievedTasks);

        // The capture-read semaphore is deliberately not disposed. Closing the capture channel
        // above wakes any WaitForCapturedTasksAsync call still waiting, and that call must be
        // able to release the semaphore on its way out; a disposed SemaphoreSlim would throw
        // ObjectDisposedException from that release instead. SemaphoreSlim holds no unmanaged
        // resources unless its AvailableWaitHandle is used, which this class never does.
    }

    private void ThrowIfDisposed()
    {
        if (Interlocked.CompareExchange(ref this.isDisposedFlag, 0, 0) == 1)
        {
            throw new ObjectDisposedException(this.GetType().FullName);
        }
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

    private bool CaptureTask(CaptureSession? session, CapturedTask capturedTask)
    {
        if (session is null)
        {
            return false;
        }

        lock (this.captureLock)
        {
            return session.TryAddTask(capturedTask);
        }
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

    private CaptureSession? GetCaptureSession()
    {
        return Interlocked.CompareExchange(ref this.captureSession, null, null);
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
    private void TrackInvocation(CaptureSession? session, CapturedTask invocation)
    {
        // The count is incremented before the continuation that decrements it is attached.
        bool isCounted = this.IsHandlerRunAsynchronously;
        if (isCounted)
        {
            AsyncHandlerTaskMetrics.IncrementInFlight();
        }

        bool isCaptured = this.CaptureTask(session, invocation);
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
    /// Internal data structure pairing a captured handler task with its capture-time metadata:
    /// the event name under which a fault should be attributed when the raced-task drain
    /// attaches a reporting continuation, and the reporter it goes to if that is not the event's.
    /// </summary>
    private readonly struct CapturedTask
    {
        public CapturedTask(Task task, string reportedEventName, Func<EventObserverErrorInfo, Task>? reporter)
        {
            this.Task = task;
            this.ReportedEventName = reportedEventName;
            this.Reporter = reporter;
        }

        public Task Task { get; }

        public string ReportedEventName { get; }

        public Func<EventObserverErrorInfo, Task>? Reporter { get; }
    }

    /// <summary>
    /// One capture session: the tasks captured in it, and the number of waits on it. The observer's capture lock guards
    /// everything but reading, which waits also do under the read semaphore.
    /// </summary>
    private sealed class CaptureSession
    {
        // Every write is made under the capture lock, so there is a single writer.
        private readonly Channel<CapturedTask> tasks = Channel.CreateUnbounded<CapturedTask>(new UnboundedChannelOptions()
        {
            SingleReader = false,
            SingleWriter = true,
            AllowSynchronousContinuations = false,
        });

        public int WaitCount { get; set; }

        public bool TryAddTask(CapturedTask capturedTask)
        {
            return this.tasks.Writer.TryWrite(capturedTask);
        }

        public bool TryTakeTask(out CapturedTask capturedTask)
        {
            return this.tasks.Reader.TryRead(out capturedTask);
        }

        public ValueTask<bool> WaitForTaskAsync(CancellationToken cancellationToken)
        {
            return this.tasks.Reader.WaitToReadAsync(cancellationToken);
        }

        public void Close()
        {
            this.tasks.Writer.TryComplete();
        }

        /// <summary>
        /// Takes what is in the buffer, unless a wait on it may still take it. In a closed session, the last such wait calls
        /// this again as it ends.
        /// </summary>
        /// <returns>The tasks no wait will take.</returns>
        public CapturedTask[] TakeUnclaimedTasks()
        {
            List<CapturedTask> unclaimedTasks = [];
            while (this.WaitCount == 0 && this.TryTakeTask(out CapturedTask capturedTask))
            {
                unclaimedTasks.Add(capturedTask);
            }

            return [.. unclaimedTasks];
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
