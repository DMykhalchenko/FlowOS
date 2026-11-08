// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Tenants;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// #7439, DEC-259 (D23-P2): the accent of a space — a colour is saved only when the text of the key holds AA (4.5 : 1) on it.
public sealed class TenantAccentTests
{
    [Fact]
    public void EveryReadyColour_IsValid_AndShowsAtLeastAA()
    {
        Assert.Equal(6, TenantAccent.Presets.Count);

        foreach (var preset in TenantAccent.Presets)
        {
            var accent = TenantAccent.Parse(preset.Hex);

            Assert.True(accent.Ratio >= TenantAccent.MinimumContrast, $"{preset.Key} {preset.Hex} is {accent.Ratio:0.00}");
            Assert.True(accent.IsPreset);
        }
    }

    [Fact]
    public void TheDefaultColour_IsTheOlive_WhichTheBoardShowsAs4_8()
    {
        Assert.Equal("#58733a", TenantAccent.Default.Hex);
        Assert.Equal(TenantAccent.LightInk, TenantAccent.Default.InkHex);
        Assert.Equal(4.8, Math.Round(TenantAccent.Default.Ratio, 1));
    }

    [Fact]
    public void Contrast_OfBlackOnWhite_IsTheWcagMaximum()
    {
        Assert.Equal(21d, TenantAccent.Contrast("#000000", "#ffffff"), 6);
    }

    [Fact]
    public void ACustomColourUnderAA_IsRefusedWithTheRatio()   // the first terracotta of the board: 3.9 on the light ink, 4.2 on the dark one
    {
        var error = Assert.Throws<TenantAccentContrastException>(() => TenantAccent.Parse("#b5652c"));

        Assert.Equal(TenantAccent.LowContrastError, error.Message);
        Assert.InRange(error.Ratio, 1d, TenantAccent.MinimumContrast - 0.0001);
        Assert.Equal(error.Ratio, TenantAccent.RatioOf("#b5652c"), 9);
    }

    [Fact]
    public void ALightColour_IsReadWithTheDarkInk_WhenOnlyThatHoldsAA()
    {
        var accent = TenantAccent.Parse("#f2c14e");

        Assert.Equal(TenantAccent.DarkInk, accent.InkHex);
        Assert.True(accent.Ratio >= TenantAccent.MinimumContrast);
        Assert.False(accent.IsPreset);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("red")]
    [InlineData("#fff")]
    [InlineData("#12345g")]
    [InlineData("58733a")]
    public void NotAColour_IsRefusedWithItsOwnKey(string? raw)
    {
        var error = Assert.Throws<InvalidOperationException>(() => TenantAccent.Parse(raw));

        Assert.Equal(TenantAccent.InvalidError, error.Message);
    }

    [Fact]
    public void TheHex_IsStoredLowerCaseAndTrimmed()
    {
        Assert.Equal("#58733a", TenantAccent.Parse("  #58733A ").Hex);
    }

    [Fact]
    public void SetAccent_StoresTheColour_AndBlankGoesBackToNotChosen()
    {
        var tenant = Tenant.Create(TenantId.New(), "Studio A", "studio-a");
        Assert.Null(tenant.Accent);

        tenant.SetAccent("#3D5A80");
        Assert.Equal("#3d5a80", tenant.Accent!.Value.Hex);

        tenant.SetAccent("   ");
        Assert.Null(tenant.Accent);
    }

    [Fact]
    public void SetAccent_UnderAA_KeepsTheColourItHad()
    {
        var tenant = Tenant.Create(TenantId.New(), "Studio A", "studio-a");
        tenant.SetAccent("#3d5a80");

        Assert.Throws<TenantAccentContrastException>(() => tenant.SetAccent("#b5652c"));

        Assert.Equal("#3d5a80", tenant.Accent!.Value.Hex);
    }
}
