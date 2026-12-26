// <copyright file="CdpEventReceivedEventArgs.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium.Cdp;

using System.Text.Json.Serialization;
using WebDriverBiDi.JsonConverters;

/// <summary>
/// Object containing event data for the event raised when a CDP event is received.
/// </summary>
public record CdpEventReceivedEventArgs : WebDriverBiDiEventArgs
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CdpEventReceivedEventArgs"/> class.
    /// </summary>
    [JsonConstructor]
    internal CdpEventReceivedEventArgs()
    {
    }

    /// <summary>
    /// Gets the name of the CDP event, such as <c>Network.requestWillBeSent</c>.
    /// </summary>
    [JsonPropertyName("event")]
    [JsonRequired]
    [JsonInclude]
    public string CdpEventName { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets the parameters of the CDP event.
    /// </summary>
    /// <remarks>
    /// A number is a <see cref="long"/> or a <see cref="double"/> depending on its value, not on its type in CDP: a
    /// CDP <c>number</c> of 5 is a <see cref="long"/>. Read one with <see cref="Convert.ToDouble(object)"/> rather
    /// than a cast.
    /// </remarks>
    [JsonPropertyName("params")]
    [JsonRequired]
    [JsonInclude]
    [JsonConverter(typeof(ReceivedDataDictionaryJsonConverter))]
    public ReceivedDataDictionary CdpParameters { get; internal set; } = ReceivedDataDictionary.EmptyDictionary;

    /// <summary>
    /// Gets the ID of the CDP session that raised the event, or <see langword="null"/> if the browser reported none.
    /// </summary>
    [JsonPropertyName("session")]
    [JsonInclude]
    public string? SessionId { get; internal set; }
}
