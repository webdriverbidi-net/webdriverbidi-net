// <copyright file="ReceivedDataDictionaryJsonConverter.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.JsonConverters;

using System.Text.Json;
using System.Text.Json.Serialization;
using WebDriverBiDi.Internal;

/// <summary>
/// The JSON converter for a received object whose members the protocol does not define, such as the result of a
/// Chrome DevTools Protocol command. Apply it to a <see cref="ReceivedDataDictionary"/> property of a command result
/// or event args type.
/// </summary>
/// <remarks>
/// The values are strings, <see cref="bool"/> values, <see cref="long"/> or <see cref="double"/> numbers, nested
/// <see cref="ReceivedDataDictionary"/> objects and <see cref="ReceivedDataList"/> arrays, or <see langword="null"/>.
/// </remarks>
public class ReceivedDataDictionaryJsonConverter : JsonConverter<ReceivedDataDictionary>
{
    /// <summary>
    /// Deserializes a JSON object to a <see cref="ReceivedDataDictionary"/>.
    /// </summary>
    /// <param name="reader">A Utf8JsonReader used to read the incoming JSON.</param>
    /// <param name="typeToConvert">The Type description of the type to convert.</param>
    /// <param name="options">The JsonSerializerOptions used for deserializing the JSON.</param>
    /// <returns>The dictionary containing the members of the object.</returns>
    /// <exception cref="JsonException">Thrown when the JSON is not an object.</exception>
    public override ReceivedDataDictionary Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException($"JSON for a received data dictionary must be an object, but was {reader.TokenType}");
        }

        using JsonDocument document = JsonDocument.ParseValue(ref reader);
        return JsonConverterUtilities.ConvertIncomingObject(document.RootElement);
    }

    /// <summary>
    /// Serializes a <see cref="ReceivedDataDictionary"/>. This is not supported, because the type is only received.
    /// </summary>
    /// <param name="writer">A Utf8JsonWriter used to write the JSON string.</param>
    /// <param name="value">The dictionary to be serialized.</param>
    /// <param name="options">The JsonSerializerOptions used for serializing the object.</param>
    /// <exception cref="NotSupportedException">Always thrown.</exception>
    public override void Write(Utf8JsonWriter writer, ReceivedDataDictionary value, JsonSerializerOptions options)
    {
        throw new NotSupportedException("ReceivedDataDictionaryJsonConverter does not support serialization; a received data dictionary is never sent to the remote end");
    }
}
