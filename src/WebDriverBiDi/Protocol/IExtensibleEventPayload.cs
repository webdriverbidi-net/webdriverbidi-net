// <copyright file="IExtensibleEventPayload.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Protocol;

/// <summary>
/// An event payload type that captures its own extension data, because it is also nested in other payloads.
/// The transport reads the data from it rather than collecting it from the message.
/// </summary>
internal interface IExtensibleEventPayload
{
    /// <summary>
    /// Gets the extension properties received inside the payload.
    /// </summary>
    ReceivedDataDictionary AdditionalData { get; }
}
