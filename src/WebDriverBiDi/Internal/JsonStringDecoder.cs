// <copyright file="JsonStringDecoder.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Internal;

using System.Buffers;
using System.Buffers.Text;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

/// <summary>
/// Decodes JSON strings, keeping a surrogate that is not part of a pair.
/// </summary>
/// <remarks>
/// A JavaScript string may hold such a surrogate, which JSON can carry only as an escape sequence.
/// System.Text.Json refuses to decode it, although a .NET string can hold it too.
/// </remarks>
internal static class JsonStringDecoder
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    /// Gets the string value or property name on which a reader is positioned.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <returns>The decoded string, or <see langword="null"/> if the token is a JSON <c>null</c>.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the token is not a string, or is not valid UTF-8.</exception>
    public static string? GetString(ref Utf8JsonReader reader)
    {
        if (!reader.ValueIsEscaped)
        {
            return reader.GetString();
        }

        ReadOnlySpan<byte> escapedText = reader.HasValueSequence ? reader.ValueSequence.ToArray() : reader.ValueSpan;
        return TryDecodeSurrogateEscapes(escapedText, out string? value) ? value : reader.GetString();
    }

    /// <summary>
    /// Gets the value of a JSON string.
    /// </summary>
    /// <param name="element">The element, which must be a JSON string.</param>
    /// <returns>The decoded string.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the string is not valid UTF-8.</exception>
    public static string GetString(JsonElement element)
    {
        // The raw text includes the quotation marks. GetString returns null only for a JSON null.
        ReadOnlySpan<byte> rawText = JsonMarshal.GetRawUtf8Value(element);
        return TryDecodeSurrogateEscapes(rawText.Slice(1, rawText.Length - 2), out string? value) ? value : element.GetString()!;
    }

    /// <summary>
    /// Gets the name of a JSON property.
    /// </summary>
    /// <param name="property">The property.</param>
    /// <returns>The decoded name.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the name is not valid UTF-8.</exception>
    public static string GetName(JsonProperty property)
    {
        return TryDecodeSurrogateEscapes(JsonMarshal.GetRawUtf8PropertyName(property), out string? name) ? name : property.Name;
    }

    // Fails when System.Text.Json should decode the text instead: when no surrogate is escaped, or when the text
    // is not valid UTF-8, so that the usual exception reports it.
    private static bool TryDecodeSurrogateEscapes(ReadOnlySpan<byte> escapedText, [NotNullWhen(true)] out string? value)
    {
        value = null;

        // Every surrogate is U+Dxxx. Matching other characters too is harmless, because they decode correctly.
        if (escapedText.IndexOf("\\ud"u8) < 0 && escapedText.IndexOf("\\uD"u8) < 0)
        {
            return false;
        }

        byte[] text = escapedText.ToArray();
        StringBuilder decoded = new(text.Length);
        int position = 0;
        try
        {
            while (true)
            {
                int escapeIndex = Array.IndexOf(text, (byte)'\\', position);
                int runEnd = escapeIndex < 0 ? text.Length : escapeIndex;
                decoded.Append(StrictUtf8.GetString(text, position, runEnd - position));
                if (escapeIndex < 0)
                {
                    value = decoded.ToString();
                    return true;
                }

                decoded.Append(DecodeEscape(text.AsSpan(escapeIndex + 1), out int escapeLength));
                position = escapeIndex + 1 + escapeLength;
            }
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }

    // The parser has already validated the escape sequence, whose text here follows the backslash.
    private static char DecodeEscape(ReadOnlySpan<byte> escape, out int length)
    {
        if (escape[0] == (byte)'u')
        {
            length = 5;
            Utf8Parser.TryParse(escape.Slice(1, 4), out ushort codeUnit, out _, 'x');
            return (char)codeUnit;
        }

        length = 1;
        return escape[0] switch
        {
            (byte)'b' => '\b',
            (byte)'f' => '\f',
            (byte)'n' => '\n',
            (byte)'r' => '\r',
            (byte)'t' => '\t',
            _ => (char)escape[0],
        };
    }
}
