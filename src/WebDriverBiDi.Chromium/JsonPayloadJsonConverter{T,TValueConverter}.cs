// <copyright file="JsonPayloadJsonConverter{T,TValueConverter}.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium;

using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>
/// The JSON converter for <see cref="JsonPayload{T}"/>, which copies the text of any JSON value.
/// </summary>
/// <typeparam name="T">The type to which the value is decoded.</typeparam>
/// <typeparam name="TValueConverter">The type of the converter that decodes the value.</typeparam>
internal class JsonPayloadJsonConverter<T, TValueConverter> : JsonConverter<JsonPayload<T>>
    where TValueConverter : JsonConverter<T>, new()
{
    /// <summary>
    /// Gets a value indicating whether the converter reads a JSON <c>null</c>, which is a value like any other here,
    /// and not the same as an absent one.
    /// </summary>
    public override bool HandleNull => true;

    /// <summary>
    /// Gets the converter that decodes the value.
    /// </summary>
    protected static TValueConverter ValueConverter { get; } = new();

    /// <summary>
    /// Copies the text of a JSON value to a <see cref="JsonPayload{T}"/>.
    /// </summary>
    /// <param name="reader">A Utf8JsonReader used to read the incoming JSON.</param>
    /// <param name="typeToConvert">The Type description of the type to convert.</param>
    /// <param name="options">The JsonSerializerOptions used for deserializing the JSON.</param>
    /// <returns>The payload containing the text of the value.</returns>
    public override JsonPayload<T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using JsonDocument document = JsonDocument.ParseValue(ref reader);
        return new JsonPayload<T>(JsonMarshal.GetRawUtf8Value(document.RootElement).ToArray(), ValueConverter);
    }

    /// <summary>
    /// Serializes a <see cref="JsonPayload{T}"/>. This is not supported, because the type is only received.
    /// </summary>
    /// <param name="writer">A Utf8JsonWriter used to write the JSON string.</param>
    /// <param name="value">The payload to be serialized.</param>
    /// <param name="options">The JsonSerializerOptions used for serializing the object.</param>
    /// <exception cref="NotSupportedException">Always thrown.</exception>
    public override void Write(Utf8JsonWriter writer, JsonPayload<T> value, JsonSerializerOptions options)
    {
        throw new NotSupportedException("JsonPayloadJsonConverter does not support serialization; JSON payloads are only received.");
    }
}
