// <copyright file="AsyncHandlerTaskMetrics.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Internal;

using System.Diagnostics.Tracing;

/// <summary>
/// Maintains a process-global count of in-flight asynchronous event handler tasks and
/// publishes changes to <see cref="WebDriverBiDiEventSource.AsyncHandlerTaskCount(int)"/>.
/// </summary>
/// <remarks>
/// A static non-generic counter is used rather than a field on <see cref="EventObserver{T}"/>,
/// because a static field on a generic type has one instance per generic instantiation and
/// would not yield a process-wide total. While something listens for the count, each change is made and
/// published under one lock, so that the values are published in the order the count takes them. Otherwise no
/// lock is taken, because every asynchronously run handler in the process would contend for it.
/// </remarks>
internal static class AsyncHandlerTaskMetrics
{
    private static readonly object PublishLock = new();
    private static int inFlightCount;

    /// <summary>
    /// Increments the in-flight counter by one and publishes the new value to
    /// <see cref="WebDriverBiDiEventSource.AsyncHandlerTaskCount(int)"/>.
    /// </summary>
    public static void IncrementInFlight()
    {
        ChangeInFlightCount(1);
    }

    /// <summary>
    /// Decrements the in-flight counter by one and publishes the new value to
    /// <see cref="WebDriverBiDiEventSource.AsyncHandlerTaskCount(int)"/>.
    /// </summary>
    public static void DecrementInFlight()
    {
        ChangeInFlightCount(-1);
    }

    private static void ChangeInFlightCount(int change)
    {
        if (!WebDriverBiDiEventSource.RaiseEvent.IsEnabled(EventLevel.Verbose, EventKeywords.None))
        {
            Interlocked.Add(ref inFlightCount, change);
            return;
        }

        lock (PublishLock)
        {
            WebDriverBiDiEventSource.RaiseEvent.AsyncHandlerTaskCount(Interlocked.Add(ref inFlightCount, change));
        }
    }
}
