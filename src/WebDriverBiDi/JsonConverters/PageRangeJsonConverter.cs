// <copyright file="PageRangeJsonConverter.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.JsonConverters;

using System.Text.Json;
using System.Text.Json.Serialization;
using WebDriverBiDi.BrowsingContext;

/// <summary>
/// A write-only converter that serializes a <see cref="PageRange"/> as the JSON string or number it holds.
/// </summary>
internal class PageRangeJsonConverter : JsonConverter<PageRange>
{
    /// <summary>
    /// Not supported. Page ranges are only ever sent to the remote end.
    /// </summary>
    /// <param name="reader">A Utf8JsonReader used to read the incoming JSON.</param>
    /// <param name="typeToConvert">The Type description of the type to convert.</param>
    /// <param name="options">The JsonSerializerOptions used for deserializing the JSON.</param>
    /// <returns>This method never returns.</returns>
    /// <exception cref="NotSupportedException">Always thrown.</exception>
    public override PageRange Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        throw new NotSupportedException("PageRangeJsonConverter does not support deserialization; page ranges are only sent.");
    }

    /// <summary>
    /// Serializes a page range to a JSON string or number.
    /// </summary>
    /// <param name="writer">A Utf8JsonWriter used to write the JSON string.</param>
    /// <param name="value">The page range to be serialized.</param>
    /// <param name="options">The JsonSerializerOptions used for serializing the object.</param>
    public override void Write(Utf8JsonWriter writer, PageRange value, JsonSerializerOptions options)
    {
        value.WriteTo(writer);
    }
}
