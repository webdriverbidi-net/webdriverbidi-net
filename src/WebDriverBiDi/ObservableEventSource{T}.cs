// <copyright file="ObservableEventSource{T}.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi;

using System.Runtime.ExceptionServices;
using WebDriverBiDi.Internal;

/// <summary>
/// Producer side of an <see cref="ObservableEvent{T}"/>. The producer keeps the source private,
/// raises the event through it, and exposes <see cref="Event"/> to consumers for subscription.
/// </summary>
/// <typeparam name="T">The type of event arguments containing information about the observable event.</typeparam>
/// <example>
/// <code>
/// private readonly ObservableEventSource&lt;MyEventArgs&gt; myEventSource = new("myModule.myEvent");
///
/// public ObservableEvent&lt;MyEventArgs&gt; OnMyEvent => this.myEventSource.Event;
///
/// private Task RaiseMyEventAsync(MyEventArgs args) => this.myEventSource.NotifyObserversAsync(args);
/// </code>
/// </example>
public sealed class ObservableEventSource<T>
    where T : WebDriverBiDiEventArgs
{
    private readonly EventSourceState state = new();
    private readonly object forwardingLock = new();

    // The sources of the events that also receive what this one raises through a queue, or at the end of the session.
    // Written under the lock, replaced rather than modified, and never null.
    private ObservableEventSource<T>[] forwardingTargets = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="ObservableEventSource{T}"/> class.
    /// </summary>
    /// <param name="eventName">The name of the event.</param>
    /// <param name="maxObserverCount">
    /// The maximum number of observers that may observe the event. A value of zero (0), the default,
    /// allows an unlimited number of observers.
    /// </param>
    /// <param name="timeProvider">
    /// The <see cref="TimeProvider"/> used for time comparisons in observers, or <see langword="null"/>,
    /// the default, to use <see cref="TimeProvider.System"/>.
    /// </param>
    public ObservableEventSource(string eventName, uint maxObserverCount = 0, TimeProvider? timeProvider = null)
    {
        this.Event = new ObservableEvent<T>(eventName, maxObserverCount, timeProvider ?? TimeProvider.System, this.state);
    }

    /// <summary>
    /// Gets the event that consumers observe.
    /// </summary>
    public ObservableEvent<T> Event { get; }

    /// <summary>
    /// Gets a value indicating whether anyone observes this event, or an event it is forwarded to.
    /// </summary>
    internal bool HasAnyObservers
    {
        get
        {
            if (this.Event.CurrentObserverCount > 0)
            {
                return true;
            }

            foreach (ObservableEventSource<T> target in this.ForwardingTargets)
            {
                if (target.HasAnyObservers)
                {
                    return true;
                }
            }

            return false;
        }
    }

    private ObservableEventSource<T>[] ForwardingTargets => Interlocked.CompareExchange(ref this.forwardingTargets, null!, null!);

    /// <summary>
    /// Sets the reporter through which observer failures are reported instead of propagating to
    /// the caller: a synchronously-run observer's failure as it happens, and an asynchronously-run
    /// observer's failure after its handler has returned.
    /// </summary>
    /// <param name="reporter">The reporter callback.</param>
    /// <remarks>
    /// Observers read the reporter when they fault, so one set after observers were added still
    /// receives their failures.
    /// </remarks>
    public void SetObserverErrorReporter(Func<EventObserverErrorInfo, Task> reporter)
    {
        this.state.ObserverErrorReporter = reporter;
    }

    /// <summary>
    /// Asynchronously notifies observers when this observable event occurs. Each observer is
    /// notified independently; an exception thrown by one observer does not prevent subsequent
    /// observers from being notified.
    /// </summary>
    /// <param name="notifyData">The data of the event.</param>
    /// <returns>The task object representing the asynchronous operation.</returns>
    /// <exception cref="AggregateException">
    /// Thrown, when no observer-error reporter is installed, if multiple observer handlers throw an exception.
    /// </exception>
    /// <remarks>
    /// When an observer-error reporter is installed, as it is for every event the library creates, a failing
    /// observer reports its own failure through it, identifying itself, and this method does not throw for it.
    /// Without a reporter, a failure of a synchronously-run observer propagates to the caller: if exactly one
    /// observer throws, the original exception is rethrown; if multiple observers throw, an
    /// <see cref="AggregateException"/> containing all caught exceptions is thrown after all observers have been
    /// notified. A failure of an asynchronously-run observer never propagates to the caller.
    /// </remarks>
    public Task NotifyObserversAsync(T notifyData) => this.NotifyAnyObserversAsync(notifyData);

    /// <summary>
    /// Sets the lifetime that the event ends with, which can have ended already.
    /// </summary>
    /// <param name="lifetime">The lifetime of the event.</param>
    internal void SetLifetime(EventLifetime lifetime) => this.state.SetLifetime(lifetime);

    /// <summary>
    /// Passes every later occurrence that <see cref="EnqueueNotification"/> or <see cref="StartHandlersAsync"/> raises on to another
    /// event as well, after the observers of this one. What <see cref="NotifyObserversAsync"/> raises is not passed on.
    /// </summary>
    /// <param name="target">The source of the event to pass occurrences on to.</param>
    internal void ForwardTo(ObservableEventSource<T> target)
    {
        lock (this.forwardingLock)
        {
            Interlocked.Exchange(ref this.forwardingTargets, [.. this.forwardingTargets, target]);
        }
    }

    /// <summary>
    /// Adds an occurrence of a diagnostic event to a queue, for those who observe the event, or one it is forwarded
    /// to, at the time of this call.
    /// </summary>
    /// <param name="queue">The queue that calls the observers.</param>
    /// <param name="notifyData">The data of the event.</param>
    /// <param name="reporter">The reporter of a handler that fails for this occurrence, or <see langword="null"/> to use that of its event.</param>
    /// <param name="excludedObserverId">The ID of an observer not to call, or an empty string for none.</param>
    internal void EnqueueNotification(DiagnosticEventQueue queue, T notifyData, Func<EventObserverErrorInfo, Task>? reporter = null, string excludedObserverId = "")
    {
        List<EventObserver<T>> recipients = [];
        this.AddRecipients(recipients, excludedObserverId);
        if (recipients.Count > 0)
        {
            queue.Add(() => NotifyRecipientsAsync(recipients, notifyData, reporter));
        }
    }

    /// <summary>
    /// Notifies observers as <see cref="NotifyObserversAsync"/> does, and says whether there were any.
    /// </summary>
    /// <param name="notifyData">The data of the event.</param>
    /// <returns>A task whose result is <see langword="true"/> if there was an observer to notify; otherwise, <see langword="false"/>.</returns>
    internal async Task<bool> NotifyAnyObserversAsync(T notifyData)
    {
        // Read the observers without taking the lock. The array is replaced wholesale when the set
        // changes and never written in place, so the one read here is a stable snapshot for the whole
        // dispatch, and registration on another thread neither blocks nor is blocked by it. It arrives
        // already in notification order, so there is nothing to copy and nothing to sort per event.
        EventObserver<T>[] observersToNotify = this.Event.ObserversInCallOrder;
        if (observersToNotify.Length == 0)
        {
            return false;
        }

        // Performance optimization: if there is one and only one observer, we
        // can notify it directly. Exceptions occurring during the notification
        // should propagate properly.
        if (observersToNotify.Length == 1)
        {
            if (!this.state.IsDispatchStopped)
            {
                await observersToNotify[0].NotifyAsync(notifyData).ConfigureAwait(false);
            }

            return true;
        }

        List<Exception>? exceptions = null;
        foreach (EventObserver<T> observer in observersToNotify)
        {
            if (this.state.IsDispatchStopped)
            {
                break;
            }

            try
            {
                await observer.NotifyAsync(notifyData).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                exceptions ??= [];
                exceptions.Add(ex);
            }
        }

        if (exceptions is not null)
        {
            // A lone collected exception is rethrown via ExceptionDispatchInfo to preserve
            // the throwing handler's stack trace: rethrowing the caught object directly
            // (throw exceptions[0]) would reset the trace at this site, degrading
            // diagnostics exactly when a second observer is added (the single-observer
            // fast path above preserves the trace through the await machinery).
            //
            // Some code coverage tools do not recognize full coverage when using
            // ExceptionDispatchInfo.Throw() to throw the exception; they see a closing
            // brace as unreachable. To work around this, we can omit the braces for the
            // single-line if statement. However, this runs afoul of the coding style rules
            // for this project, which require braces for all control blocks. Therefore, we
            // disable those style rules for this block only.
#pragma warning disable IDE0011, SA1503
            if (exceptions.Count == 1)
                ExceptionDispatchInfo.Capture(exceptions[0]).Throw();
#pragma warning restore IDE0011, SA1503

            throw new AggregateException("One or more observer handlers threw an exception.", exceptions);
        }

        return true;
    }

    /// <summary>
    /// Raises an event that the end of the session causes, for the observers of this event and of those it is forwarded
    /// to. Each handler runs on the thread pool, so that one that blocks its thread holds up no other.
    /// </summary>
    /// <param name="notifyData">The data of the event.</param>
    /// <returns>A task that completes when every collector has the occurrence and every handler has been started.</returns>
    internal async Task StartHandlersAsync(T notifyData)
    {
        List<EventObserver<T>> recipients = [];
        this.AddRecipients(recipients, string.Empty);
        foreach (EventObserver<T> recipient in recipients)
        {
            if (recipient.Priority == EventObserverPriority.DataCollectorObserverPriority)
            {
                // Its filter is the user's code. The handlers that follow rely on the occurrence having been collected.
                await Task.Run(() => NotifyRecipientsAsync([recipient], notifyData, null)).ConfigureAwait(false);
            }
            else
            {
                await recipient.StartHandlerAsync(notifyData).ConfigureAwait(false);
            }
        }
    }

    private static async Task NotifyRecipientsAsync(List<EventObserver<T>> recipients, T notifyData, Func<EventObserverErrorInfo, Task>? reporter)
    {
        foreach (EventObserver<T> recipient in recipients)
        {
            try
            {
                await recipient.NotifyAsync(notifyData, reporter).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Only reporting the handler's failure can throw, if its exception has a Message property that does.
            }
        }
    }

    private void AddRecipients(List<EventObserver<T>> recipients, string excludedObserverId)
    {
        foreach (EventObserver<T> observer in this.Event.ObserversInCallOrder)
        {
            if (observer.Id != excludedObserverId)
            {
                recipients.Add(observer);
            }
        }

        foreach (ObservableEventSource<T> target in this.ForwardingTargets)
        {
            target.AddRecipients(recipients, excludedObserverId);
        }
    }
}
