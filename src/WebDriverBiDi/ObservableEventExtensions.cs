// <copyright file="ObservableEventExtensions.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi;

/// <summary>
/// Extension methods for <see cref="ObservableEvent{T}"/>.
/// </summary>
public static class ObservableEventExtensions
{
    /// <summary>
    /// Returns an <see cref="IObservable{T}"/> adapter for this <see cref="ObservableEvent{T}"/>,
    /// enabling integration with Reactive Extensions (Rx) operators and any code that consumes
    /// the standard <see cref="IObservable{T}"/>/<see cref="IObserver{T}"/> interfaces.
    /// </summary>
    /// <typeparam name="T">The type of event arguments containing information about the observable event.</typeparam>
    /// <param name="source">The <see cref="ObservableEvent{T}"/> to adapt.</param>
    /// <returns>
    /// An <see cref="IObservable{T}"/> whose <see cref="IObservable{T}.Subscribe"/> method creates
    /// an independent channel-backed subscription for each caller. Each call to
    /// <see cref="IObservable{T}.Subscribe"/> counts as one observer against
    /// <see cref="ObservableEvent{T}.MaxObserverCount"/>.
    /// </returns>
    /// <remarks>
    /// <para>
    /// The returned <see cref="IObservable{T}"/> partially satisfies the Rx push-stream contract:
    /// <list type="bullet">
    /// <item><description>
    /// <see cref="IObserver{T}.OnNext"/> is called for each event on a background thread as items
    /// are drained from the subscription's internal channel.
    /// </description></item>
    /// <item><description>
    /// <see cref="IObserver{T}.OnCompleted"/> is called after the subscription handle returned by
    /// <see cref="IObservable{T}.Subscribe"/> is disposed, or the session is over and the event can no longer
    /// occur, once all buffered items have been delivered.
    /// </description></item>
    /// <item><description>
    /// <see cref="IObserver{T}.OnError"/> is called if <see cref="IObserver{T}.OnNext"/> throws;
    /// it is not called for exceptions thrown by other observers on the same
    /// <see cref="ObservableEvent{T}"/>.
    /// </description></item>
    /// <item><description>
    /// An exception thrown by <see cref="IObserver{T}.OnError"/> or <see cref="IObserver{T}.OnCompleted"/> is
    /// reported like the failure of an event handler.
    /// </description></item>
    /// </list>
    /// </para>
    /// <para>
    /// The subscription handle returned by <see cref="IObservable{T}.Subscribe"/> is an
    /// <see cref="ObservableEventSubscription{T}"/>. Disposing it removes the subscription from the
    /// source event, completes the internal channel, and triggers <see cref="IObserver{T}.OnCompleted"/>
    /// once the drain loop exits; its <see cref="ObservableEventSubscription{T}.CompletionTask"/> task
    /// completes when that has happened.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="source"/> is <see langword="null"/>.</exception>
    public static IObservable<T> ToObservable<T>(this ObservableEvent<T> source)
        where T : WebDriverBiDiEventArgs
    {
        if (source is null)
        {
            // Guarded here rather than left to the first use: an adapter over a null source fails at
            // Subscribe, several calls away from the mistake, and the rest of the event API -- AddObserver
            // above all -- rejects a null eagerly.
            throw new ArgumentNullException(nameof(source));
        }

        return new ObservableEventAdapter<T>(source);
    }

    /// <summary>
    /// Concrete <see cref="IObservable{T}"/> adapter for an <see cref="ObservableEvent{T}"/>.
    /// Each call to <see cref="Subscribe"/> creates an independent <see cref="EventDataCollector{T}"/>
    /// that receives its own copy of every event and drains it on a background task.
    /// </summary>
    /// <typeparam name="T">The type of event arguments containing information about the observable event.</typeparam>
    internal sealed class ObservableEventAdapter<T> : IObservable<T>
        where T : WebDriverBiDiEventArgs
    {
        private readonly ObservableEvent<T> source;

        /// <summary>
        /// Initializes a new instance of the <see cref="ObservableEventAdapter{T}"/> class.
        /// </summary>
        /// <param name="source">The <see cref="ObservableEvent{T}"/> to adapt.</param>
        internal ObservableEventAdapter(ObservableEvent<T> source)
        {
            this.source = source;
        }

        /// <summary>
        /// Subscribes an <see cref="IObserver{T}"/> to this observable event.
        /// Creates an <see cref="EventDataCollector{T}"/> that buffers every event raised on the
        /// source and drains it on a background task, calling <see cref="IObserver{T}.OnNext"/>
        /// for each item. <see cref="IObserver{T}.OnCompleted"/> is called after the returned
        /// <see cref="IDisposable"/> is disposed, or the event can no longer occur, and the drain loop exits.
        /// <see cref="IObserver{T}.OnError"/> is called if <see cref="IObserver{T}.OnNext"/> throws.
        /// </summary>
        /// <param name="observer">The observer to receive notifications.</param>
        /// <returns>
        /// An <see cref="ObservableEventSubscription{T}"/> that, when disposed, stops event delivery
        /// and triggers <see cref="IObserver{T}.OnCompleted"/>, and whose
        /// <see cref="ObservableEventSubscription{T}.CompletionTask"/> completes once delivery has ended.
        /// </returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="observer"/> is <see langword="null"/>.</exception>
        public IDisposable Subscribe(IObserver<T> observer)
        {
            if (observer is null)
            {
                // IObservable<T>.Subscribe conventionally rejects a null observer. Without this, the
                // subscription is created and counts against MaxObserverCount, and the failure surfaces
                // only when the first event is delivered: the NullReferenceException is caught by the
                // delivery loop, reported to the null observer's OnError, swallowed, and the collector
                // disposed, leaving a caller with a subscription that silently delivers nothing.
                throw new ArgumentNullException(nameof(observer));
            }

            EventDataCollector<T> collector = this.source.AddDataCollector();
            async Task CallTerminalMethodAsync(Action method)
            {
                try
                {
                    method();
                }
                catch (Exception ex)
                {
                    await collector.ReportSubscriberFailureAsync(ex).ConfigureAwait(false);
                }
            }

            Task deliveryTask = Task.Run(async () =>
            {
                try
                {
                    await foreach (T item in collector.Events.ConfigureAwait(false))
                    {
                        observer.OnNext(item);
                    }
                }
                catch (Exception ex)
                {
                    // The subscription has ended by the time the observer is told.
                    collector.Dispose();
                    await CallTerminalMethodAsync(() => observer.OnError(ex)).ConfigureAwait(false);
                    return;
                }

                // OnCompleted is invoked outside the try above so that if it throws, OnError is
                // not called after it; the Rx grammar requires OnCompleted to be terminal.
                await CallTerminalMethodAsync(observer.OnCompleted).ConfigureAwait(false);
            });
            return new ObservableEventSubscription<T>(collector, deliveryTask);
        }
    }
}
