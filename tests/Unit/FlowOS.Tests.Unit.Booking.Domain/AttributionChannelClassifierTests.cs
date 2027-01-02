// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using Xunit;

namespace FlowOS.Tests.Unit.Booking.Domain;

// #9981 — the first-touch classifier. «Organic» is the number the baseline needs: a referring host that is a search
// engine AND a link with no campaign tag of its own. The host lists are the definition, so each is pinned here.
public sealed class AttributionChannelClassifierTests
{
    private static AttributionChannel Of(string? source = null, string? medium = null, string? campaign = null, string? host = null) =>
        AttributionChannelClassifier.Classify(AttributionInfo.Capture(source, medium, campaign, null, null, host));

    [Fact]
    public void NoAttribution_IsDirect() => Assert.Equal(AttributionChannel.Direct, AttributionChannelClassifier.Classify(null));

    [Theory]
    [InlineData("google.com")]
    [InlineData("www.google.com")]
    [InlineData("www.google.com.ua")]
    [InlineData("google.de")]
    [InlineData("bing.com")]
    [InlineData("www.bing.com")]
    [InlineData("duckduckgo.com")]
    [InlineData("search.brave.com")]
    [InlineData("search.yahoo.com")]
    [InlineData("yandex.ua")]
    [InlineData("search.ukr.net")]
    [InlineData("ecosia.org")]
    [InlineData("com.google.android.googlequicksearchbox")]
    public void ASearchEngineHost_WithNoCampaignTag_IsOrganic(string host) =>
        Assert.Equal(AttributionChannel.Organic, Of(host: host));

    [Theory]
    [InlineData("notgoogle.com")]
    [InlineData("google.com.evil.example")]
    [InlineData("mybing.com")]
    [InlineData("example.org")]
    public void ASiteThatIsNotASearchEngine_IsAReferral(string host) =>
        Assert.Equal(AttributionChannel.Referral, Of(host: host));

    [Fact]
    public void ASearchEngineHost_WithACampaignTagOfItsOwn_IsTheCampaign_NotOrganic()
    {
        // The issue's rule is «a search engine AND no utm»: a paid or newsletter link that happens to come from google is not organic.
        Assert.Equal(AttributionChannel.Campaign, Of(source: "newsletter", medium: "email", host: "www.google.com"));
        Assert.Equal(AttributionChannel.Campaign, Of(campaign: "spring", host: "www.google.com"));
    }

    [Fact]
    public void AnExplicitOrganicMedium_IsOrganic() => Assert.Equal(AttributionChannel.Organic, Of(source: "google", medium: "organic"));

    [Theory]
    [InlineData("maps.google.com")]
    [InlineData("maps.apple.com")]
    [InlineData("maps.app.goo.gl")]
    public void AMapsHost_IsMaps(string host) => Assert.Equal(AttributionChannel.Maps, Of(host: host));

    [Fact]
    public void AMapsTag_IsMaps() => Assert.Equal(AttributionChannel.Maps, Of(source: "gbp", medium: "profile"));

    [Theory]
    [InlineData("l.instagram.com")]
    [InlineData("instagram.com")]
    [InlineData("www.threads.com")]
    [InlineData("l.threads.com")]
    [InlineData("threads.net")]
    [InlineData("l.facebook.com")]
    [InlineData("t.me")]
    [InlineData("web.telegram.org")]
    [InlineData("t.co")]
    public void ASocialHost_IsSocial(string host) => Assert.Equal(AttributionChannel.Social, Of(host: host));

    [Fact]
    public void TheLinkTheProfileShareOffers_IsSocial() =>
        Assert.Equal(AttributionChannel.Social, Of(source: "instagram", medium: "social", campaign: "profile"));

    [Fact]
    public void TheWidgetAndTheQrCode_AreNamedByTheirTag()
    {
        Assert.Equal(AttributionChannel.Widget, Of(source: "widget", host: "studio.example"));
        Assert.Equal(AttributionChannel.Widget, Of(medium: "widget"));
        Assert.Equal(AttributionChannel.Qr, Of(source: "qr", medium: "print"));
        Assert.Equal(AttributionChannel.Qr, Of(medium: "qr"));
    }

    // DEC-341 (#7635) — the entry-point marks land in their channels; the marked QR, widget and maps links keep theirs.
    [Fact]
    public void TheEntryPointMarks_LandInTheirChannels()
    {
        Assert.Equal(AttributionChannel.Qr, Of(source: "qr", medium: "flowos"));
        Assert.Equal(AttributionChannel.Widget, Of(source: "widget", medium: "flowos"));
        Assert.Equal(AttributionChannel.Maps, Of(source: "maps", medium: "flowos"));
        Assert.Equal(AttributionChannel.Campaign, Of(source: "link", medium: "email"));
    }

    // #14115 — the sticker of a story opens in Instagram's or Facebook's own browser, which often sends no referrer: the mark alone says it is social.
    [Fact]
    public void TheMarkOfAStory_IsSocial_AndOnlyOurOwn()
    {
        Assert.Equal(AttributionChannel.Social, Of(source: "story", medium: "flowos"));
        Assert.Equal(AttributionChannel.Campaign, Of(source: "story", medium: "email"));
    }

    // Brushka's review of #11960: a copied FlowOS address is judged by the site that sent the visitor, as before it carried the mark.
    [Fact]
    public void ACopiedFlowOSLink_PostedOnInstagram_IsSocial() =>
        Assert.Equal(AttributionChannel.Social, Of(source: "link", medium: "flowos", host: "l.instagram.com"));

    [Fact]
    public void ACopiedFlowOSLink_WithNoReferrer_IsDirect() =>
        Assert.Equal(AttributionChannel.Direct, Of(source: "link", medium: "flowos"));

    [Fact]
    public void AnyOtherTaggedLink_IsACampaign() =>
        Assert.Equal(AttributionChannel.Campaign, Of(source: "newsletter", medium: "email", campaign: "nov"));

    [Fact]
    public void TheTagIsReadCaseInsensitively() =>
        Assert.Equal(AttributionChannel.Social, Of(source: "Instagram", medium: "SOCIAL"));
}
