// <copyright file="TextElements.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Input;

using System.Globalization;

/// <summary>
/// Splits text into the keys that type it: its user-perceived characters, with line breaks and tabs replaced by the
/// Enter and Tab keys, because browsers do not type them reliably as characters. The runtime's segmentation finds the
/// characters on .NET 5 and later. .NET Framework follows older Unicode rules, so the netstandard2.0 build applies the
/// current ones (Unicode Standard Annex #29, extended grapheme clusters) itself, as the .NET 11 runtime does.
/// </summary>
internal static class TextElements
{
#if NETSTANDARD2_0
    private const int ZeroWidthJoiner = 0x200D;
    private const int ZeroWidthNonJoiner = 0x200C;

    // The first and last code point of each range of Extended_Pictographic, from Unicode's emoji data.
    private static readonly int[] PictographicRanges =
    [
        0x00A9, 0x00A9, 0x00AE, 0x00AE, 0x203C, 0x203C, 0x2049, 0x2049, 0x2122, 0x2122, 0x2139, 0x2139,
        0x2194, 0x2199, 0x21A9, 0x21AA, 0x231A, 0x231B, 0x2328, 0x2328, 0x2388, 0x2388, 0x23CF, 0x23CF,
        0x23E9, 0x23F3, 0x23F8, 0x23FA, 0x24C2, 0x24C2, 0x25AA, 0x25AB, 0x25B6, 0x25B6, 0x25C0, 0x25C0,
        0x25FB, 0x25FE, 0x2600, 0x2605, 0x2607, 0x2612, 0x2614, 0x2685, 0x2690, 0x2705, 0x2708, 0x2712,
        0x2714, 0x2714, 0x2716, 0x2716, 0x271D, 0x271D, 0x2721, 0x2721, 0x2728, 0x2728, 0x2733, 0x2734,
        0x2744, 0x2744, 0x2747, 0x2747, 0x274C, 0x274C, 0x274E, 0x274E, 0x2753, 0x2755, 0x2757, 0x2757,
        0x2763, 0x2767, 0x2795, 0x2797, 0x27A1, 0x27A1, 0x27B0, 0x27B0, 0x27BF, 0x27BF, 0x2934, 0x2935,
        0x2B05, 0x2B07, 0x2B1B, 0x2B1C, 0x2B50, 0x2B50, 0x2B55, 0x2B55, 0x3030, 0x3030, 0x303D, 0x303D,
        0x3297, 0x3297, 0x3299, 0x3299, 0x1F000, 0x1F0FF, 0x1F10D, 0x1F10F, 0x1F12F, 0x1F12F, 0x1F16C, 0x1F171,
        0x1F17E, 0x1F17F, 0x1F18E, 0x1F18E, 0x1F191, 0x1F19A, 0x1F1AD, 0x1F1E5, 0x1F201, 0x1F20F, 0x1F21A, 0x1F21A,
        0x1F22F, 0x1F22F, 0x1F232, 0x1F23A, 0x1F23C, 0x1F23F, 0x1F249, 0x1F3FA, 0x1F400, 0x1F53D, 0x1F546, 0x1F64F,
        0x1F680, 0x1F6FF, 0x1F774, 0x1F77F, 0x1F7D5, 0x1F7FF, 0x1F80C, 0x1F80F, 0x1F848, 0x1F84F, 0x1F85A, 0x1F85F,
        0x1F888, 0x1F88F, 0x1F8AE, 0x1F8FF, 0x1F90C, 0x1F93A, 0x1F93C, 0x1F945, 0x1F947, 0x1FAFF, 0x1FC00, 0x1FFFD,
    ];
#endif

