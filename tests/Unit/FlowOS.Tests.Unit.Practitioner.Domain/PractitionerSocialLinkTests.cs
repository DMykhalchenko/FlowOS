// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.Events;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Domain;

// #5514 — the practitioner's own accounts elsewhere. The value object's whole job is that a handle and a
// URL for the same account resolve to ONE stored value, so the public page never parses anything.
public sealed class PractitionerSocialLinkTests
{
    private static PractitionerProfile MakeProfile() =>
        PractitionerProfile.Create(new PlatformActorId(Guid.NewGuid()), "Test Teacher");

    [Theory]
    [InlineData(SocialNetwork.Instagram, "@maria", "https://instagram.com/maria")]
    [InlineData(SocialNetwork.Instagram, "maria", "https://instagram.com/maria")]
    [InlineData(SocialNetwork.Telegram, "@maria", "https://t.me/maria")]
    [InlineData(SocialNetwork.Facebook, "maria.savchenko", "https://facebook.com/maria.savchenko")]
    [InlineData(SocialNetwork.TikTok, "@maria", "https://tiktok.com/@maria")]
    [InlineData(SocialNetwork.YouTube, "maria", "https://youtube.com/@maria")]
    public void Handle_ResolvesToTheNetworksCanonicalUrl(SocialNetwork network, string input, string expected)
    {
        Assert.True(PractitionerSocialLink.TryCreate(network, input, out var link));
        Assert.Equal(expected, link.Url);
        Assert.Equal(network, link.Network);
    }

    // The point of the normalization: four ways of writing the same account, one stored value. Without
    // this, two practitioners who typed the same profile differently are two different strings, and the
    // page renders whatever each of them happened to paste.
    [Theory]
    [InlineData("@maria")]
    [InlineData("maria")]
    [InlineData("https://instagram.com/maria")]
    [InlineData("https://www.instagram.com/maria/")]
    public void InstagramForms_AllCollapseToOneStoredValue(string input)
    {
        Assert.True(PractitionerSocialLink.TryCreate(SocialNetwork.Instagram, input, out var link));
        Assert.Equal("https://instagram.com/maria", link.Url);
    }

    [Theory]
    [InlineData("https://t.me/maria")]
    [InlineData("https://telegram.me/maria")]
    public void Telegram_AcceptsBothOfItsHosts(string input)
    {
        Assert.True(PractitionerSocialLink.TryCreate(SocialNetwork.Telegram, input, out var link));
        Assert.Equal("https://t.me/maria", link.Url);
    }

    // A URL that addresses more than one path segment is NOT a profile in the shape this normalization
    // models — rewriting `youtube.com/channel/UC123` into `youtube.com/@channel` would silently point the
    // row at somebody else. Kept as given instead.
    [Fact]
    public void MultiSegmentUrl_OnTheNetworksOwnHost_IsKeptAsGiven()
    {
        Assert.True(PractitionerSocialLink.TryCreate(
            SocialNetwork.YouTube, "https://youtube.com/channel/UC12345", out var link));
        Assert.Equal("https://youtube.com/channel/UC12345", link.Url);
    }

    // The row is LABELLED «Instagram» on a public page. A link that opens something else is mislabelled,
    // not lenient — so a network with its own namespace refuses a URL pointing off it.
    [Fact]
    public void HandleNetwork_RefusesAUrlOnAnotherHost()
    {
        Assert.False(PractitionerSocialLink.TryCreate(
            SocialNetwork.Instagram, "https://example.com/maria", out _));
    }

    // Viber and Сайт have no handle namespace to resolve against, so a bare word is not an address.
    [Theory]
    [InlineData(SocialNetwork.Viber)]
    [InlineData(SocialNetwork.Website)]
    public void NamespacelessNetwork_RefusesAHandle(SocialNetwork network)
        => Assert.False(PractitionerSocialLink.TryCreate(network, "maria", out _));

