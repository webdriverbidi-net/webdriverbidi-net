// <copyright file="CdpEventReceivedEventArgs.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium.Cdp;

using System.Text.Json.Serialization;

/// <summary>
/// Object containing event data for the event raised when a CDP event is received.
/// </summary>
public record CdpEventReceivedEventArgs : WebDriverBiDiEventArgs
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CdpEventReceivedEventArgs"/> class.
    /// </summary>
    [JsonConstructor]
    public CdpEventReceivedEventArgs()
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
    /// <para>
    /// The dictionary is created from <see cref="CdpParametersJson"/> on first access.
    /// </para>
    /// <para>
    /// A number is a <see cref="long"/> or a <see cref="double"/> depending on its value, not on its type in CDP: a
    /// CDP <c>number</c> of 5 is a <see cref="long"/>. Read one with <see cref="Convert.ToDouble(object)"/> rather
    /// than a cast.
    /// </para>
    /// </remarks>
    /// <exception cref="WebDriverBiDiSerializationException">Thrown when the data contains a string that is not valid Unicode, which can only be read from <see cref="CdpParametersJson"/>.</exception>
    [JsonIgnore]
    public ReceivedDataDictionary CdpParameters => this.SerializableCdpParameters.Value;

    /// <summary>
    /// Gets the parameters of the CDP event as the UTF-8 text of a JSON object, exactly as the browser sent it.
    /// </summary>
    /// <remarks>
    /// Use this to read the data with a JSON library, which avoids creating the dictionary and keeps the full
    /// precision of numbers. The memory remains valid for as long as it is referenced.
    /// </remarks>
    [JsonIgnore]
    public ReadOnlyMemory<byte> CdpParametersJson => this.SerializableCdpParameters.Json;

    /// <summary>
    /// Gets the ID of the CDP session that raised the event, or <see langword="null"/> if the browser reported none.
    /// </summary>
    [JsonPropertyName("session")]
    [JsonInclude]
    public string? SessionId { get; internal set; }

    /// <summary>
    /// Gets or sets the parameters of the CDP event for serialization purposes.
    /// </summary>
    [JsonPropertyName("params")]
    [JsonRequired]
    [JsonInclude]
    [JsonConverter(typeof(JsonObjectPayloadJsonConverter))]
    internal JsonPayload<ReceivedDataDictionary> SerializableCdpParameters { get; set; } = JsonObjectPayloadJsonConverter.EmptyPayload;
}
