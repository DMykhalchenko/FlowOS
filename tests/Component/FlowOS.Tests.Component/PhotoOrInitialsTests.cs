// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// #13789 (D52-P7) — what stands in the mark of a space or of a person.
public sealed class PhotoOrInitialsTests : FlowOSTestContext
{
    [Fact]
    public void WithAPicture_DrawsTheSmallRendition_AndCarriesTheInitialsForAFileThatDoesNotLoad()
    {
        var img = Render<PhotoOrInitials>(p => p.Add(x => x.MediaRef, "logo.abc").Add(x => x.Initials, "ПД")).Find("img");

        Assert.StartsWith("/media/logo.abc?variant=thumbnail", img.GetAttribute("src"), StringComparison.Ordinal);
        Assert.Equal("ПД", img.GetAttribute("data-initials"));
        Assert.Equal(string.Empty, img.GetAttribute("alt"));
    }

    // D52-P12 (#13803): the light ground of the dark theme is for the logo of a space, not for the photo of a person.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheGroundOfALogo_IsAskedForByASpaceOnly(bool isSpace)
    {
        var img = Render<PhotoOrInitials>(p => p.Add(x => x.MediaRef, "logo.abc").Add(x => x.Initials, "ПД").Add(x => x.IsSpace, isSpace)).Find("img");

        Assert.Equal(isSpace, img.ClassList.Contains("space-logo"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void WithoutAPicture_DrawsTheInitials(string? mediaRef)
    {
        var cut = Render<PhotoOrInitials>(p => p.Add(x => x.MediaRef, mediaRef).Add(x => x.Initials, "ПД"));

        Assert.Empty(cut.FindAll("img"));
        Assert.Equal("ПД", cut.Markup.Trim());
    }
}
