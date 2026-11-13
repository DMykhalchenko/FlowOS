using Bunit;
using Bunit.TestDoubles;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components.Forms;

namespace FlowOS.Tests.Component;

// #10072 — the framed photo travels to the server through the live circuit, and on a slow link that is
// the long wait: «Готово» was merely disabled and nothing said why, and a dropped link surfaced as an
// unhandled TaskCanceledException that tore the circuit down. Boards UploadUploading / UploadError.
//
// bUnit cannot measure a slow link, so what is held here is the CONTRACT around the call: while it is
// pending the sheet says so and cannot be confirmed twice, and when it fails the sheet stays open with a
// message, delivers nothing, and lets the person press «Готово» again.
public sealed class FlowUploadApplyStateTests : FlowOSTestContext
{
    private readonly JSRuntimeInvocationHandler<string> _apply;

    public FlowUploadApplyStateTests()
    {
        JSInterop.Setup<bool>("flowosCrop.begin", _ => true).SetResult(true);
        _apply = JSInterop.Setup<string>("flowosCrop.apply", _ => true);
    }

    [Fact]
    public void WhileTheFramedPhotoTravels_TheSheetSaysSo_AndTheKeyIsOff()
    {
        var cut = OpenSheet(_ => { });

        cut.Find(".fu-crop-acts button").Click();

        Assert.Equal("status", cut.Find(".fu-uploading").GetAttribute("role"));
        Assert.True(cut.Find(".fu-crop-acts button").HasAttribute("disabled"));
        Assert.Contains("fu-crop--busy", cut.Find(".fu-crop").ClassName!);
        // display:none, not removed: the apply call has already read these, and removing them mid-call would be a second, invisible hazard.
        Assert.Contains("fu-hidden", cut.Find(".fu-zoom").ClassName!);
    }

    // #10157 - a phone photo takes seconds to read and decode before it can be framed; the sheet says so from the moment it opens (CSS keys the line to the script's own `data-ready`).
    [Fact]
    public void FromTheMomentTheSheetOpens_ItCarriesTheReadingLine_ForTheScriptToHoldUntilThePhotoIsReady()
    {
        var cut = OpenSheet(_ => { });

        var line = cut.Find("[data-testid=fu-reading]");
        Assert.Equal("status", line.GetAttribute("role"));
        Assert.Equal("Uploading the photo…", line.TextContent.Trim());
        Assert.Empty(cut.FindAll(".fu-uploading"));
    }

    [Fact]
    public void WhenTheTransferFails_TheSheetStaysOpenWithAMessage_AndDeliversNothing()
    {
        var delivered = 0;
        var cut = OpenSheet(_ => delivered++);

        cut.Find(".fu-crop-acts button").Click();
        _apply.SetException(new TaskCanceledException());

        cut.WaitForAssertion(() => Assert.Equal("alert", cut.Find(".fu-apply-error").GetAttribute("role")));
        Assert.Empty(cut.FindAll(".fu-uploading"));
        Assert.Single(cut.FindAll(".fsh-sheet"));
        Assert.False(cut.Find(".fu-crop-acts button").HasAttribute("disabled"));
        Assert.Equal(0, delivered);
    }

    private IRenderedComponent<FlowUpload> OpenSheet(Action<CroppedImage> onCropped)
    {
        var cut = Render<FlowUpload>(p => p
            .Add(c => c.Label, "Додати фото")
            .Add(c => c.CropShape, CropShape.Free)
            .Add(c => c.OnCropped, onCropped));

        cut.FindComponent<InputFile>().UploadFiles(
            InputFileContent.CreateFromText("the original picked bytes", "photo.jpg", contentType: "image/jpeg"));
        return cut;
    }
}
