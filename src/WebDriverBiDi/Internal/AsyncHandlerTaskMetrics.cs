// <copyright file="AsyncHandlerTaskMetrics.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Internal;

/// <summary>
/// Maintains a process-global count of in-flight asynchronous event handler tasks and
/// publishes changes to <see cref="WebDriverBiDiEventSource.AsyncHandlerTaskCount(int)"/>.
/// </summary>
/// <remarks>
/// A static non-generic counter is used rather than a field on <see cref="EventObserver{T}"/>,
/// because a static field on a generic type has one instance per generic instantiation and
/// would not yield a process-wide total. The count is published under the lock that guards it, so
/// that the last value published is always the current one.
/// </remarks>
internal static class AsyncHandlerTaskMetrics
{
    private static readonly object CountLock = new();
    private static int inFlightCount;

    /// <summary>
    /// Increments the in-flight counter by one and publishes the new value to
    /// <see cref="WebDriverBiDiEventSource.AsyncHandlerTaskCount(int)"/>.
    /// </summary>
    public static void IncrementInFlight()
    {
        lock (CountLock)
        {
            inFlightCount++;
            WebDriverBiDiEventSource.RaiseEvent.AsyncHandlerTaskCount(inFlightCount);
        }
    }

    /// <summary>
    /// Decrements the in-flight counter by one and publishes the new value to
    /// <see cref="WebDriverBiDiEventSource.AsyncHandlerTaskCount(int)"/>.
    /// </summary>
    public static void DecrementInFlight()
    {
        lock (CountLock)
        {
            inFlightCount--;
            WebDriverBiDiEventSource.RaiseEvent.AsyncHandlerTaskCount(inFlightCount);
        }
    }
}
