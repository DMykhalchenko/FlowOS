// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Media;

namespace FlowOS.Tests.Component;

// #9972: a public page hands the browser the resized renditions, not the upload; the first-screen photo is fetched with priority.
public sealed class PublicPhotoResponsiveTests : FlowOSTestContext
{
    private const string Photo = "/media/p.aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa.bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

    [Fact]
    public void TheHeroPhoto_IsEagerHighPriority_AndOffersTheRenditionLadder()
    {
        var img = Render<PublicHero>(p => p.Add(x => x.Title, "Syntez").Add(x => x.PhotoSrc, Photo)).Find(".pub-hero-photo");

        Assert.Equal("high", img.GetAttribute("fetchpriority"));
        Assert.Null(img.GetAttribute("loading"));
        Assert.Equal($"{Photo}?variant=medium&r=2", img.GetAttribute("src"));
        Assert.Equal(MediaImage.SrcSet(Photo), img.GetAttribute("srcset"));
        Assert.StartsWith("(min-width: 48rem) 1px", img.GetAttribute("sizes"));
    }

    [Fact]
    public void TheDesktopPhoto_IsLazy_SoThePhoneNeverFetchesIt()
    {
        var img = Render<PublicDeskFrame>(p => p.Add(x => x.Title, "Syntez").Add(x => x.PhotoSrc, Photo)).Find(".pub-desk-photo-img");

        Assert.Equal("lazy", img.GetAttribute("loading"));
        Assert.Equal(MediaImage.SrcSet(Photo), img.GetAttribute("srcset"));
    }

    [Fact]
    public void AnExternalPhoto_IsLeftAsItWas_WithNoSrcset()
    {
        var img = Render<PublicHero>(p => p.Add(x => x.Title, "Syntez").Add(x => x.PhotoSrc, "https://cdn.example/a.jpg")).Find(".pub-hero-photo");

        Assert.Equal("https://cdn.example/a.jpg", img.GetAttribute("src"));
        Assert.Null(img.GetAttribute("srcset"));
    }

    [Fact]
    public void Src_DefaultsToMedium_AndAQueryOrExternalUrlGetsNoLadder()
    {
        Assert.Equal($"{Photo}?variant=large&r=2", MediaImage.Src(Photo, MediaVariant.Large));
        Assert.Equal("/media/x?variant=thumbnail", MediaImage.Src("/media/x?variant=thumbnail"));
        Assert.Null(MediaImage.SrcSet("/media/x?variant=thumbnail"));
        Assert.Null(MediaImage.SrcSet(null));
    }
}
