// <copyright file="ResponseStatusJsonConverter.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.JsonConverters;

using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>
/// A read-only converter that deserializes the status code of a network response,
/// reading a negative value as zero. Serialization is not supported.
/// </summary>
/// <remarks>
/// The protocol defines the status code as an unsigned integer, but Chrome 159 and
/// earlier send -1 in the network.authRequired event, because they have not received
/// the response by then. Rejecting the value would discard the whole event, and leave
/// the request it describes blocked. Remove this converter when those versions no longer
/// need to be supported. See https://github.com/webdriverbidi-net/webdriverbidi-net/issues/327.
/// </remarks>
public class ResponseStatusJsonConverter : JsonConverter<ulong>
{
    /// <summary>
    /// Deserializes the JSON number to a status code.
    /// </summary>
    /// <param name="reader">A Utf8JsonReader used to read the incoming JSON.</param>
    /// <param name="typeToConvert">The Type description of the type to convert.</param>
    /// <param name="options">The JsonSerializerOptions used for deserializing the JSON.</param>
    /// <returns>The status code, or zero if the value is negative.</returns>
    public override ulong Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt64(out long value) && value < 0)
        {
            return 0;
        }

        return reader.GetUInt64();
    }

    /// <summary>
    /// Not implemented. This converter is read-only; response data is never serialized.
    /// </summary>
    /// <param name="writer">A Utf8JsonWriter used to write the JSON string.</param>
    /// <param name="value">The status code to be serialized.</param>
    /// <param name="options">The JsonSerializerOptions used for serializing the object.</param>
    /// <exception cref="NotSupportedException">Always thrown.</exception>
    public override void Write(Utf8JsonWriter writer, ulong value, JsonSerializerOptions options)
    {
        throw new NotSupportedException("ResponseStatusJsonConverter does not support serialization; response data is only received.");
    }
}