    /// <summary>
    /// Splits text into the keys that type it.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The keys, each a character of one or more code points.</returns>
    public static List<string> Split(string text)
    {
        return SplitIntoCharacters(text).ConvertAll(element => element switch
        {
            "\n" or "\r" or "\r\n" => Keys.Enter,
            "\t" => Keys.Tab,
            _ => element,
        });
    }

#if NETSTANDARD2_0
    private static List<string> SplitIntoCharacters(string text)
    {
        List<string> characters = [];
        int start = 0;
        int previous = 0;

        // The last code point that is not an extender, or that follows a joiner. It decides whether a joiner joins.
        int extended = 0;
        bool isFlagComplete = false;
        int index = 0;
        while (index < text.Length)
        {
            int current = char.IsSurrogatePair(text, index) ? char.ConvertToUtf32(text, index) : text[index];
            bool continues = index > start && Continues(previous, extended, isFlagComplete, current);
            if (index > start && !continues)
            {
                characters.Add(text.Substring(start, index - start));
                start = index;
            }

            isFlagComplete = continues && IsRegionalIndicator(previous) && IsRegionalIndicator(current);
            if (!continues || !IsExtender(current) || previous == ZeroWidthJoiner)
            {
                extended = current;
            }

            previous = current;
            index += current > char.MaxValue ? 2 : 1;
        }

        if (index > start)
        {
            characters.Add(text.Substring(start));
        }

        return characters;
    }

    private static bool Continues(int previous, int extended, bool isFlagComplete, int next)
    {
        if (previous == '\r' && next == '\n')
        {
            return true;
        }

        // Nothing else extends a control or format character, and neither extends anything.
        if (IsControl(previous) || IsControl(next))
        {
            return false;
        }

        if (IsExtender(next) || IsSpacingMark(next) || IsPrepended(previous) || ContinuesHangulSyllable(previous, next))
        {
            return true;
        }

        // A joiner between two pictographs makes them one, as in a family emoji.
        if (previous == ZeroWidthJoiner)
        {
            return IsPictographic(extended) && IsPictographic(next);
        }

        // Regional indicators pair into flags.
        return IsRegionalIndicator(previous) && IsRegionalIndicator(next) && !isFlagComplete;
    }

    // A syllable is leading consonants, then vowels, then trailing consonants, any of which a precomposed syllable may
    // already hold.
    private static bool ContinuesHangulSyllable(int previous, int next)
    {
        bool isPreviousSyllable = IsHangulSyllable(previous);
        bool endsInVowel = IsHangulVowel(previous) || (isPreviousSyllable && (previous - 0xAC00) % 28 == 0);
        if (IsHangulLeadingConsonant(previous))
        {
            return IsHangulLeadingConsonant(next) || IsHangulVowel(next) || IsHangulSyllable(next);
        }

        return (endsInVowel && IsHangulVowel(next))
            || ((endsInVowel || isPreviousSyllable || IsHangulTrailingConsonant(previous)) && IsHangulTrailingConsonant(next));
    }

    private static bool IsHangulSyllable(int codePoint) => codePoint is >= 0xAC00 and <= 0xD7A3;

    private static bool IsHangulLeadingConsonant(int codePoint) => codePoint is (>= 0x1100 and <= 0x115F) or (>= 0xA960 and <= 0xA97C);

    // Unicode gives the vowels of the Kirat Rai script the same rule.
    private static bool IsHangulVowel(int codePoint) => codePoint is (>= 0x1160 and <= 0x11A7) or (>= 0xD7B0 and <= 0xD7C6)
        or 0x16D63 or (>= 0x16D67 and <= 0x16D6A);

    private static bool IsHangulTrailingConsonant(int codePoint) => codePoint is (>= 0x11A8 and <= 0x11FF) or (>= 0xD7CB and <= 0xD7FB);

    private static bool IsControl(int codePoint) => GetCategory(codePoint) switch
    {
        UnicodeCategory.Control or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator => true,
        UnicodeCategory.Format => !IsExtender(codePoint) && !IsPrepended(codePoint),

        // Code points that Unicode reserves for more of the same.
        UnicodeCategory.OtherNotAssigned => codePoint is 0x2065 or (>= 0xFFF0 and <= 0xFFF8) or (>= 0xE0000 and <= 0xE0FFF),
        _ => false,
    };

