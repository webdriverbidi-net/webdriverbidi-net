// <copyright file="IMessageProcessingMonitor.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi;

/// <summary>
/// Implemented by the host of a <see cref="Module"/> that can say whether the processing of messages was given up.
/// </summary>
internal interface IMessageProcessingMonitor
{
    /// <summary>
    /// Gets a value indicating whether the processing of messages was given up when the session ended.
    /// </summary>
    bool IsProcessingGivenUp { get; }
}
