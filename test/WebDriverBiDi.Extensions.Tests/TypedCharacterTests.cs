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

    [Theory]
    [InlineData(0x09BE, 0x09BE)]
    [InlineData(0x09D7, 0x09D7)]
    [InlineData(0x0B3E, 0x0B3E)]
    [InlineData(0x0B57, 0x0B57)]
    [InlineData(0x0BBE, 0x0BBE)]
    [InlineData(0x0BD7, 0x0BD7)]
    [InlineData(0x0CC0, 0x0CC0)]
    [InlineData(0x0CC2, 0x0CC2)]
    [InlineData(0x0CC7, 0x0CC8)]
    [InlineData(0x0CCA, 0x0CCB)]
    [InlineData(0x0CD5, 0x0CD6)]
    [InlineData(0x0D3E, 0x0D3E)]
    [InlineData(0x0D57, 0x0D57)]
    [InlineData(0x0DCF, 0x0DCF)]
    [InlineData(0x0DDF, 0x0DDF)]
    [InlineData(0x1715, 0x1715)]
    [InlineData(0x1734, 0x1734)]
    [InlineData(0x1B35, 0x1B35)]
    [InlineData(0x1B3B, 0x1B3B)]
    [InlineData(0x1B3D, 0x1B3D)]
    [InlineData(0x1B43, 0x1B44)]
    [InlineData(0x1BAA, 0x1BAA)]
    [InlineData(0x1BF2, 0x1BF3)]
    [InlineData(0x302E, 0x302F)]
    [InlineData(0xA953, 0xA953)]
    [InlineData(0xA9C0, 0xA9C0)]
    [InlineData(0x111C0, 0x111C0)]
    [InlineData(0x11235, 0x11235)]
    [InlineData(0x1133E, 0x1133E)]
    [InlineData(0x1134D, 0x1134D)]
    [InlineData(0x11357, 0x11357)]
    [InlineData(0x113B8, 0x113B8)]
    [InlineData(0x113C2, 0x113C2)]
    [InlineData(0x113C5, 0x113C5)]
    [InlineData(0x113C7, 0x113C9)]
    [InlineData(0x113CF, 0x113CF)]
    [InlineData(0x114B0, 0x114B0)]
    [InlineData(0x114BD, 0x114BD)]
    [InlineData(0x115AF, 0x115AF)]
    [InlineData(0x116B6, 0x116B6)]
    [InlineData(0x11930, 0x11930)]
    [InlineData(0x1193D, 0x1193D)]
    [InlineData(0x11F41, 0x11F41)]
    [InlineData(0x16FF0, 0x16FF1)]
    [InlineData(0x1D165, 0x1D166)]
    [InlineData(0x1D16D, 0x1D172)]
    public void SpacingMarkThatExtendsAPictographLetsAJoinerJoinIt(int first, int last)
    {
        for (int codePoint = first; codePoint <= last; codePoint++)
        {
            string character = Man + char.ConvertFromUtf32(codePoint) + Joiner + Woman;
            Assert.Equal([character], GetTypedKeys(character));
        }
    }

    [Fact]
    public void SpacingMarkThatDoesNotExtendAPictographKeepsAJoinerFromJoiningIt()
    {
        string character = Man + "\u093E" + Joiner;
        Assert.Equal([character, Woman], GetTypedKeys(character + Woman));
    }

    private static IEnumerable<string> GetTypedKeys(string text)
    {
        InputBuilder builder = new();
        builder.AddSendKeysToActiveElementAction(text);
        KeySourceActions keyboard = Assert.IsType<KeySourceActions>(Assert.Single(builder.Build()));
        return keyboard.Actions.OfType<KeyDownAction>().Select(action => action.Value);
    }
}
