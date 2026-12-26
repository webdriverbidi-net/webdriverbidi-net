// <copyright file="SendCommandCommandResult.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium.Cdp;

using System.Text.Json.Serialization;
using WebDriverBiDi.JsonConverters;

/// <summary>
/// Result for sending a CDP command using the goog:cdp.sendCommand command.
/// </summary>
public record SendCommandCommandResult : CommandResult
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SendCommandCommandResult"/> class.
    /// </summary>
    [JsonConstructor]
    internal SendCommandCommandResult()
    {
    }

    /// <summary>
    /// Gets the result of the CDP command.
    /// </summary>
    /// <remarks>
    /// A number is a <see cref="long"/> or a <see cref="double"/> depending on its value, not on its type in CDP: a
    /// CDP <c>number</c> of 5 is a <see cref="long"/>. Read one with <see cref="Convert.ToDouble(object)"/> rather
    /// than a cast.
    /// </remarks>
    [JsonPropertyName("result")]
    [JsonRequired]
    [JsonInclude]
    [JsonConverter(typeof(ReceivedDataDictionaryJsonConverter))]
    public ReceivedDataDictionary Result { get; internal set; } = ReceivedDataDictionary.EmptyDictionary;

    /// <summary>
    /// Gets the ID of the CDP session that handled the command, or <see langword="null"/> if the browser reported none.
    /// </summary>
    [JsonPropertyName("session")]
    [JsonInclude]
    public string? SessionId { get; internal set; }
}
