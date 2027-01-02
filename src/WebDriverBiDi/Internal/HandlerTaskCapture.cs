// <copyright file="HandlerTaskCapture.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Internal;

using System.Threading.Channels;

/// <summary>
/// Captures the tasks of an observer's handler calls for callers to wait for, in one capture session at a time.
/// </summary>
/// <remarks>
/// The failure of a captured task that no caller receives is reported by the observer, never while the lock is held.
/// </remarks>
internal sealed class HandlerTaskCapture
{
    private readonly object sessionLock = new();
    private readonly SemaphoreSlim readSemaphore = new(1, 1);
    private readonly TaskCompletionSource<bool> disposalCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TimeProvider timeProvider;
    private readonly CancellationToken noMoreEventsToken;
    private readonly Action<CapturedTask> reportUnreturnedTask;
    private readonly string? observerTypeName;

    // Written under the lock, and read without it by each notification.
    private Session? session;
    private int isDisposedFlag = 0;

    /// <summary>
    /// Initializes a new instance of the <see cref="HandlerTaskCapture"/> class.
    /// </summary>
    /// <param name="timeProvider">The <see cref="TimeProvider"/> used to calculate timeouts.</param>
    /// <param name="noMoreEventsToken">A token that is canceled once the observed event can no longer occur.</param>
    /// <param name="reportUnreturnedTask">Reports the failure, if any, of a captured task that no caller receives.</param>
    /// <param name="observerTypeName">The name of the observer's type, for the exception thrown once it is disposed.</param>
    public HandlerTaskCapture(TimeProvider timeProvider, CancellationToken noMoreEventsToken, Action<CapturedTask> reportUnreturnedTask, string? observerTypeName)
    {
        this.timeProvider = timeProvider;
        this.noMoreEventsToken = noMoreEventsToken;
        this.reportUnreturnedTask = reportUnreturnedTask;
        this.observerTypeName = observerTypeName;
    }

    /// <summary>
    /// Gets a value indicating whether a capture session is active.
    /// </summary>
    public bool IsActive
    {
        get
        {
            lock (this.sessionLock)
            {
                return this.session is not null;
            }
        }
    }

    /// <summary>
    /// Gets the active capture session, or <see langword="null"/> if there is none. A call belongs to the session active
    /// when it began, so this is read before the handler is called. It takes no lock.
    /// </summary>
    public Session? ActiveSession => Interlocked.CompareExchange(ref this.session, null, null);

    /// <summary>
    /// Starts a capture session.
    /// </summary>
    public void Start()
    {
        lock (this.sessionLock)
        {
            this.ThrowIfDisposed();
            if (this.session is not null)
            {
                throw new WebDriverBiDiException("This observer already has an active capture session. Call StopCapturingTasks before starting a new one.");
            }

            Interlocked.Exchange(ref this.session, new Session());
        }
    }

    /// <summary>
    /// Ends the active capture session, if any.
    /// </summary>
    public void Stop()
    {
        CapturedTask[] unretrievedTasks;
        lock (this.sessionLock)
        {
            unretrievedTasks = this.CloseSession();
        }

        this.ReportUnreturnedTasks(unretrievedTasks);
    }

    /// <summary>
    /// Adds a task to the session that was active when the call of the handler began.
    /// </summary>
    /// <param name="session">The session, or <see langword="null"/> if there was none.</param>
    /// <param name="capturedTask">The task.</param>
    /// <returns><see langword="true"/> if the task was captured; <see langword="false"/> if there was no session, or it has ended.</returns>
    public bool TryCapture(Session? session, CapturedTask capturedTask)
    {
        if (session is null)
        {
            return false;
        }

        lock (this.sessionLock)
        {
            return session.TryAddTask(capturedTask);
        }
    }

    /// <summary>
    /// Waits for a number of tasks to be captured.
    /// </summary>
    /// <param name="count">The number of handler tasks to wait for.</param>
    /// <param name="timeout">How long to wait before giving up.</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/> that can be used to cancel the wait.</param>
    /// <returns>The tasks, fewer than <paramref name="count"/> when the wait timed out or the capture session was stopped.</returns>
    public async Task<Task[]> WaitForTasksAsync(uint count, TimeSpan timeout, CancellationToken cancellationToken)
    {
        CapturedTask[] capturedTasks = await this.WaitForTasksCoreAsync(count, timeout, cancellationToken).ConfigureAwait(false);
        return GetTasks(capturedTasks);
    }

