// <copyright file="JsonObjectPayloadJsonConverter.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium;

using System.Text.Json;
using WebDriverBiDi.JsonConverters;

/// <summary>
/// The JSON converter for a <see cref="JsonPayload{T}"/> that must be a JSON object, and is decoded to a dictionary.
/// </summary>
internal sealed class JsonObjectPayloadJsonConverter : JsonPayloadJsonConverter<ReceivedDataDictionary, ReceivedDataDictionaryJsonConverter>
{
    /// <summary>
    /// Gets the payload of an empty JSON object.
    /// </summary>
    public static JsonPayload<ReceivedDataDictionary> EmptyPayload { get; } = new("{}"u8.ToArray(), new ReceivedDataDictionaryJsonConverter());

    /// <summary>
    /// Copies the text of a JSON object to a <see cref="JsonPayload{T}"/>.
    /// </summary>
    /// <param name="reader">A Utf8JsonReader used to read the incoming JSON.</param>
    /// <param name="typeToConvert">The Type description of the type to convert.</param>
    /// <param name="options">The JsonSerializerOptions used for deserializing the JSON.</param>
    /// <returns>The payload containing the text of the object.</returns>
    /// <exception cref="JsonException">Thrown when the JSON is not an object.</exception>
    public override JsonPayload<ReceivedDataDictionary> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException($"JSON for the payload must be an object, but was {reader.TokenType}");
        }

        return base.Read(ref reader, typeToConvert, options);
    }
}