    // A joiner, a non-joiner, a halfwidth katakana sound mark, an emoji modifier, a tag character, a mark that takes no
    // space of its own, or a spacing mark that Unicode counts with those.
    private static bool IsExtender(int codePoint) => codePoint is ZeroWidthJoiner or ZeroWidthNonJoiner or 0xFF9E or 0xFF9F
        or (>= 0x1F3FB and <= 0x1F3FF) or (>= 0xE0020 and <= 0xE007F)
        || GetCategory(codePoint) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark
        || IsExtendingSpacingMark(codePoint);

    // The spacing marks that have Unicode's Grapheme_Extend property, such as the Bengali vowel sign aa.
    private static bool IsExtendingSpacingMark(int codePoint) =>
        codePoint is 0x09BE or 0x09D7 or 0x0B3E or 0x0B57 or 0x0BBE or 0x0BD7 or 0x0CC0 or 0x0CC2 or 0x0CC7 or 0x0CC8
            or 0x0CCA or 0x0CCB or 0x0CD5 or 0x0CD6 or 0x0D3E or 0x0D57 or 0x0DCF or 0x0DDF or 0x1715 or 0x1734
            or 0x1B35 or 0x1B3B or 0x1B3D or 0x1B43 or 0x1B44 or 0x1BAA or 0x1BF2 or 0x1BF3 or 0x302E or 0x302F
            or 0xA953 or 0xA9C0 or 0x111C0 or 0x11235 or 0x1133E or 0x1134D or 0x11357 or 0x113B8 or 0x113C2
            or 0x113C5 or (>= 0x113C7 and <= 0x113C9) or 0x113CF or 0x114B0 or 0x114BD or 0x115AF or 0x116B6
            or 0x11930 or 0x1193D or 0x11F41 or 0x16FF0 or 0x16FF1 or 0x1D165 or 0x1D166
            or (>= 0x1D16D and <= 0x1D172);

    // The Thai and Lao vowel sign am are letters by category. The marks left out, mostly Burmese and Shan vowels and
    // tones, are characters of their own.
    private static bool IsSpacingMark(int codePoint) => codePoint is 0x0E33 or 0x0EB3
        || (GetCategory(codePoint) == UnicodeCategory.SpacingCombiningMark
            && codePoint is not (0x102B or 0x102C or 0x1038 or (>= 0x1062 and <= 0x1064) or (>= 0x1067 and <= 0x106D) or 0x1083
                or (>= 0x1087 and <= 0x108C) or 0x108F or (>= 0x109A and <= 0x109C) or 0x1A61 or 0x1A63 or 0x1A64
                or 0xAA7B or 0xAA7D or 0x11720 or 0x11721));

    // A sign written before the character it belongs to, such as the Arabic number sign.
    private static bool IsPrepended(int codePoint) => codePoint is (>= 0x0600 and <= 0x0605) or 0x06DD or 0x070F or 0x0890 or 0x0891
        or 0x08E2 or 0x0D4E or 0x110BD or 0x110CD or 0x111C2 or 0x111C3 or 0x113D1 or 0x1193F or 0x11941 or 0x11A3A
        or (>= 0x11A84 and <= 0x11A89) or 0x11D46 or 0x11F02;

    private static bool IsPictographic(int codePoint)
    {
        for (int i = 0; i < PictographicRanges.Length; i += 2)
        {
            if (codePoint >= PictographicRanges[i] && codePoint <= PictographicRanges[i + 1])
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsRegionalIndicator(int codePoint) => codePoint is >= 0x1F1E6 and <= 0x1F1FF;

    private static UnicodeCategory GetCategory(int codePoint) => codePoint > char.MaxValue
        ? CharUnicodeInfo.GetUnicodeCategory(char.ConvertFromUtf32(codePoint), 0)
        : CharUnicodeInfo.GetUnicodeCategory((char)codePoint);
#else
    private static List<string> SplitIntoCharacters(string text)
    {
        List<string> characters = [];
        TextElementEnumerator enumerator = StringInfo.GetTextElementEnumerator(text);
        while (enumerator.MoveNext())
        {
            characters.Add(enumerator.GetTextElement());
        }

        return characters;
    }
#endif
}
