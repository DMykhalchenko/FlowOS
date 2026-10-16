using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Conversations.Domain;

// D24-Q8 — up to 2000 characters after trim, a character being a Unicode text element; a second ceiling on UTF-16.
public sealed class MessageTextTests
{
    private static string KeyOf(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\n\t ")]
    public void EmptyAfterTrim_IsRefused(string? raw)
    {
        Assert.Equal("conversations.message_empty", KeyOf(() => MessageText.Create(raw)));
    }

    // A text of only invisible characters shows nothing, so it is empty (a zero-width space, a joiner, a BOM, a word joiner).
    [Theory]
    [InlineData("\u200B")]
    [InlineData("\u200D")]
    [InlineData("\uFEFF")]
    [InlineData("\u2060")]
    [InlineData(" \u200B \u200D\uFEFF \n")]
    public void OnlyInvisibleCharacters_IsRefusedAsEmpty(string raw)
    {
        Assert.Equal("conversations.message_empty", KeyOf(() => MessageText.Create(raw)));
    }

    // A joiner inside a visible sequence is part of the text, not emptiness.
    [Fact]
    public void AJoinerNextToVisibleCharacters_IsKept()
    {
        Assert.Equal("a\u200Db", MessageText.Create("a\u200Db").Value);
    }

    [Fact]
    public void TheText_IsTrimmed()
    {
        Assert.Equal("Hi", MessageText.Create("  Hi \n").Value);
    }

    [Fact]
    public void AnAsciiTextOfExactlyTheLimit_Passes_AndOneMore_Fails()
    {
        Assert.Equal(2000, MessageText.Create(new string('a', 2000)).Value.Length);
        Assert.Equal("conversations.message_too_long", KeyOf(() => MessageText.Create(new string('a', 2001))));
    }

    // The spec test: 2000 × 👍 passes, 2001 does not. 👍 is two UTF-16 units but ONE character.
    [Fact]
    public void ThumbsUp_CountsAsOneCharacter_2000Passes_2001Fails()
    {
        var thumbs = string.Concat(Enumerable.Repeat("\U0001F44D", 2000));

        Assert.Equal(4000, thumbs.Length);
        Assert.Equal(thumbs, MessageText.Create(thumbs).Value);
        Assert.Equal("conversations.message_too_long", KeyOf(() => MessageText.Create(thumbs + "\U0001F44D")));
    }

    // A family emoji is eleven UTF-16 units and one character; ~727 of them reach 8000 units before 2000 characters.
    [Fact]
    public void FamilyEmoji_IsOneCharacter_ButTheUtf16CeilingStillApplies()
    {
        const string family = "\U0001F468\u200D\U0001F469\u200D\U0001F467\u200D\U0001F466";
        Assert.Equal(11, family.Length);

        Assert.Equal(family, MessageText.Create(family).Value);
        Assert.Equal(family.Length * 700, MessageText.Create(string.Concat(Enumerable.Repeat(family, 700))).Value.Length);
        Assert.Equal("conversations.message_too_long", KeyOf(() => MessageText.Create(string.Concat(Enumerable.Repeat(family, 728)))));
    }

    [Fact]
    public void TheUtf16Ceiling_IsExactly8000_WhateverTheCharacterCount()
    {
        const string family = "\U0001F468\u200D\U0001F469\u200D\U0001F467\u200D\U0001F466";
        var atLimit = string.Concat(Enumerable.Repeat(family, 727)) + new string('a', 3);   // 727 × 11 + 3 = 8000

        Assert.Equal(8000, atLimit.Length);
        Assert.Equal(atLimit, MessageText.Create(atLimit).Value);
        Assert.Equal("conversations.message_too_long", KeyOf(() => MessageText.Create(atLimit + "a")));
    }
}
