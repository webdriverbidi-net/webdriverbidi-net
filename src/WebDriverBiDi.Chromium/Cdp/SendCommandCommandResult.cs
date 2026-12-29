// <copyright file="SendCommandCommandResult.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium.Cdp;

using System.Text;
using System.Text.Json.Serialization;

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
    /// <para>
    /// The dictionary is created from <see cref="ResultJson"/> on first access.
    /// </para>
    /// <para>
    /// A number is a <see cref="long"/> or a <see cref="double"/> depending on its value, not on its type in CDP: a
    /// CDP <c>number</c> of 5 is a <see cref="long"/>. Read one with <see cref="Convert.ToDouble(object)"/> rather
    /// than a cast.
    /// </para>
    /// </remarks>
    /// <exception cref="WebDriverBiDiSerializationException">Thrown when the data contains a string that is not valid Unicode, which can only be read from <see cref="ResultJson"/>.</exception>
    [JsonIgnore]
    public ReceivedDataDictionary Result => this.SerializableResult.Value;

    /// <summary>
    /// Gets the result of the CDP command as the UTF-8 text of a JSON object, exactly as the browser sent it.
    /// </summary>
    /// <remarks>
    /// Use this to read the data with a JSON library, which avoids creating the dictionary and keeps the full
    /// precision of numbers. The memory remains valid for as long as it is referenced.
    /// </remarks>
    [JsonIgnore]
    public ReadOnlyMemory<byte> ResultJson => this.SerializableResult.Json;

    /// <summary>
    /// Gets the ID of the CDP session that handled the command, or <see langword="null"/> if the browser reported none.
    /// </summary>
    [JsonPropertyName("session")]
    [JsonInclude]
    public string? SessionId { get; internal set; }

    /// <summary>
    /// Gets or sets the result of the CDP command for serialization purposes.
    /// </summary>
    [JsonPropertyName("result")]
    [JsonRequired]
    [JsonInclude]
    [JsonConverter(typeof(JsonObjectPayloadJsonConverter))]
    internal JsonPayload<ReceivedDataDictionary> SerializableResult { get; set; } = JsonObjectPayloadJsonConverter.EmptyPayload;

    /// <summary>
    /// Prints the members of this result for <see cref="object.ToString"/>: those of the base record, the type and
    /// length of <see cref="ResultJson"/>, and <see cref="SessionId"/>.
    /// </summary>
    /// <param name="builder">The builder to print the members to.</param>
    /// <returns><see langword="true"/>, because members were printed.</returns>
    /// <remarks>
    /// <see cref="Result"/> is deliberately not printed. Reading it decodes the whole payload, only to print the name of
    /// the dictionary type, and throws when the payload contains a string that is not valid Unicode, which would make
    /// <see cref="object.ToString"/> throw.
    /// </remarks>
    protected override bool PrintMembers(StringBuilder builder)
    {
        // The base record always prints its members, so these follow a separator.
        base.PrintMembers(builder);
        builder.Append(", ResultJson = ").Append(this.ResultJson)
            .Append(", SessionId = ").Append(this.SessionId);
        return true;
    }
}
