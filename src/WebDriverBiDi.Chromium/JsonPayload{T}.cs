// <copyright file="JsonPayload{T}.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium;

using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>
/// A received value whose content the protocol does not define, kept as its JSON text and decoded only when that is asked for.
/// </summary>
/// <typeparam name="T">The type to which the value is decoded.</typeparam>
internal sealed class JsonPayload<T>
{
    private readonly JsonConverter<T> valueConverter;
    private readonly Lazy<object?> value;

    /// <summary>
    /// Initializes a new instance of the <see cref="JsonPayload{T}"/> class.
    /// </summary>
    /// <param name="json">The UTF-8 text of a valid JSON value.</param>
    /// <param name="valueConverter">The converter that decodes the value. It must not use the serializer options, and may return null only if <typeparamref name="T"/> is nullable.</param>
    public JsonPayload(ReadOnlyMemory<byte> json, JsonConverter<T> valueConverter)
    {
        this.Json = json;
        this.valueConverter = valueConverter;

        // This mode does not cache an exception, so a value too deep for one thread's stack can still be read on another.
        this.value = new Lazy<object?>(this.DecodeValue, LazyThreadSafetyMode.PublicationOnly);
    }

    /// <summary>
    /// Gets the UTF-8 text of the JSON value.
    /// </summary>
    public ReadOnlyMemory<byte> Json { get; }

    /// <summary>
    /// Gets the value, which is decoded on first access.
    /// </summary>
    // The converter returns null only if T is nullable, so the null-forgiving operator is appropriate here.
    public T Value => (T)this.value.Value!;

    private object? DecodeValue()
    {
        // The transport has already enforced its own depth limit on this JSON.
        Utf8JsonReader reader = new(this.Json.Span, new JsonReaderOptions { MaxDepth = int.MaxValue });
        reader.Read();
        try
        {
            return this.valueConverter.Read(ref reader, typeof(T), ChromiumJsonSerializerContext.Default.Options);
        }
        catch (InvalidOperationException ex)
        {
            // JSON can escape half of a surrogate pair, which JavaScript strings may contain and .NET will not decode.
            throw new WebDriverBiDiSerializationException("The received data contains a string that is not valid Unicode, so it can only be read as JSON", ex);
        }
    }
}
