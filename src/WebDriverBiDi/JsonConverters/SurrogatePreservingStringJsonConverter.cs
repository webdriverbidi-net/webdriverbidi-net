// <copyright file="SurrogatePreservingStringJsonConverter.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.JsonConverters;

using System.Text.Json;
using System.Text.Json.Serialization;
using WebDriverBiDi.Internal;

/// <summary>
/// Reads strings, keeping a surrogate that is not part of a pair. <see cref="SurrogatePreservingJavaScriptEncoder"/>
/// does the same for strings that are written.
/// </summary>
/// <remarks>
/// System.Text.Json decodes the names of an object's properties, and the keys of a dictionary, without a converter,
/// so those of a type that has no converter of its own must be valid Unicode.
/// </remarks>
internal class SurrogatePreservingStringJsonConverter : JsonConverter<string>
{
    /// <inheritdoc/>
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return JsonStringDecoder.GetString(ref reader);
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value);
    }

    /// <inheritdoc/>
    public override void WriteAsPropertyName(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        // The base method finds the built-in converter by reflection, which fails under native AOT.
        writer.WritePropertyName(value);
    }
}
