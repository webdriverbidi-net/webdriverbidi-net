// <copyright file="EventLifetime.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Internal;

/// <summary>
/// Describes how long a group of events can occur. It is shared by every event of the group, and ends once.
/// </summary>
internal sealed class EventLifetime
{
    // Never disposed, as it holds no timer or wait handle.
    private readonly CancellationTokenSource noMoreEventsTokenSource = new();
    private int isDispatchStoppedFlag = 0;

    /// <summary>
    /// Gets a token that is canceled once the events can no longer occur. Only code of this library may be registered on it,
    /// as the callbacks run while the owner of the lifetime may hold a lock.
    /// </summary>
    public CancellationToken NoMoreEventsToken => this.noMoreEventsTokenSource.Token;

    /// <summary>
    /// Gets a value indicating whether no further handler of the events is to be called, not even for an occurrence already
    /// being raised.
    /// </summary>
    public bool IsDispatchStopped => Interlocked.CompareExchange(ref this.isDispatchStoppedFlag, 0, 0) == 1;

    /// <summary>
    /// Keeps every handler of the events that has not been called yet from being called.
    /// </summary>
    public void StopDispatch()
    {
        Interlocked.Exchange(ref this.isDispatchStoppedFlag, 1);
    }

    /// <summary>
    /// Signals that the events can no longer occur, which ends every wait for them.
    /// </summary>
    public void SignalNoMoreEvents()
    {
        this.noMoreEventsTokenSource.Cancel();
    }
}
