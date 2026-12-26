// <copyright file="ScopeVariableJsonConverter.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using WebDriverBiDi.Script;

/// <summary>
/// The JSON converter for <see cref="ScopeVariable"/>, which the protocol sends either as a remote value or as an
/// object whose <c>type</c> gives the reason that there is no value.
/// </summary>
internal sealed class ScopeVariableJsonConverter : JsonConverter<ScopeVariable>
{
    /// <summary>
    /// Deserializes a JSON object to a <see cref="ScopeVariable"/>.
    /// </summary>
    /// <param name="reader">A Utf8JsonReader used to read the incoming JSON.</param>
    /// <param name="typeToConvert">The Type description of the type to convert.</param>
    /// <param name="options">The JsonSerializerOptions used for deserializing the JSON.</param>
    /// <returns>The deserialized variable.</returns>
    /// <exception cref="JsonException">Thrown when the JSON is neither a remote value nor an unavailable variable.</exception>
    public override ScopeVariable Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException($"JSON for a scope variable must be an object, but was {reader.TokenType}");
        }

        if (ReadUnavailableReason(reader) is ScopeVariableUnavailableReason reason)
        {
            reader.Skip();
            return new ScopeVariable() { UnavailableReason = reason };
        }

        JsonTypeInfo<RemoteValue> valueTypeInfo = (JsonTypeInfo<RemoteValue>)options.GetTypeInfo(typeof(RemoteValue));
        return new ScopeVariable() { Value = JsonSerializer.Deserialize(ref reader, valueTypeInfo) };
    }

    /// <summary>
    /// Serializes a <see cref="ScopeVariable"/>. This is not supported, because the type is only received.
    /// </summary>
    /// <param name="writer">A Utf8JsonWriter used to write the JSON string.</param>
    /// <param name="value">The variable to be serialized.</param>
    /// <param name="options">The JsonSerializerOptions used for serializing the object.</param>
    /// <exception cref="NotSupportedException">Always thrown.</exception>
    public override void Write(Utf8JsonWriter writer, ScopeVariable value, JsonSerializerOptions options)
    {
        throw new NotSupportedException("ScopeVariableJsonConverter does not support serialization; scope variables are only received.");
    }

    // The reader is a struct, so reading ahead with this copy leaves the caller's where it was.
    private static ScopeVariableUnavailableReason? ReadUnavailableReason(Utf8JsonReader reader)
    {
        reader.Read();
        while (reader.TokenType == JsonTokenType.PropertyName)
        {
            bool isTypeProperty = reader.ValueTextEquals("type"u8);
            reader.Read();
            if (isTypeProperty)
            {
                string? type = reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
                return type switch
                {
                    "missingArguments" => ScopeVariableUnavailableReason.MissingArguments,
                    "optimizedOut" => ScopeVariableUnavailableReason.OptimizedOut,
                    "uninitialized" => ScopeVariableUnavailableReason.Uninitialized,
                    _ => null,
                };
            }

            reader.Skip();
            reader.Read();
        }

        return null;
    }
}
