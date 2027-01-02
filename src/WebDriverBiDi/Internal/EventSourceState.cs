// <copyright file="EventSourceState.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Internal;

/// <summary>
/// What the producer of one event has decided about it, and whether it can still occur. The event and its observers read this
/// when they need it, because the producer can change it after observers have been added.
/// </summary>
internal sealed class EventSourceState
{
    // The event's own, so that a wait can begin before the event is bound to a lifetime.
    private readonly CancellationTokenSource noMoreEventsTokenSource = new();
    private EventLifetime? lifetime;

    /// <summary>
    /// Gets or sets the reporter through which observer failures are reported instead of propagating to the caller, or
    /// <see langword="null"/> if no reporter is installed.
    /// </summary>
    public Func<EventObserverErrorInfo, Task>? ObserverErrorReporter { get; set; }

    /// <summary>
    /// Gets a value indicating whether no further handler of the event is to be called.
    /// </summary>
    public bool IsDispatchStopped => this.lifetime?.IsDispatchStopped == true;

    /// <summary>
    /// Gets a token that is canceled once the event can no longer occur, which ends every wait for it. The restriction of
    /// <see cref="EventLifetime.NoMoreEventsToken"/> applies to it.
    /// </summary>
    public CancellationToken NoMoreEventsToken => this.noMoreEventsTokenSource.Token;

    /// <summary>
    /// Sets the lifetime that the event ends with, which can have ended already.
    /// </summary>
    /// <param name="lifetime">The lifetime of the event.</param>
    public void SetLifetime(EventLifetime lifetime)
    {
        this.lifetime = lifetime;
        lifetime.NoMoreEventsToken.Register(this.noMoreEventsTokenSource.Cancel);
    }
}