    [Theory]
    [InlineData(SocialNetwork.Viber, "https://viber.click/380671112233")]
    [InlineData(SocialNetwork.Website, "https://maria.example/practice")]
    public void NamespacelessNetwork_AcceptsAnAbsoluteUrlAsGiven(SocialNetwork network, string input)
    {
        Assert.True(PractitionerSocialLink.TryCreate(network, input, out var link));
        Assert.Equal(input, link.Url);
    }

    [Theory]
    [InlineData(SocialNetwork.Instagram, "")]
    [InlineData(SocialNetwork.Instagram, "   ")]
    [InlineData(SocialNetwork.Instagram, "ftp://instagram.com/maria")]
    [InlineData(SocialNetwork.Instagram, "maria savchenko")]
    [InlineData(SocialNetwork.Telegram, "@")]
    [InlineData(SocialNetwork.Website, "not a url")]
    public void UnresolvableInput_IsRefused(SocialNetwork network, string input)
        => Assert.False(PractitionerSocialLink.TryCreate(network, input, out _));

    [Fact]
    public void Create_OnUnresolvableInput_ThrowsTheDomainCode()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => PractitionerSocialLink.Create(SocialNetwork.Instagram, "maria savchenko"));
        Assert.Equal("practitioner.social_link_invalid", ex.Message);
    }

    [Fact]
    public void SetSocialLink_ReplacesTheSameNetworkRatherThanAddingASecond()
    {
        var profile = MakeProfile();

        profile.SetSocialLink(PractitionerSocialLink.Create(SocialNetwork.Instagram, "@first"));
        profile.SetSocialLink(PractitionerSocialLink.Create(SocialNetwork.Instagram, "@second"));

        var link = Assert.Single(profile.SocialLinks);
        Assert.Equal("https://instagram.com/second", link.Url);
    }

    // Canon render order is the enum's declaration order, and the aggregate holds it — so neither the
    // projection nor the editor has to define an order of its own.
    [Fact]
    public void SocialLinks_AreHeldInCanonOrder_NotInsertionOrder()
    {
        var profile = MakeProfile();

        profile.SetSocialLink(PractitionerSocialLink.Create(SocialNetwork.Website, "https://maria.example"));
        profile.SetSocialLink(PractitionerSocialLink.Create(SocialNetwork.Telegram, "@maria"));
        profile.SetSocialLink(PractitionerSocialLink.Create(SocialNetwork.Instagram, "@maria"));

        Assert.Equal(
            [SocialNetwork.Instagram, SocialNetwork.Telegram, SocialNetwork.Website],
            profile.SocialLinks.Select(l => l.Network));
    }

    [Fact]
    public void SetSocialLink_RaisesTheEvent_AndClearingDoesNot()
    {
        var profile = MakeProfile();
        profile.ClearDomainEvents();

        profile.SetSocialLink(PractitionerSocialLink.Create(SocialNetwork.Telegram, "@maria"));
        var raised = Assert.Single(profile.DomainEvents.OfType<PractitionerSocialLinkSet>());
        Assert.Equal(SocialNetwork.Telegram, raised.Network);

        profile.ClearDomainEvents();
        profile.ClearSocialLink(SocialNetwork.Telegram);

        Assert.Empty(profile.SocialLinks);
        Assert.Empty(profile.DomainEvents);
    }

    // The editor saves all seven rows every time, and most of them are legitimately empty — so clearing
    // a network that was never set has to be a no-op rather than a refusal.
    [Fact]
    public void ClearSocialLink_OnANetworkNeverSet_IsANoOp()
    {
        var profile = MakeProfile();
        profile.SetSocialLink(PractitionerSocialLink.Create(SocialNetwork.Instagram, "@maria"));

        profile.ClearSocialLink(SocialNetwork.Viber);

        Assert.Single(profile.SocialLinks);
    }

    [Fact]
    public void SetSocialLink_OnADeletedProfile_IsRefused()
    {
        var profile = MakeProfile();
        profile.Delete();

        var ex = Assert.Throws<InvalidOperationException>(
            () => profile.SetSocialLink(PractitionerSocialLink.Create(SocialNetwork.Instagram, "@maria")));
        Assert.Equal("practitioner.profile_deleted", ex.Message);
    }
}
