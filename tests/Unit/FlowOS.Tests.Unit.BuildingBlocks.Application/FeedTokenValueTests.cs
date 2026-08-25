// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Feeds;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Application;

public sealed class FeedTokenValueTests
{
    [Fact]
    public void From_WithThirtyTwoBytesOfEntropy_Succeeds()
    {
        // 43 base64url chars decode to exactly 32 bytes (the invariant's floor).
        var value = FeedTokenValue.From(new string('A', 43));

        Assert.Equal(new string('A', 43), value.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void From_WithNullOrWhitespace_Throws(string? raw)
    {
        // ThrowIfNullOrWhiteSpace throws ArgumentNullException for null and ArgumentException for
        // empty/whitespace — xUnit's Assert.Throws requires an exact type match, so assert the common base.
        Assert.ThrowsAny<ArgumentException>(() => FeedTokenValue.From(raw!));
    }

    [Theory]
    [InlineData("has a space")]
    [InlineData("has+plus")]
    [InlineData("has/slash")]
    public void From_WithNonUrlSafeCharacters_Throws(string raw)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => FeedTokenValue.From(raw));
        Assert.Equal("feed_token.value_not_url_safe_base64", ex.Message);
    }

    [Fact]
    public void From_DecodingToFewerThanThirtyTwoBytes_Throws()
    {
        // A short but validly-charactered url-safe base64 string — decodes to well under 32 bytes.
        var ex = Assert.Throws<InvalidOperationException>(() => FeedTokenValue.From("AAAA"));
        Assert.Equal("feed_token.value_too_short", ex.Message);
    }

    [Fact]
    public void From_IsOpaque_TwoDifferentRawValuesAreNotEqual()
    {
        // 44 chars = a whole number of 4-char base64 groups, so any letter is a valid encoding (unlike
        // 43, whose trailing partial group requires specific trailing bits to be zero).
        var a = FeedTokenValue.From(new string('A', 44));
        var b = FeedTokenValue.From(new string('B', 44));

        Assert.NotEqual(a, b);
    }
}