    /// <summary>
    /// Waits for a number of tasks to be captured and to complete, and throws the first failure in the order of arrival.
    /// </summary>
    /// <param name="count">The number of handler tasks to wait for.</param>
    /// <param name="timeout">How long to wait before giving up.</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/> that can be used to cancel the wait.</param>
    /// <returns><see langword="true"/> if the tasks completed in time; otherwise, <see langword="false"/>.</returns>
    public async Task<bool> WaitForTasksCompleteAsync(uint count, TimeSpan timeout, CancellationToken cancellationToken)
    {
        long startTimestamp = this.timeProvider.GetTimestamp();
        CapturedTask[] capturedTasks = await this.WaitForTasksCoreAsync(count, timeout, cancellationToken).ConfigureAwait(false);
        if (capturedTasks.Length < count)
        {
            // The capture phase timed out, or the session was stopped. The tasks it took are not handed to the caller, who learns only that the
            // wait failed, so they are given back to the observer-error pipeline.
            this.ReportUnreturnedTasks(capturedTasks);
            return false;
        }

        Task[] tasksToWait = GetTasks(capturedTasks);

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
            for (int i = 0; i < capturedTasks.Length; i++)
            {
                if (i != thrownTaskIndex)
                {
                    this.reportUnreturnedTask(capturedTasks[i]);
                }
            }

            ObserveFaultOf(whenAllTask);
            taskToAwait = tasksToWait[thrownTaskIndex];
        }

        // Propagate exceptions in event handlers.
        await taskToAwait.ConfigureAwait(false);

