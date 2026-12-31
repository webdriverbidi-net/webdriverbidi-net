// <copyright file="ObservableEventSource{T}.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi;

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
        this.Event = new ObservableEvent<T>(eventName, maxObserverCount, timeProvider ?? TimeProvider.System);
    }

    /// <summary>
    /// Gets the event that consumers observe.
    /// </summary>
    public ObservableEvent<T> Event { get; }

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
        this.Event.ObserverErrorReporter = reporter;
    }

    /// <inheritdoc cref="ObservableEvent{T}.NotifyObserversAsync(T)"/>
    /// <returns>The task object representing the asynchronous operation.</returns>
    public Task NotifyObserversAsync(T notifyData) => this.Event.NotifyObserversAsync(notifyData);
}
