// <copyright file="TextElements.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Input;

using System.Globalization;

/// <summary>
/// Splits text into the keys that type it: its user-perceived characters, with line breaks and tabs replaced by the
/// Enter and Tab keys, because browsers do not type them reliably as characters. The runtime's segmentation does this on .NET 5 and later; .NET
/// Framework follows older Unicode rules, which make separate characters of the zero-width joiner and what it joins,
/// the zero-width non-joiner, emoji modifiers, tag characters, each regional indicator, each letter of a Hangul
/// syllable, and a few Thai, Lao and halfwidth katakana marks, so the netstandard2.0 build joins those again.
/// </summary>
internal static class TextElements
{
#if NETSTANDARD2_0
    private const int ZeroWidthJoiner = 0x200D;
    private const int ZeroWidthNonJoiner = 0x200C;
#endif

    /// <summary>
    /// Splits text into the keys that type it.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The keys, each a character of one or more code points.</returns>
    public static List<string> Split(string text)
    {
        List<string> elements = [];

        // .NET Framework splits a CR LF pair in two, so it is made one line break first.
        TextElementEnumerator enumerator = StringInfo.GetTextElementEnumerator(text.Replace("\r\n", "\n"));
        while (enumerator.MoveNext())
        {
            elements.Add(enumerator.GetTextElement());
        }

#if NETSTANDARD2_0
        elements = Join(elements);
#endif
        return elements.ConvertAll(element => element switch
        {
            "\n" or "\r" => Keys.Enter,
            "\t" => Keys.Tab,
            _ => element,
        });
    }

#if NETSTANDARD2_0
    /// <summary>
    /// Joins the characters that older Unicode rules split out of one user-perceived character.
    /// </summary>
    /// <param name="elements">The characters, as the runtime's segmentation split them.</param>
    /// <returns>The characters, joined where they are one.</returns>
    internal static List<string> Join(IReadOnlyList<string> elements)
    {
        List<string> joined = [];
        foreach (string element in elements)
        {
            if (joined.Count > 0 && Continues(joined[joined.Count - 1], element))
            {
                joined[joined.Count - 1] += element;
            }
            else
            {
                joined.Add(element);
            }
        }

        return joined;
    }

    private static bool Continues(string previous, string next)
    {
        // Nothing extends a control character, such as a line break or a tab.
        if (char.IsControl(previous[0]))
        {
            return false;
        }

        int first = FirstCodePoint(next);

        // A joiner, a non-joiner, an emoji modifier, or a tag character extends the character before it.
        if (first == ZeroWidthJoiner || first == ZeroWidthNonJoiner || first is >= 0x1F3FB and <= 0x1F3FF || first is >= 0xE0020 and <= 0xE007F)
        {
            return true;
        }

        // So does a combining mark, which the runtime splits off only after a joiner or a non-joiner, and so do the
        // Thai and Lao vowel sign am and the halfwidth katakana sound marks, which are letters by category.
        if (IsCombiningMark(next) || first is 0x0E33 or 0x0EB3 or 0xFF9E or 0xFF9F)
        {
            return true;
        }

        if (ContinuesHangulSyllable(previous[previous.Length - 1], first))
        {
            return true;
        }

        // A joiner between two pictographs makes them one, as in a family emoji.
        if (previous[previous.Length - 1] == ZeroWidthJoiner && IsPictographic(FirstCodePoint(previous)) && IsPictographic(first))
        {
            return true;
        }

        // Regional indicators pair into flags.
        return IsRegionalIndicator(first) && previous.Length == 2 && IsRegionalIndicator(FirstCodePoint(previous));
    }

    // A syllable is leading consonants, then vowels, then trailing consonants, any of which a precomposed syllable may
    // already hold.
    private static bool ContinuesHangulSyllable(char previous, int next)
    {
        bool isPreviousSyllable = previous is >= '\uAC00' and <= '\uD7A3';
        bool endsInVowel = IsHangulVowel(previous) || (isPreviousSyllable && (previous - 0xAC00) % 28 == 0);
        if (IsHangulLeadingConsonant(previous))
        {
            return IsHangulLeadingConsonant(next) || IsHangulVowel(next) || next is >= 0xAC00 and <= 0xD7A3;
        }

        return (endsInVowel && IsHangulVowel(next))
            || ((endsInVowel || isPreviousSyllable || IsHangulTrailingConsonant(previous)) && IsHangulTrailingConsonant(next));
    }

    private static bool IsHangulLeadingConsonant(int codePoint) => codePoint is (>= 0x1100 and <= 0x115F) or (>= 0xA960 and <= 0xA97C);

    private static bool IsHangulVowel(int codePoint) => codePoint is (>= 0x1160 and <= 0x11A7) or (>= 0xD7B0 and <= 0xD7C6);

    private static bool IsHangulTrailingConsonant(int codePoint) => codePoint is (>= 0x11A8 and <= 0x11FF) or (>= 0xD7CB and <= 0xD7FB);

    private static bool IsCombiningMark(string text) => CharUnicodeInfo.GetUnicodeCategory(text, 0) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;

    // Text may hold a lone surrogate, which is its own character.
    private static int FirstCodePoint(string text) => char.IsSurrogatePair(text, 0) ? char.ConvertToUtf32(text, 0) : text[0];

    // Extended_Pictographic from Unicode's emoji data, compacted into ranges; it only decides whether a joiner joins.
    private static bool IsPictographic(int codePoint) => codePoint is 0x00A9 or 0x00AE or 0x203C or 0x2049 or 0x2122 or 0x2139
        or (>= 0x2194 and <= 0x21AA) or (>= 0x231A and <= 0x23FF) or 0x24C2 or (>= 0x25AA and <= 0x25FE) or (>= 0x2600 and <= 0x27BF)
        or 0x2934 or 0x2935 or (>= 0x2B05 and <= 0x2B55) or 0x3030 or 0x303D or 0x3297 or 0x3299
        or (>= 0x1F000 and <= 0x1F1E5) or (>= 0x1F200 and <= 0x1F3FA) or (>= 0x1F400 and <= 0x1FAFF) or (>= 0x1FC00 and <= 0x1FFFD);

    private static bool IsRegionalIndicator(int codePoint) => codePoint is >= 0x1F1E6 and <= 0x1F1FF;
#endif
}
