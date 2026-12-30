// <copyright file="SurrogatePreservingJavaScriptEncoder.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.JsonConverters;

using System.Buffers;
using System.Globalization;
using System.Text.Encodings.Web;

/// <summary>
/// Escapes JSON strings as <see cref="JavaScriptEncoder.Default"/> does, except that a surrogate that is not part of
/// a pair is written as its escape sequence. The default encoder replaces it with U+FFFD.
/// </summary>
/// <remarks>
/// An encoder is used because it applies to property names too, which <see cref="System.Text.Json.Utf8JsonWriter"/>
/// has no way to write already escaped. The unsafe members are those the base class declares with pointers.
/// </remarks>
internal sealed unsafe class SurrogatePreservingJavaScriptEncoder : JavaScriptEncoder
{
    /// <inheritdoc/>
    public override int MaxOutputCharactersPerInputCharacter => Default.MaxOutputCharactersPerInputCharacter;

    /// <inheritdoc/>
    public override OperationStatus Encode(ReadOnlySpan<char> source, Span<char> destination, out int charsConsumed, out int charsWritten, bool isFinalBlock = true)
    {
        charsConsumed = 0;
        charsWritten = 0;
        while (true)
        {
            int surrogateIndex = IndexOfUnpairedSurrogate(source, isFinalBlock);
            ReadOnlySpan<char> run = surrogateIndex < 0 ? source : source.Slice(0, surrogateIndex);
            OperationStatus status = Default.Encode(run, destination, out int runConsumed, out int runWritten, isFinalBlock || surrogateIndex >= 0);
            charsConsumed += runConsumed;
            charsWritten += runWritten;
            if (status != OperationStatus.Done || surrogateIndex < 0)
            {
                return status;
            }

            string escape = "\\u" + ((int)source[surrogateIndex]).ToString("X4", CultureInfo.InvariantCulture);
            if (!escape.AsSpan().TryCopyTo(destination.Slice(runWritten)))
            {
                return OperationStatus.DestinationTooSmall;
            }

            charsConsumed++;
            charsWritten += escape.Length;
            source = source.Slice(surrogateIndex + 1);
            destination = destination.Slice(runWritten + escape.Length);
        }
    }

    /// <inheritdoc/>
    public override int FindFirstCharacterToEncode(char* text, int textLength) => Default.FindFirstCharacterToEncode(text, textLength);

    /// <inheritdoc/>
    public override bool TryEncodeUnicodeScalar(int unicodeScalar, char* buffer, int bufferLength, out int numberOfCharactersWritten)
    {
        return Default.TryEncodeUnicodeScalar(unicodeScalar, buffer, bufferLength, out numberOfCharactersWritten);
    }

    /// <inheritdoc/>
    public override bool WillEncode(int unicodeScalar) => Default.WillEncode(unicodeScalar);

    // In a block that is not the last, a high surrogate at the end may be completed by the next block.
    private static int IndexOfUnpairedSurrogate(ReadOnlySpan<char> text, bool isFinalBlock)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (!char.IsSurrogate(text[i]))
            {
                continue;
            }

            bool isLast = i == text.Length - 1;
            if (isLast && !isFinalBlock && char.IsHighSurrogate(text[i]))
            {
                return -1;
            }

            if (isLast || !char.IsSurrogatePair(text[i], text[i + 1]))
            {
                return i;
            }

            i++;
        }

        return -1;
    }
}
