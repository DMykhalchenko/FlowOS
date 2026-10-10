// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Booking.Domain;

// #7249, ADR-0024 §3 — the booking widget's settings. The origin grammar is a security boundary (the
// value is written into a `frame-ancestors` header), and the colour rule is what makes "an invalid
// colour is not accepted" mechanical, so both are pinned by value rather than by shape.
public sealed class BookingWidgetSettingsTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 10, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("https://studio.example", "https://studio.example")]
    [InlineData("  https://Studio.Example/  ", "https://studio.example")]
    [InlineData("https://www.studio.example/schedule?x=1#top", "https://www.studio.example")]
    [InlineData("https://studio.example:8443/a", "https://studio.example:8443")]
    [InlineData("https://studio.example:443", "https://studio.example")]
    [InlineData("https://студія.укр", "https://xn--d1azde5dyb.xn--j1amh")]
    public void Origin_Parse_KeepsOnlyTheHttpsOrigin(string raw, string expected) =>
        Assert.Equal(expected, WidgetOrigin.Parse(raw).Value);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("studio.example")]
    [InlineData("http://studio.example")]
    [InlineData("ftp://studio.example")]
    [InlineData("https://*.studio.example")]
    [InlineData("https://localhost")]
    [InlineData("https://192.168.1.10")]
    [InlineData("https://[::1]")]
    [InlineData("https://user:pass@studio.example")]
    [InlineData("https://studio.example; script-src *")]
    [InlineData("https://studio.example\r\nX-Injected: 1")]
    [InlineData("https://studio.example https://evil.example")]
    [InlineData("https://-studio.example")]
    [InlineData("'none'")]
    public void Origin_Parse_RefusesAnythingThatIsNotAPlainHttpsHost(string? raw)
    {
        var error = Assert.Throws<InvalidOperationException>(() => WidgetOrigin.Parse(raw));
        Assert.Equal(WidgetOrigin.InvalidError, error.Message);
    }

    [Fact]
    public void Origin_Parse_NeverYieldsACharacterThatCouldEndAHeaderToken()
    {
        var origin = WidgetOrigin.Parse("https://Sub-1.Studio.Example:8443/path;x='y'").Value;

        Assert.Matches("^https://[a-z0-9.-]+(:[0-9]+)?$", origin);
    }

    [Theory]
    [InlineData("#495e30", WidgetColour.LightInk)]
    [InlineData("#3a5466", WidgetColour.LightInk)]
    [InlineData("#7a4a66", WidgetColour.LightInk)]
    [InlineData("#a04a44", WidgetColour.LightInk)]
    [InlineData("#c08a7a", WidgetColour.DarkInk)]
    [InlineData("#5d5548", WidgetColour.LightInk)]
    public void Colour_EveryCanonPreset_IsAcceptedWithTheInkTheSpecNames(string hex, string ink)
    {
        var colour = WidgetColour.Parse(hex);

        Assert.Equal(ink, colour.InkHex);
        Assert.True(WidgetColour.Contrast(colour.Hex, colour.InkHex) >= WidgetColour.MinimumContrast);
    }

    [Fact]
    public void Colour_Default_IsTheFirstCanonPreset() =>
        Assert.Equal(WidgetColour.Parse("#495e30"), WidgetColour.Default);

    // The brand green itself: 3.70:1 on the dark ink, 3.77:1 on the light one — neither reaches AA.
    [Theory]
    [InlineData("#5e7a3f")]
    [InlineData("#5E7A3F")]
    public void Colour_WhereNeitherInkReachesAa_IsRefused(string hex)
    {
        var error = Assert.Throws<InvalidOperationException>(() => WidgetColour.Parse(hex));
        Assert.Equal(WidgetColour.LowContrastError, error.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("495e30")]
    [InlineData("#495e3")]
    [InlineData("#495e300")]
    [InlineData("#49ze30")]
    [InlineData("red")]
    public void Colour_NotSixHexDigits_IsRefused(string? hex)
    {
        var error = Assert.Throws<InvalidOperationException>(() => WidgetColour.Parse(hex));
        Assert.Equal(WidgetColour.InvalidError, error.Message);
    }

    [Fact]
    public void Colour_Parse_NormalisesCase() =>
        Assert.Equal("#3a5466", WidgetColour.Parse(" #3A5466 ").Hex);

    [Fact]
    public void Create_StartsWithNoSiteTheDefaultColourAndDisciplineFirst()
    {
        var settings = BookingWidgetSettings.Create(TenantId.New(), Now);

        Assert.Empty(settings.Origins);
        Assert.Equal(WidgetColour.Default, settings.Colour);
        Assert.Equal(WidgetFirstStep.Discipline, settings.FirstStep);
    }

    [Fact]
    public void AddOrigin_Twice_IsRefusedAsADuplicate()
    {
        var settings = BookingWidgetSettings.Create(TenantId.New(), Now);
        settings.AddOrigin(WidgetOrigin.Parse("https://studio.example"), Now);

        var error = Assert.Throws<InvalidOperationException>(
            () => settings.AddOrigin(WidgetOrigin.Parse("https://STUDIO.example/page"), Now));

        Assert.Equal(BookingWidgetSettings.OriginDuplicateError, error.Message);
        Assert.Single(settings.Origins);
    }

    [Fact]
    public void AddOrigin_PastTheLimit_IsRefused()
    {
        var settings = BookingWidgetSettings.Create(TenantId.New(), Now);
        for (var i = 0; i < BookingWidgetSettings.MaxOrigins; i++)
            settings.AddOrigin(WidgetOrigin.Parse($"https://site{i}.example"), Now);

        var error = Assert.Throws<InvalidOperationException>(
            () => settings.AddOrigin(WidgetOrigin.Parse("https://one-more.example"), Now));

        Assert.Equal(BookingWidgetSettings.OriginLimitError, error.Message);
        Assert.Equal(BookingWidgetSettings.MaxOrigins, settings.Origins.Count);
    }

    [Fact]
    public void RemoveOrigin_IsIdempotentOnRepeat()
    {
        var settings = BookingWidgetSettings.Create(TenantId.New(), Now);
        var origin = WidgetOrigin.Parse("https://studio.example");
        settings.AddOrigin(origin, Now);
        var later = Now.AddMinutes(5);

        settings.RemoveOrigin(origin, later);
        settings.RemoveOrigin(origin, later.AddMinutes(5));

        Assert.Empty(settings.Origins);
        Assert.Equal(later, settings.UpdatedAt);
    }

    [Fact]
    public void SetColourAndFirstStep_ReplaceTheValue()
    {
        var settings = BookingWidgetSettings.Create(TenantId.New(), Now);

        settings.SetColour(WidgetColour.Parse("#c08a7a"), Now);
        settings.SetFirstStep(WidgetFirstStep.Teacher, Now);

        Assert.Equal("#c08a7a", settings.ColourHex);
        Assert.Equal(WidgetColour.DarkInk, settings.Colour.InkHex);
        Assert.Equal(WidgetFirstStep.Teacher, settings.FirstStep);
    }
}
