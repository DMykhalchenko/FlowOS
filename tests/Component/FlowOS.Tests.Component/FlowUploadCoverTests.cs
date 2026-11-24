// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components.Forms;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-G1, D52-X34, DEC-424 (boards CoverFocus, SpaceCoverFocus) — the cover's screen is the SAME free-crop screen plus a point the person taps and the two shapes the
// cover is shown in. The browser half (the tap, the ring, the previews) is the script's; here is what the control draws and what it hands back.
public sealed class FlowUploadCoverTests : FlowOSTestContext
{
    private const string CroppedBase64 = "Y3JvcHBlZA==";

    public FlowUploadCoverTests()
    {
        JSInterop.Setup<bool>("flowosCrop.begin", _ => true).SetResult(true);
        JSInterop.Setup<string>("flowosCrop.apply", _ => true).SetResult(CroppedBase64);
    }

    private IRenderedComponent<FlowUpload> RenderCover(Action<CroppedImage> onCropped, bool cover = true, string? pageLabel = null)
        => Render<FlowUpload>(p => p
            .Add(c => c.Label, "Додати фото")
            .Add(c => c.CropShape, CropShape.Free)
            .Add(c => c.CoverMode, cover)
            .Add(c => c.CoverPageLabel, pageLabel)
            .Add(c => c.OnCropped, onCropped));

    private static void Pick(IRenderedComponent<FlowUpload> cut)
        => cut.FindComponent<InputFile>().UploadFiles(
            InputFileContent.CreateFromText("the original picked bytes", "photo.jpg", contentType: "image/jpeg"));

    [Fact]
    public void TheCoverScreen_IsTheFreeCropScreenPlusThePointAndBothShapes()
    {
        var cut = RenderCover(_ => { });
        Pick(cut);

        // Everything the other photos have (D52-X34: no separate cut-down cover window) ...
        Assert.NotEmpty(cut.FindAll(".fu-ratios"));
        Assert.NotEmpty(cut.FindAll(".fu-zoom-range"));
        Assert.NotEmpty(cut.FindAll(".fu-crop-tool"));
        // ... plus the point and «як побачать».
        Assert.Equal("1", cut.Find(".fu-crop").GetAttribute("data-cover"));
        Assert.Single(cut.FindAll(".fu-crop-focus"));
        Assert.Equal(2, cut.FindAll(".fu-cover-img").Count);
        Assert.NotNull(cut.Find(".fu-cover-frame--tall"));
        Assert.NotNull(cut.Find(".fu-cover-frame--wide"));
        Assert.Contains("tap what matters", cut.Find(".fu-crop-instruction").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCoverPreview_NamesThePageOfWhoseCoverItIs()
    {
        var cut = RenderCover(_ => { }, pageLabel: "Сторінка простору");
        Pick(cut);

        Assert.Contains("Сторінка простору", cut.Find(".fu-cover").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void APhotoThatIsNotTheCover_HasNoPointAndNoPreview()
    {
        var cut = RenderCover(_ => { }, cover: false);
        Pick(cut);

        Assert.Empty(cut.FindAll(".fu-crop-focus"));
        Assert.Empty(cut.FindAll(".fu-cover"));
        Assert.Null(cut.Find(".fu-crop").GetAttribute("data-cover"));
    }

    [Fact]
    public void Confirming_TheCover_DeliversThePointTheScriptHolds()
    {
        JSInterop.Setup<string>("flowosCrop.focus", _ => true).SetResult("0.2,0.9");
        CroppedImage? received = null;
        var cut = RenderCover(image => received = image);
        Pick(cut);

        cut.Find(".fu-crop-acts .fu-trigger").Click();

        Assert.NotNull(received);
        Assert.Equal(0.2, received!.FocusX);
        Assert.Equal(0.9, received.FocusY);
    }

    [Theory]
    [InlineData("nonsense")]
    [InlineData("1,NaN")]
    [InlineData("0.5")]
    public void AnUnreadablePoint_LeavesTheCentreToStand(string raw)
    {
        JSInterop.Setup<string>("flowosCrop.focus", _ => true).SetResult(raw);
        CroppedImage? received = null;
        var cut = RenderCover(image => received = image);
        Pick(cut);

        cut.Find(".fu-crop-acts .fu-trigger").Click();

        Assert.NotNull(received);
        Assert.Null(received!.FocusX);
        Assert.Null(received.FocusY);
    }

    [Fact]
    public void ANonCoverConfirm_NeverAsksTheScriptForAPoint()
    {
        CroppedImage? received = null;
        var cut = RenderCover(image => received = image, cover: false);
        Pick(cut);

        cut.Find(".fu-crop-acts .fu-trigger").Click();

        Assert.NotNull(received);
        Assert.Null(received!.FocusX);
        Assert.DoesNotContain(JSInterop.Invocations, i => i.Identifier == "flowosCrop.focus");
    }
}
