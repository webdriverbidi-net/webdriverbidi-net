// <copyright file="EventDataCollector{T}.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi;

using System.Threading.Channels;

/// <summary>
/// Specialized observer of an event that collects event data each time the event is raised,
/// for on-demand batch inspection or async streaming rather than immediate per-event reaction.
/// </summary>
/// <typeparam name="T">The type of event arguments containing information about the observable event.</typeparam>
/// <remarks>
/// <para>
/// Use <see cref="EventDataCollector{T}"/> when you want to accumulate event data and examine it
/// at a convenient point in your code. Use <see cref="TakeCollectedEventData"/> to drain all events
/// that have accumulated since the last call; the internal buffer is cleared on each drain so
/// subsequent calls return only new events. Use <see cref="Events"/> to stream events one at a
/// time via <see langword="await foreach"/>; the sequence ends when the collector is disposed, or
/// when the session is over and the event can no longer occur.
/// </para>
/// <para>
/// What was collected before the session ended can be read after it, until the collector is disposed.
/// <see cref="BiDiDriver.OnLogMessage"/> and <see cref="BiDiDriver.OnEventHandlerErrorOccurred"/> can
/// occur after the session, so for them the sequence ends only when the collector is disposed.
/// </para>
/// <para>
/// The collector counts as one observer against the event's
/// <see cref="ObservableEvent{T}.MaxObserverCount"/>. Create it through
/// <see cref="ObservableEvent{T}.AddDataCollector"/> and dispose it (or <c>await using</c> it)
/// when collection is no longer needed to avoid memory leaks.
/// </para>
/// <para>
/// <strong>Thread Safety:</strong>
/// All public members are thread-safe. <see cref="TakeCollectedEventData"/> and <see cref="Events"/>
/// may be called concurrently with event notifications. Do not call <see cref="TakeCollectedEventData"/>
/// concurrently with <see cref="Events"/>; use one reading approach at a time.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// await using EventDataCollector&lt;BeforeRequestSentEventArgs&gt; collector =
///     driver.Network.OnBeforeRequestSent.AddDataCollector();
///
/// await driver.BrowsingContext.NavigateAsync(navParams);
///
/// IReadOnlyList&lt;BeforeRequestSentEventArgs&gt; requests = collector.TakeCollectedEventData();
/// Console.WriteLine($"Page made {requests.Count} network requests");
/// </code>
/// </example>
public sealed class EventDataCollector<T> : IDisposable, IAsyncDisposable
    where T : WebDriverBiDiEventArgs
{
    private readonly Channel<T> channel;
    private readonly EventObserver<T> observer;
    private readonly Func<T, bool>? filter;
    private readonly CancellationTokenRegistration endedRegistration;
    private int isDisposedFlag;

    /// <summary>
    /// Initializes a new instance of the <see cref="EventDataCollector{T}"/> class.
    /// </summary>
    /// <param name="observableEvent">The <see cref="ObservableEvent{T}"/> on which to collect data.</param>
    /// <param name="filter">An optional function that filters the event data captured by this collector.</param>
    /// <param name="description">The optional description of this observer.</param>
    internal EventDataCollector(ObservableEvent<T> observableEvent, Func<T, bool>? filter = null, string description = "")
    {
        this.filter = filter;

        // Not single-writer: notifications are not serialized, and an event can be raised by concurrent callers.
        this.channel = Channel.CreateUnbounded<T>(new UnboundedChannelOptions
        {
            SingleReader = false,
            SingleWriter = false,
            AllowSynchronousContinuations = false,
        });
        this.observer = observableEvent.AddDataCollectingEventObserver(this.CollectDataAsync, description);

        // What has been collected by then can still be read.
        this.endedRegistration = observableEvent.SourceState.NoMoreEventsToken.Register(() => this.channel.Writer.TryComplete());
    }

    /// <summary>
    /// Gets an <see cref="IAsyncEnumerable{T}"/> that yields each collected event as it arrives.
    /// The sequence gives out what is stored and then ends when the collector is disposed, or when the session is over
    /// and the event can no longer occur.
    /// </summary>
    public IAsyncEnumerable<T> Events => this.channel.Reader.ReadAllAsync();

    private bool IsDisposed
    {
        get => Interlocked.CompareExchange(ref this.isDisposedFlag, 0, 0) == 1;
    }

    /// <summary>
    /// Takes all event data accumulated since the last call, so that a later call does not return it again.
    /// </summary>
    /// <returns>
    /// A read-only list of all <typeparamref name="T"/> instances collected since the previous
    /// call (or since the collector was created if this is the first call). Returns an empty
    /// list when no events occurred in that interval.
    /// </returns>
    /// <exception cref="ObjectDisposedException">Thrown when calling this method after the collector is disposed.</exception>
    public IReadOnlyList<T> TakeCollectedEventData()
    {
        if (this.IsDisposed)
        {
            throw new ObjectDisposedException(this.GetType().FullName);
        }

        List<T> collected = [];
        while (this.channel.Reader.TryRead(out T? item))
        {
            collected.Add(item);
        }

        return collected.AsReadOnly();
    }

    /// <summary>
    /// Gets the string representation of this event data collector.
    /// </summary>
    /// <returns>The string representation of this event data collector.</returns>
    public override string ToString() => this.observer.ToString();

    /// <summary>
    /// Removes this data collector from its observable event and releases all resources.
    /// </summary>
    public void Dispose()
    {
        if (this.MarkDisposed())
        {
            this.endedRegistration.Dispose();
            this.observer.Dispose();
            this.channel.Writer.TryComplete();
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Asynchronously removes this data collector from its observable event and releases all resources.
    /// </summary>
    /// <returns>A <see cref="ValueTask"/> representing the asynchronous dispose operation.</returns>
    public ValueTask DisposeAsync()
    {
        this.Dispose();
        return default;
    }

    /// <summary>
    /// Reports the failure of a subscriber to whom this collector's data is passed, as a failure of this collector.
    /// </summary>
    /// <param name="exception">The exception the subscriber threw.</param>
    /// <returns>A task that represents the asynchronous operation. It never fails.</returns>
    internal Task ReportSubscriberFailureAsync(Exception exception) => this.observer.ReportSubscriberFailureAsync(exception);

    private bool MarkDisposed()
    {
        return Interlocked.Exchange(ref this.isDisposedFlag, 1) == 0;
    }

    private Task CollectDataAsync(T eventData)
    {
        if (this.filter is null || this.filter(eventData))
        {
            this.channel.Writer.TryWrite(eventData);
        }

        return Task.CompletedTask;
    }
}