        return true;
    }

    /// <summary>
    /// Takes the tasks captured so far, without waiting.
    /// </summary>
    /// <returns>The tasks, or none if another call is waiting for them.</returns>
    public Task[] TakeTasks()
    {
        CapturedTask[] capturedTasks;
        lock (this.sessionLock)
        {
            this.ThrowIfDisposed();
            capturedTasks = this.session?.TakeUnclaimedTasks() ?? [];
        }

        return GetTasks(capturedTasks);
    }

    /// <summary>
    /// Makes every later call, and every wait that is not fulfilled, throw <see cref="ObjectDisposedException"/>.
    /// </summary>
    /// <returns><see langword="true"/> for the first call, whose caller must call <see cref="FinishDisposal"/>; otherwise, <see langword="false"/>.</returns>
    public bool TryBeginDisposal()
    {
        return Interlocked.Exchange(ref this.isDisposedFlag, 1) == 0;
    }

    /// <summary>
    /// Ends the active capture session, and every wait.
    /// </summary>
    public void FinishDisposal()
    {
        this.disposalCompletionSource.SetResult(true);
        CapturedTask[] unretrievedTasks;
        lock (this.sessionLock)
        {
            unretrievedTasks = this.CloseSession();
        }

        this.ReportUnreturnedTasks(unretrievedTasks);

        // The capture-read semaphore is deliberately not disposed. Closing the capture channel
        // above wakes any WaitForCapturedTasksAsync call still waiting, and that call must be
        // able to release the semaphore on its way out; a disposed SemaphoreSlim would throw
        // ObjectDisposedException from that release instead. SemaphoreSlim holds no unmanaged
        // resources unless its AvailableWaitHandle is used, which this class never does.
    }

    private static Task[] GetTasks(CapturedTask[] capturedTasks)
    {
        Task[] tasks = new Task[capturedTasks.Length];
        for (int i = 0; i < capturedTasks.Length; i++)
        {
            tasks[i] = capturedTasks[i].Task;
        }

        return tasks;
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

    /// <summary>
    /// Waits as <see cref="WaitForTasksAsync"/> describes, returning each captured task with the event name a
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
    private async Task<CapturedTask[]> WaitForTasksCoreAsync(uint count, TimeSpan timeout, CancellationToken cancellationToken)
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
        using CancellationTokenSource arrivalTokenSource = CancellationTokenSource.CreateLinkedTokenSource(linkedCancellationTokenSource.Token, this.noMoreEventsToken);

        Session session;
        lock (this.sessionLock)
        {
            this.ThrowIfDisposed();
            if (this.session is null)
            {
                throw new InvalidOperationException("No capture session is active. Call StartCapturingTasks before calling WaitForCapturedTasksAsync or WaitForCapturedTasksCompleteAsync.");
            }

            session = this.session;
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
            if (!this.readSemaphore.Wait(0))
            {
                await this.readSemaphore.WaitAsync(linkedCancellationTokenSource.Token).ConfigureAwait(false);
            }

            try
            {
                while (collectedTasks.Count < count)
                {
                    // Read first, so that everything captured before the event ended is taken.
                    bool hasEventEnded = this.noMoreEventsToken.IsCancellationRequested;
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

                this.readSemaphore.Release();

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
            throw new ObjectDisposedException(this.observerTypeName);
        }

        return [.. collectedTasks];
    }

    // Has the observer report the failures of tasks taken from the capture buffer, but never handed to a caller.
    private void ReportUnreturnedTasks(IEnumerable<CapturedTask> capturedTasks)
    {
        foreach (CapturedTask capturedTask in capturedTasks)
        {
            this.reportUnreturnedTask(capturedTask);
        }
    }

    private CapturedTask[] EndWait(Session session, bool isFulfilled)
    {
        lock (this.sessionLock)
        {
            session.WaitCount--;

            // A session ends with the wait it fulfills, so that later invocations are not captured by it, unless
            // another wait is still entitled to what remains.
            if (isFulfilled && session.WaitCount == 0 && session == this.session)
            {
                return this.CloseSession();
            }

            return session == this.session ? [] : session.TakeUnclaimedTasks();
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
    private CapturedTask[] CloseSession()
    {
        if (this.session is not Session session)
        {
            return [];
        }

        Interlocked.Exchange(ref this.session, null);
        session.Close();
        return session.TakeUnclaimedTasks();
    }

    private void ThrowIfDisposed()
    {
        if (Interlocked.CompareExchange(ref this.isDisposedFlag, 0, 0) == 1)
        {
            throw new ObjectDisposedException(this.observerTypeName);
        }
    }

    /// <summary>
    /// One capture session: the tasks captured in it, and the number of waits on it. The lock of the capture guards
    /// everything but reading, which waits also do under the read semaphore.
    /// </summary>
    internal sealed class Session
    {
        // Every write is made under the capture lock, so there is a single writer.
        private readonly Channel<CapturedTask> tasks = Channel.CreateUnbounded<CapturedTask>(new UnboundedChannelOptions()
        {
            SingleReader = false,
            SingleWriter = true,
            AllowSynchronousContinuations = false,
        });

        /// <summary>
        /// Gets or sets the number of waits on the session.
        /// </summary>
        public int WaitCount { get; set; }

        /// <summary>
        /// Adds a task to the buffer.
        /// </summary>
        /// <param name="capturedTask">The task.</param>
        /// <returns><see langword="true"/> if the task was added; <see langword="false"/> if the session has ended.</returns>
        public bool TryAddTask(CapturedTask capturedTask)
        {
            return this.tasks.Writer.TryWrite(capturedTask);
        }

        /// <summary>
        /// Takes the oldest task in the buffer.
        /// </summary>
        /// <param name="capturedTask">The task, if there was one.</param>
        /// <returns><see langword="true"/> if there was a task; otherwise, <see langword="false"/>.</returns>
        public bool TryTakeTask(out CapturedTask capturedTask)
        {
            return this.tasks.Reader.TryRead(out capturedTask);
        }

        /// <summary>
        /// Waits until the buffer has a task to take.
        /// </summary>
        /// <param name="cancellationToken">A <see cref="CancellationToken"/> that can be used to cancel the wait.</param>
        /// <returns><see langword="true"/> once there is a task; <see langword="false"/> if the session has ended and the buffer is empty.</returns>
        public ValueTask<bool> WaitForTaskAsync(CancellationToken cancellationToken)
        {
            return this.tasks.Reader.WaitToReadAsync(cancellationToken);
        }

        /// <summary>
        /// Ends the session, so that no more tasks are added to it.
        /// </summary>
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
}
