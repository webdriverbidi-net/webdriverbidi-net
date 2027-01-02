// <copyright file="IEventLifetimeProvider.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi;

using WebDriverBiDi.Internal;

/// <summary>
/// Implemented by the host of a <see cref="Module"/> that knows when the events raised by messages end.
/// </summary>
internal interface IEventLifetimeProvider
{
    /// <summary>
    /// Gets the lifetime of the events that messages raise.
    /// </summary>
    EventLifetime MessageEventsLifetime { get; }
}
