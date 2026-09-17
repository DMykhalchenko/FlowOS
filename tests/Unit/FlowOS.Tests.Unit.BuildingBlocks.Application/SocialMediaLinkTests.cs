using FlowOS.BuildingBlocks.Domain.Contact;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Application;

public sealed class SocialMediaLinkTests
{
    [Theory]
    [InlineData("https://instagram.com/someone", "https://instagram.com/someone")]
    [InlineData("  http://example.com/profile  ", "http://example.com/profile")]
    public void TryCreate_AcceptsWellFormedAbsoluteUrl(string input, string expected)
    {
        Assert.True(SocialMediaLink.TryCreate(input, out var link));
        Assert.Equal(expected, link.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-url")]
    [InlineData("ftp://example.com")]
    [InlineData("//example.com")]
    [InlineData("@username")]
    public void TryCreate_RejectsInvalid(string? input)
    {
        Assert.False(SocialMediaLink.TryCreate(input, out _));
    }

    [Theory]
    [InlineData("instagram.com/someone", "https://instagram.com/someone")]
    [InlineData("  www.instagram.com/someone  ", "https://www.instagram.com/someone")]
    [InlineData("t.me/someone", "https://t.me/someone")]
    public void TryCreate_NormalizesSchemeLessDomainToHttps(string input, string expected)
    {
        Assert.True(SocialMediaLink.TryCreate(input, out var link));
        Assert.Equal(expected, link.Value);
    }

    [Fact]
    public void TryCreate_RejectsOverlongValue()
    {
        var tooLong = "https://example.com/" + new string('a', 2048);
        Assert.False(SocialMediaLink.TryCreate(tooLong, out _));
    }

    [Fact]
    public void Create_ThrowsDomainErrorOnInvalid()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => SocialMediaLink.Create("not-a-url"));
        Assert.Equal("contact.social_media_link_invalid", ex.Message);
    }

    [Fact]
    public void ToString_ReturnsValue()
    {
        Assert.True(SocialMediaLink.TryCreate("https://example.com/profile", out var link));
        Assert.Equal("https://example.com/profile", link.ToString());
    }
}
