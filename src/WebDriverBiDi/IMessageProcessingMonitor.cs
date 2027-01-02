// <copyright file="IMessageProcessingMonitor.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi;

/// <summary>
/// Implemented by the host of a <see cref="Module"/> that knows when the events raised by messages end.
/// </summary>
internal interface IMessageProcessingMonitor
{
    /// <summary>
    /// Gets a value indicating whether the processing of messages was given up when the session ended.
    /// </summary>
    bool IsProcessingGivenUp { get; }

    /// <summary>
    /// Gets a token that is canceled once the session is over, after which no message raises an event.
    /// </summary>
    CancellationToken MessageEventsEndedToken { get; }
}
