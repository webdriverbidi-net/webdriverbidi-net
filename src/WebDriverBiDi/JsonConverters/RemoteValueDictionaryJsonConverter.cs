// <copyright file="RemoteValueDictionaryJsonConverter.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.JsonConverters;

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using WebDriverBiDi.Internal;
using WebDriverBiDi.Script;

/// <summary>
/// A read-only converter that deserializes the protocol's key-value pair array
/// representation of a map or object to a <see cref="RemoteValueDictionary"/>.
/// Serialization is not supported; the type is inbound-only.
/// </summary>
public class RemoteValueDictionaryJsonConverter : JsonConverter<RemoteValueDictionary>
{
    /// <summary>
    /// Deserializes the JSON string to a RemoteValueDictionary value.
    /// </summary>
    /// <param name="reader">A Utf8JsonReader used to read the incoming JSON.</param>
    /// <param name="typeToConvert">The Type description of the type to convert.</param>
    /// <param name="options">The JsonSerializerOptions used for deserializing the JSON.</param>
    /// <returns>The deserialized RemoteValueDictionary value.</returns>
    /// <exception cref="JsonException">Thrown when the value is not an array of two-element arrays, each holding a key and a remote value.</exception>
    public override RemoteValueDictionary Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        // Walk the reader directly rather than materializing the subtree into a fresh
        // JsonDocument: the incoming payload is already backed by a parsed document, and
        // re-parsing here would copy each nested map's subtree once per nesting level. Keys and
        // values are read through the RemoteValue converter rather than by re-entering the
        // serializer; see JsonConverterUtilities.ReadNestedValue for why.
        JsonTypeInfo<RemoteValue> typeInfo = (JsonTypeInfo<RemoteValue>)options.GetTypeInfo(typeof(RemoteValue));
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            throw new JsonException($"RemoteValue for dictionary must be an array");
        }

        Dictionary<object, RemoteValue> remoteValueDictionary = new(RemoteValueKeyComparer.Instance);
        while (true)
        {
            reader.Read();
            if (reader.TokenType == JsonTokenType.EndArray)
            {
                break;
            }

            if (reader.TokenType != JsonTokenType.StartArray)
            {
                throw new JsonException($"RemoteValue array element for dictionary must be an array");
            }

            reader.Read();
            if (reader.TokenType == JsonTokenType.EndArray)
            {
                throw new JsonException($"RemoteValue array element for dictionary must be an array with exactly two elements");
            }

            object pairKey = ProcessMapKey(ref reader, typeInfo, options);

            reader.Read();
            if (reader.TokenType == JsonTokenType.EndArray)
            {
                throw new JsonException($"RemoteValue array element for dictionary must be an array with exactly two elements");
            }

            if (reader.TokenType != JsonTokenType.StartObject)
            {
                throw new JsonException($"RemoteValue array element for dictionary must have a second element (value) that is an object");
            }

            // We can use the null-forgiving operator because the token is the start of an
            // object, so the deserialization cannot yield a JSON null.
            RemoteValue pairValue = JsonConverterUtilities.ReadNestedValue(ref reader, typeInfo, options)!;

            reader.Read();
            if (reader.TokenType != JsonTokenType.EndArray)
            {
                throw new JsonException($"RemoteValue array element for dictionary must be an array with exactly two elements");
            }

            remoteValueDictionary[pairKey] = pairValue;
        }

        return new RemoteValueDictionary(remoteValueDictionary);
    }

    /// <summary>
    /// Not implemented. This converter is read-only; <see cref="RemoteValueDictionary"/> is an
    /// inbound-only type received from the browser and is never serialized.
    /// </summary>
    /// <param name="writer">A Utf8JsonWriter used to write the JSON string.</param>
    /// <param name="value">The RemoteValueDictionary value to be serialized.</param>
    /// <param name="options">The JsonSerializerOptions used for serializing the object.</param>
    /// <exception cref="NotSupportedException">Always thrown.</exception>
    public override void Write(Utf8JsonWriter writer, RemoteValueDictionary value, JsonSerializerOptions options)
    {
        throw new NotSupportedException("RemoteValueDictionaryJsonConverter does not support serialization; RemoteValueDictionary is an inbound-only type.");
    }

    private static object ProcessMapKey(ref Utf8JsonReader reader, JsonTypeInfo<RemoteValue> typeInfo, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            // The token type is already guaranteed to be a string, and
            // therefore cannot be null.
            return JsonStringDecoder.GetString(ref reader)!;
        }

        if (reader.TokenType == JsonTokenType.StartObject)
        {
            // We can use the null-forgiving operator because the token is the start of an
            // object, so the deserialization cannot yield a JSON null.
            return JsonConverterUtilities.ReadNestedValue(ref reader, typeInfo, options)!;
        }

        throw new JsonException($"RemoteValue array element for dictionary must have a first element (key) that is either a string or an object");
    }
}
