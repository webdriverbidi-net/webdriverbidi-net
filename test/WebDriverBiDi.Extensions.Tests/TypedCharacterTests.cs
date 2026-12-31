// <copyright file="TypedCharacterTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi;

using WebDriverBiDi.Input;

// Each case gives the characters as .NET Framework's StringInfo splits them, and as one user would count them. The
// .NET Framework tests compile this file too, where the netstandard2.0 build does not use StringInfo.
public class TypedCharacterTests
{
    private const string Joiner = "‍";
    private const string Man = "\U0001F468";
    private const string Woman = "\U0001F469";
    private const string Girl = "\U0001F467";
    private const string ThumbsUp = "\U0001F44D";
    private const string MediumSkinTone = "\U0001F3FD";
    private const string BlackFlag = "\U0001F3F4";
    private const string WhiteFlagWithSelector = "\U0001F3F3️";
    private const string Rainbow = "\U0001F308";
    private const string KeycapOne = "1️⃣";

    // England's flag: a black flag followed by the tags "gbeng" and a cancel tag.
    private static readonly string[] EnglandTags = ["\U000E0067", "\U000E0062", "\U000E0065", "\U000E006E", "\U000E0067", "\U000E007F"];

    public static TheoryData<string[], string[]> FrameworkSplits => new()
    {
        { [Man, Joiner, Woman, Joiner, Girl], [Man + Joiner + Woman + Joiner + Girl] },
        { [ThumbsUp, MediumSkinTone, "!"], [ThumbsUp + MediumSkinTone, "!"] },
        { [WhiteFlagWithSelector, Joiner, Rainbow], [WhiteFlagWithSelector + Joiner + Rainbow] },
        { ["\U0001F1FA", "\U0001F1F8", "\U0001F1EC", "\U0001F1E7", "\U0001F1EB"], ["\U0001F1FA\U0001F1F8", "\U0001F1EC\U0001F1E7", "\U0001F1EB"] },
        { [BlackFlag, .. EnglandTags], [BlackFlag + string.Concat(EnglandTags)] },
        { ["क", Joiner, "ष"], ["क" + Joiner, "ष"] },
        { [Man, Joiner, "a"], [Man + Joiner, "a"] },
        { [KeycapOne, "a", "\uD83D"], [KeycapOne, "a", "\uD83D"] },

        // A Hangul syllable written as its letters, one whose last letter follows a precomposed syllable, and two in a row.
        { ["\u1112", "\u1161", "\u11AB"], ["\u1112\u1161\u11AB"] },
        { ["\uAC00", "\u11A8", "\u11A8"], ["\uAC00\u11A8\u11A8"] },
        { ["\u1100", "\u1100", "\uAC00", "\u1161"], ["\u1100\u1100\uAC00\u1161"] },
        { ["\uAC01", "\u1161"], ["\uAC01", "\u1161"] },
        { ["\u1112", "\u1161", "\u1100", "\u1161"], ["\u1112\u1161", "\u1100\u1161"] },
        { ["\u1112", "\u11AB"], ["\u1112", "\u11AB"] },

        // The Thai and Lao vowel sign am, a Persian letter with a non-joiner and a vowel sign, and a halfwidth katakana.
        { ["\u0E01", "\u0E33"], ["\u0E01\u0E33"] },
        { ["\u0E81", "\u0EB3"], ["\u0E81\u0EB3"] },
        { ["\u06CC", "\u200C", "\u062E"], ["\u06CC\u200C", "\u062E"] },
        { ["\u06CC", "\u200C", "\u064E"], ["\u06CC\u200C\u064E"] },
        { ["\uFF76", "\uFF9E", "\uFF8A", "\uFF9F"], ["\uFF76\uFF9E", "\uFF8A\uFF9F"] },

        // The Burmese greeting mingalaba, whose vowel sign aa is its own character.
        { ["\u1019", "\u1004\u103A\u1039", "\u1002", "\u101C\u102C", "\u1015\u102B"], ["\u1019", "\u1004\u103A\u1039", "\u1002", "\u101C", "\u102C", "\u1015", "\u102B"] },

        // A Devanagari spacing vowel sign, the Arabic number sign, a mark after a zero-width space, symbols that are not
        // emoji on either side of a joiner, and a doubled joiner.
        { ["\u0915\u093E"], ["\u0915\u093E"] },
        { ["\u0600", "\u0661"], ["\u0600\u0661"] },
        { ["a", "\u200B", "\u0301"], ["a", "\u200B", "\u0301"] },
        { ["\u2190", Joiner, Rainbow], ["\u2190" + Joiner, Rainbow] },
        { [Man, Joiner, "\u2715"], [Man + Joiner, "\u2715"] },
        { [Man, Joiner, Joiner, Woman], [Man + Joiner + Joiner, Woman] },
    };

    [Theory]
    [InlineData("a\nb", new[] { "a", Keys.Enter, "b" })]
    [InlineData("a\rb", new[] { "a", Keys.Enter, "b" })]
    [InlineData("a\r\nb", new[] { "a", Keys.Enter, "b" })]
    [InlineData("\r\n\r\n\n\r", new[] { Keys.Enter, Keys.Enter, Keys.Enter, Keys.Enter })]
    [InlineData("a\r\r\nb", new[] { "a", Keys.Enter, Keys.Enter, "b" })]
    [InlineData("a\tb", new[] { "a", Keys.Tab, "b" })]
    [InlineData("a\n" + MediumSkinTone, new[] { "a", Keys.Enter, MediumSkinTone })]
    [InlineData("\t" + Joiner, new[] { Keys.Tab, Joiner })]
    [InlineData("\r" + "\U000E0067", new[] { Keys.Enter, "\U000E0067" })]
    public void LineBreaksAndTabsAreTypedAsEnterAndTab(string text, string[] expected)
    {
        Assert.Equal(expected, GetTypedKeys(text));
    }

    [Theory]
    [MemberData(nameof(FrameworkSplits))]
    public void EachUserPerceivedCharacterIsTypedAsOneKey(string[] frameworkElements, string[] expected)
    {
        Assert.Equal(expected, GetTypedKeys(string.Concat(frameworkElements)));
    }

    [Theory]
    [InlineData(0x102B, 0x102C)]
    [InlineData(0x1038, 0x1038)]
    [InlineData(0x1062, 0x1064)]
    [InlineData(0x1067, 0x106D)]
    [InlineData(0x1083, 0x1083)]
    [InlineData(0x1087, 0x108C)]
    [InlineData(0x108F, 0x108F)]
    [InlineData(0x109A, 0x109C)]
    [InlineData(0x1A61, 0x1A61)]
    [InlineData(0x1A63, 0x1A64)]
    [InlineData(0xAA7B, 0xAA7B)]
    [InlineData(0xAA7D, 0xAA7D)]
    [InlineData(0x11720, 0x11721)]
    public void SpacingMarkThatIsItsOwnCharacterIsTypedAsItsOwnKey(int first, int last)
    {
        for (int codePoint = first; codePoint <= last; codePoint++)
        {
            string mark = char.ConvertFromUtf32(codePoint);
            Assert.Equal(["\u1000", mark], GetTypedKeys("\u1000" + mark));
        }
    }

    private static IEnumerable<string> GetTypedKeys(string text)
    {
        InputBuilder builder = new();
        builder.AddSendKeysToActiveElementAction(text);
        KeySourceActions keyboard = Assert.IsType<KeySourceActions>(Assert.Single(builder.Build()));
        return keyboard.Actions.OfType<KeyDownAction>().Select(action => action.Value);
    }
}
