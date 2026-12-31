// <copyright file="EventObserver{T}.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi;

using System.Threading.Channels;
using WebDriverBiDi.Internal;
using WebDriverBiDi.Protocol;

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
    /// here; it is read from <see cref="ObservableEvent{T}.ObserverErrorReporter"/> when a fault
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

    /// <summary>
    /// Stops observing the event.
    /// </summary>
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
    /// One kind of invocation does not produce a captured task: a failing handler registered with
    /// <see cref="ObservableEventHandlerOptions.RunHandlerSynchronously"/>. Notification awaits such
    /// a handler, so its exception is reported through the event's observer-error reporter, which
    /// every event the library creates has, or propagates to the producer for an event without one,
    /// instead of being captured, and a wait for a fixed number of tasks is never satisfied by it. A
    /// handler registered with <see cref="ObservableEventHandlerOptions.RunHandlerAsynchronously"/> is
    /// captured whether it later succeeds or fails, including one that returns a task that is already
    /// faulted, and one that throws <em>synchronously</em>, before returning a task at all, which is
    /// treated as having returned a faulted task.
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

            this.captureSession = new CaptureSession();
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
    /// <see cref="StopCapturingTasks"/> ended the session while the method was waiting.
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
    /// collects only invocations captured after this one.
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
    /// A <see langword="false"/> return can arise from three distinct conditions:
    /// </para>
    /// <list type="bullet">
    /// <item><description>
    /// Fewer than <paramref name="count"/> events arrived before the timeout expired (the capture
    /// phase timed out). The capture session remains active; subsequent handler invocations continue
    /// to be buffered. The tasks captured before the timeout are not handed to the caller, so a fault
    /// of any of them is reported through the observer-error pipeline, exactly as it would be for an
    /// observer with no capture session, and a later wait counts only invocations captured after this one.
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
    /// </list>
    /// <para>
    /// When all <paramref name="count"/> handlers finish and any of them failed, this method throws the exception of
    /// the first, in the order the events arrived, that faulted, or that was canceled if none faulted. The failure of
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
            // The await below throws the failure of only one handler: the first that faulted or, if none did, the
            // first canceled. The caller never receives the others, so they are given back to the observer-error pipeline.
            // That handler's own task is awaited, because the wrapper throws the first failure to happen, which can be another's.
            int thrownTaskIndex = Array.FindIndex(tasksToWait, task => task.Status == whenAllTask.Status);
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
    /// <returns>All handler tasks available in the capture buffer at the time of the call, or an empty array if no capture session is active.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the observer has been disposed.</exception>
    /// <remarks>
    /// <para>
    /// This method acquires an internal reader lock that is shared with
    /// <see cref="WaitForCapturedTasksAsync(uint, TimeSpan, CancellationToken)"/> and
    /// <see cref="WaitForCapturedTasksCompleteAsync(uint, TimeSpan, CancellationToken)"/>. If a concurrent
    /// call to either of those methods holds the lock, this method will block the calling thread
    /// until that call releases it. In async contexts — particularly those with a single-threaded
    /// <see cref="SynchronizationContext"/>, such as WPF or legacy ASP.NET — prefer
    /// <see cref="WaitForCapturedTasksAsync(uint, TimeSpan, CancellationToken)"/> to avoid blocking
    /// the calling thread.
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
        CaptureSession? session;
        lock (this.captureLock)
        {
            this.ThrowIfDisposed();
            session = this.captureSession;
        }

        if (session is null)
        {
            return [];
        }

        this.captureReadSemaphore.Wait();
        try
        {
            List<Task> collected = [];
            while (session.TryTakeTask(out CapturedTask capturedTask))
            {
                collected.Add(capturedTask.Task);
            }

            return [.. collected];
        }
        finally
        {
            this.captureReadSemaphore.Release();
        }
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
    /// Notifies this observer that the observed event has occurred.
    /// </summary>
    /// <param name="notifyData">The object containing information about the event.</param>
    /// <returns>A <see cref="Task"/> representing the result of the asynchronous operation.</returns>
    internal async Task NotifyAsync(T notifyData)
    {
        bool isHandlerRunAsynchronously = this.handlerOptions == ObservableEventHandlerOptions.RunHandlerAsynchronously;

        // Read once: a producer installs its reporter at most once, and never removes it.
        Func<EventObserverErrorInfo, Task>? observerErrorReporter = this.observableEvent.ObserverErrorReporter;

        // An invocation belongs to the capture session active when it began, not to one started while it ran.
        CaptureSession? invocationSession;
        lock (this.captureLock)
        {
            invocationSession = this.captureSession;
        }

        Task executingTask;
        try
        {
            executingTask = this.handler(notifyData);
            if (executingTask is null)
            {
                // A handler that returns null has no task to await, capture or count, and nothing
                // downstream can cope with one: the capture buffer would hold a null for
                // WaitForCapturedTasksAsync to trip over, and an asynchronously-run handler would
                // increment the in-flight counter and then fail to attach the continuation that
                // decrements it, raising AsyncHandlerTaskCount for the life of the process and
                // throwing a NullReferenceException at the producer. Failing here instead routes it
                // exactly as a handler that threw: reported to the observer-error reporter, with the
                // observer named, and the producer left undisturbed.
                throw new InvalidOperationException($"The handler for observer '{this.Description}' (ID: {this.Id}) returned a null Task. A handler must return the task representing its work, or Task.CompletedTask if it has none.");
            }

            if (!isHandlerRunAsynchronously)
            {
                // Notification waits for a synchronously-run handler, so its task has completed by the
                // time it reaches the capture buffer, and one that failed never reaches it.
                try
                {
                    await executingTask.ConfigureAwait(false);
                }
                catch (Exception) when (executingTask.Exception is { InnerExceptions.Count: > 1 })
                {
                    // Awaiting a task throws only the first of its exceptions.
                    throw executingTask.Exception;
                }
            }
        }
        catch (Exception ex) when (isHandlerRunAsynchronously)
        {
            // An asynchronously-run handler that throws before returning its task is treated as
            // having returned a faulted task, so that its failure takes the same route as any other
            // failure of an asynchronously-run handler, described below, rather than being thrown
            // back at the producer.
            executingTask = Task.FromException(ex);
        }
        catch (Exception ex) when (observerErrorReporter is not null)
        {
            // A synchronously-run handler's failure is reported here, where this observer's
            // identity is known, exactly as an asynchronously-run handler's failure is reported
            // below. The producer raising the event is not interrupted, and every other observer is
            // still notified. Without a reporter, the failure propagates to the producer instead.
            await observerErrorReporter(new EventObserverErrorInfo()
            {
                ObservableEventName = GetObserverErrorEventName(notifyData, this.observableEvent.EventName),
                ObserverId = this.Id,
                ObserverDescription = this.Description,
                Exception = ex,
                IsAsynchronousHandler = false,
                FaultOccurredAfterHandlerReturned = false,
            }).ConfigureAwait(false);
            return;
        }

        // The reported event name is resolved at capture time so that a fault surfaced
        // later — whether by the fault continuation attached below or by the raced-task
        // drain in WaitForCapturedTasksAsync — is attributed to the concrete protocol
        // event that produced this invocation, regardless of which path reports it.
        string reportedEventName = GetObserverErrorEventName(notifyData, this.observableEvent.EventName);
        bool isCaptured = this.CaptureTask(invocationSession, executingTask, reportedEventName);
        if (isHandlerRunAsynchronously)
        {
            // A failure of the task returned by an asynchronously-run handler is never thrown
            // back at the producer raising the event: the producer does not await the handler,
            // so the failure is routed to the observer-error reporter instead. Notably, this
            // holds however quickly the task faults, including a handler that returns a task
            // that is already faulted. Inspecting the task's state here to decide between the
            // two routes would make the choice a matter of thread scheduling, because a handler
            // queued to the thread pool by the Action<T> overload of AddObserver, or one that
            // resumes from its first await on another thread, can fault before this line runs.
            //
            // Track this handler task so operators can observe backlog via
            // WebDriverBiDiEventSource.AsyncHandlerTaskCount. The increment must
            // precede attaching the decrement continuation: if the task completes
            // between this line and ContinueWith, the continuation still runs (it
            // schedules on already-completed tasks), so the counter remains balanced. The one way
            // the pair could come apart -- a null task, which has no continuation to attach -- is
            // rejected above, before the increment.
            // The continuation also will observe the task if it is faulted, preventing
            // an UnobservedTaskException, and forwarding the exception to the higher-
            // level error reporting pipeline.
            AsyncHandlerTaskMetrics.IncrementInFlight();
            this.AttachCompletionContinuation(executingTask, reportedEventName, !isCaptured, decrementInFlightCount: true);
        }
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

    private static string GetObserverErrorEventName(T notifyData, string observableEventName)
    {
        if (notifyData is EventReceivedEventArgs eventReceivedEventArgs)
        {
            return eventReceivedEventArgs.EventName;
        }

        return observableEventName;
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
                    while (collectedTasks.Count < count && session.TryTakeTask(out CapturedTask capturedTask))
                    {
                        collectedTasks.Add(capturedTask);
                    }

                    if (collectedTasks.Count == count)
                    {
                        break;
                    }

                    bool hasData = await session.WaitForTaskAsync(linkedCancellationTokenSource.Token).ConfigureAwait(false);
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
            // Reported in the flow the handler was invoked in, not that of whoever gave the task back, so that a
            // reporter can tell what the handler was working for.
            if (capturedTask.InvocationContext is ExecutionContext invocationContext)
            {
                ExecutionContext.Run(invocationContext, this.AttachReportingContinuation, capturedTask);
            }
            else
            {
                this.AttachReportingContinuation(capturedTask);
            }
        }
    }

    private void AttachReportingContinuation(object? capturedTaskObject)
    {
        // ReportUnreturnedTasks, the only caller, always passes the task.
        CapturedTask capturedTask = (CapturedTask)capturedTaskObject!;
        this.AttachCompletionContinuation(capturedTask.Task, capturedTask.ReportedEventName, true, decrementInFlightCount: false);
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

        this.captureSession = null;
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

    private void AttachCompletionContinuation(Task task, string eventName, bool shouldReport, bool decrementInFlightCount)
    {
        _ = task.ContinueWith(
            this.HandlerCompletedContinuation,
            new AsynchronousFaultState(eventName, shouldReport, decrementInFlightCount),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private bool CaptureTask(CaptureSession? session, Task executingTask, string reportedEventName)
    {
        lock (this.captureLock)
        {
            return session is not null && session.TryAddTask(new CapturedTask(executingTask, reportedEventName, ExecutionContext.Capture()));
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

        // Read the error reporter from the event itself. Note carefully that a producer
        // may install the reporter after this observer was added, so a reference to the
        // reporter cannot be tracked at construction time.
        Task? reportingTask = this.observableEvent.ObserverErrorReporter?.Invoke(new EventObserverErrorInfo()
        {
            ObservableEventName = state.ReportedEventName,
            ObserverId = this.Id,
            ObserverDescription = this.Description,
            Exception = exception,
            IsAsynchronousHandler = true,
            FaultOccurredAfterHandlerReturned = true,
        });
        reportingTask?.ContinueWith(
            static t => _ = t.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    /// <summary>
    /// Internal data structure pairing a captured handler task with its capture-time metadata:
    /// the event name under which a fault should be attributed when the raced-task drain
    /// attaches a reporting continuation.
    /// </summary>
    private readonly struct CapturedTask
    {
        public CapturedTask(Task task, string reportedEventName, ExecutionContext? invocationContext)
        {
            this.Task = task;
            this.ReportedEventName = reportedEventName;
            this.InvocationContext = invocationContext;
        }

        public Task Task { get; }

        public string ReportedEventName { get; }

        /// <summary>
        /// Gets the execution context of the invocation, or <see langword="null"/> if its flow was suppressed.
        /// </summary>
        public ExecutionContext? InvocationContext { get; }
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
        /// Takes what is left in a closed session, unless a wait on it may still take it. The last such wait calls this
        /// again as it ends.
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
        public AsynchronousFaultState(string reportedEventName, bool shouldReportAsyncFault, bool shouldDecrementInFlight)
        {
            this.ReportedEventName = reportedEventName;
            this.ShouldReportAsyncFault = shouldReportAsyncFault;
            this.ShouldDecrementInFlight = shouldDecrementInFlight;
        }

        public bool ShouldDecrementInFlight { get; }

        public string ReportedEventName { get; }

        public bool ShouldReportAsyncFault { get; }
    }
}
