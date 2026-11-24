// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.SEO.SocialCards;
using Microsoft.AspNetCore.Components;
using SkiaSharp;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-G1, DEC-424 (#11406 layer 3) — every surface that shows the cover crops it around the point the owner touched. The browser half
// (`cover-focus.js` turning `data-cover-focus` into `object-position`) is in CoverFocusScriptTests; here is what each surface says and the card it draws.
public sealed class CoverFocusReadersTests : FlowOSTestContext
{
    public CoverFocusReadersTests()
    {
        JSInterop.SetupVoid("Blazor._internal.domWrapper.focus", _ => true);
    }

    [Theory]
    [InlineData(0.25, 0.8, "0.25,0.8")]
    [InlineData(0, 1, "0,1")]
    [InlineData(0.123456, 0.5, "0.1235,0.5")]
    [InlineData(-3, 7, "0,1")]
    public void TheAttribute_IsAPointWithADot_WhateverTheCulture(double x, double y, string expected)
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("uk-UA");
        try
        {
            Assert.Equal(expected, CoverFocusAttribute.Format(x, y));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(0.5, 0.5)]
    [InlineData(0.5, null)]
    [InlineData(double.NaN, 0.5)]
    public void TheCentreAndWhatIsNotAPoint_DrawNoAttribute(double? x, double? y)
        => Assert.Null(CoverFocusAttribute.Format(x, y));

    [Fact]
    public void ThePhoneHero_CropsTheFirstPhotoAroundThePoint_AndNoOtherPhoto()
    {
        var cut = Render<PublicHero>(p => p
            .Add(c => c.Title, "Teacher")
            .Add(c => c.Photos, new[] { "/media/a", "/media/b" })
            .Add(c => c.PhotosLabel, "Photos")
            .Add(c => c.PhotoDotLabel, "Photo {0} of {1}")
            .Add(c => c.CoverFocusX, 0.2)
            .Add(c => c.CoverFocusY, 0.9));

        Assert.Equal("0.2,0.9", cut.Find(".pub-hero-photo").GetAttribute("data-cover-focus"));

        cut.FindAll(".pub-hero-dot")[1].Click();

        Assert.Null(cut.Find(".pub-hero-photo").GetAttribute("data-cover-focus"));
    }

    [Fact]
    public void TheDeskFrame_AndTheCatalogCard_CarryThePoint()
    {
        var desk = Render<PublicDeskFrame>(p => p
            .Add(c => c.Title, "Teacher")
            .Add(c => c.PhotoSrc, "/media/a")
            .Add(c => c.CoverFocusX, 0.1)
            .Add(c => c.CoverFocusY, 0.3));
        Assert.Equal("0.1,0.3", desk.Find(".pub-desk-photo-img").GetAttribute("data-cover-focus"));

        var card = Render<CatalogCard>(p => p
            .Add(c => c.Name, "Teacher")
            .Add(c => c.Href, "/p/teacher")
            .Add(c => c.CoverSrc, "/media/a")
            .Add(c => c.CoverFocusX, 0.7)
            .Add(c => c.CoverFocusY, 0.4));
        Assert.Equal("0.7,0.4", card.Find(".cc-photo").GetAttribute("data-cover-focus"));
    }

    [Fact]
    public void ACoverAtTheCentre_DrawsNoAttributeAtAll()
    {
        var card = Render<CatalogCard>(p => p
            .Add(c => c.Name, "Teacher")
            .Add(c => c.Href, "/p/teacher")
            .Add(c => c.CoverSrc, "/media/a"));

        Assert.Null(card.Find(".cc-photo").GetAttribute("data-cover-focus"));
    }

    private static byte[] TwoHalves()
    {
        // 600×300: the left half red, the right half blue. The card's square takes 300×300 of it.
        using var photo = new SKBitmap(600, 300);
        using (var canvas = new SKCanvas(photo))
        {
            canvas.Clear(new SKColor(200, 20, 20));
            using var blue = new SKPaint { Color = new SKColor(20, 20, 200) };
            canvas.DrawRect(300, 0, 300, 300, blue);
        }

        using var encoded = SKImage.FromBitmap(photo).Encode(SKEncodedImageFormat.Png, 100);
        return encoded.ToArray();
    }

    private static SocialCardModel Space(double x, double y) =>
        new(SocialCardKind.Space, "Простір", "Студія «Лотос»", ["вул. Сагайдачного, 12"], FocusX: x, FocusY: y);

    [Fact]
    public void TheSocialCard_CutsItsSquareAroundThePoint()
    {
        var photo = TwoHalves();

        using var left = SKBitmap.Decode(SocialCardRenderer.Render(Space(0, 0.5), photo));
        using var right = SKBitmap.Decode(SocialCardRenderer.Render(Space(1, 0.5), photo));
        using var centre = SKBitmap.Decode(SocialCardRenderer.Render(Space(0.5, 0.5), photo));

        Assert.True(left.GetPixel(992, 320).Red > 150, "a point at the left edge shows the red half");
        Assert.True(right.GetPixel(992, 320).Blue > 150, "a point at the right edge shows the blue half");
        // The old centred cut: the left of the square is red, its right is blue.
        Assert.True(centre.GetPixel(900, 320).Red > 150);
        Assert.True(centre.GetPixel(1090, 320).Blue > 150);
    }

    [Fact]
    public void TheCardKey_ChangesWithAMovedPoint_AndNotWithTheCentre()
    {
        var withPhoto = new SocialCardModel(SocialCardKind.Space, "Простір", "Студія", ["a"], "t.abc.def");

        Assert.Equal(SocialCardKey.For(withPhoto), SocialCardKey.For(withPhoto with { FocusX = 0.5, FocusY = 0.5 }));
        Assert.NotEqual(SocialCardKey.For(withPhoto), SocialCardKey.For(withPhoto with { FocusX = 0.2 }));
        Assert.NotEqual(SocialCardKey.For(withPhoto with { FocusX = 0.2 }), SocialCardKey.For(withPhoto with { FocusX = 0.3 }));
    }
}
