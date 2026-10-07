// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Web.Settings;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #7051 — what the SocialLinks editor asks of a value BEFORE it raises a change: each of the seven networks, with a
// valid, an invalid and an empty input. The rules themselves are the domain's (SocialLink.TryCreate); these tests pin
// that the editor's three outcomes follow them per network.
public sealed class SocialLinkInputTests
{
    [Theory]
    [InlineData(SocialNetwork.Instagram, "@maria", "https://instagram.com/maria")]
    [InlineData(SocialNetwork.Instagram, "https://www.instagram.com/maria/", "https://instagram.com/maria")]
    [InlineData(SocialNetwork.Telegram, "maria_yoga", "https://t.me/maria_yoga")]
    [InlineData(SocialNetwork.Telegram, "https://telegram.me/maria", "https://t.me/maria")]
    [InlineData(SocialNetwork.Facebook, "https://fb.com/maria.yoga", "https://facebook.com/maria.yoga")]
    [InlineData(SocialNetwork.TikTok, "@maria", "https://tiktok.com/@maria")]
    [InlineData(SocialNetwork.YouTube, "@maria", "https://youtube.com/@maria")]
    [InlineData(SocialNetwork.Viber, "https://invite.viber.com/?g2=abc", "https://invite.viber.com/?g2=abc")]
    [InlineData(SocialNetwork.Website, "https://maria.example/yoga", "https://maria.example/yoga")]
    public void ValidInput_ResolvesToTheCanonicalUrl(SocialNetwork network, string input, string expected)
    {
        var result = SocialLinkInput.Validate(network, input);

        Assert.Equal(SocialLinkInputKind.Valid, result.Kind);
        Assert.Equal(expected, result.Url);
    }

    [Theory]
    [InlineData(SocialNetwork.Instagram, "https://t.me/maria")]
    [InlineData(SocialNetwork.Telegram, "https://instagram.com/maria")]
    [InlineData(SocialNetwork.Facebook, "https://youtube.com/@maria")]
    [InlineData(SocialNetwork.TikTok, "https://facebook.com/maria")]
    [InlineData(SocialNetwork.YouTube, "https://tiktok.com/@maria")]
    [InlineData(SocialNetwork.Instagram, "not a handle!")]
    [InlineData(SocialNetwork.Telegram, "ftp://t.me/maria")]
    [InlineData(SocialNetwork.Viber, "@maria")]
    [InlineData(SocialNetwork.Viber, "javascript:alert(1)")]
    [InlineData(SocialNetwork.Website, "maria")]
    public void ForeignHostBadHandleOrBadSchemeIsInvalid(SocialNetwork network, string input)
    {
        var result = SocialLinkInput.Validate(network, input);

        Assert.Equal(SocialLinkInputKind.Invalid, result.Kind);
        Assert.Null(result.Url);
    }

    [Fact]
    public void AHandleLongerThanTheCapIsInvalid() =>
        Assert.Equal(SocialLinkInputKind.Invalid,
            SocialLinkInput.Validate(SocialNetwork.Instagram, new string('a', 65)).Kind);

    [Theory]
    [MemberData(nameof(EveryNetwork))]
    public void BlankInputIsEmptyNeverInvalid(SocialNetwork network)
    {
        Assert.Equal(SocialLinkInputKind.Empty, SocialLinkInput.Validate(network, null).Kind);
        Assert.Equal(SocialLinkInputKind.Empty, SocialLinkInput.Validate(network, string.Empty).Kind);
        Assert.Equal(SocialLinkInputKind.Empty, SocialLinkInput.Validate(network, "   ").Kind);
    }

    public static TheoryData<SocialNetwork> EveryNetwork() => [.. Enum.GetValues<SocialNetwork>()];
}
