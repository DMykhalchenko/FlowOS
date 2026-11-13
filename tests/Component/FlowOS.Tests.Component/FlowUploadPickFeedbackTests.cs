using Bunit;
using Bunit.TestDoubles;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

namespace FlowOS.Tests.Component;

// D52-U1 (#10169) - after a file is picked the person always sees the work or the failure, never silence.
//
// On a phone the picked photo reached `flowosCrop.begin`, found nothing to open and the control "fell back to
// closed": no crop, no message, which from the outside is exactly "nothing happened". bUnit has no browser, so
// what is held here is the C# half of the contract - every way the script can say "I could not open it" ends
// with the empty sheet taken away - and the markup the script switches (`.fu[data-pick]`). The state itself,
// and its timers, are exercised in a real browser by .claude/skills/verify/scripts.
public sealed class FlowUploadPickFeedbackTests : FlowOSTestContext
{
    // The shared context declares the sheet's modules but leaves `attach` pending, so a panel never reaches its
    // OnOpened - and OnOpened is where `flowosCrop.begin` is called. These tests are about what happens after it.
    public FlowUploadPickFeedbackTests()
    {
        foreach (var name in new[] { "sheet-swipe", "sheet-focus" })
        {
            var module = JSInterop.SetupModule($"./js/{name}.js?v={FlowOS.Web.AssetVersion.Current}");
            module.SetupVoid("attach", _ => true).SetVoidResult();
            module.SetupVoid("detach", _ => true).SetVoidResult();
        }
    }

    [Fact]
    public void ACropControl_CarriesTheOpeningLine_AndOneFailureLinePerCause_AndMarksItsInputForTheScript()
    {
        var cut = Render(CropShape.Free);

        Assert.Equal("1", cut.Find("input.fu-input").GetAttribute("data-crop"));
        Assert.Empty(cut.FindAll("[role]:is([data-testid=fu-opening], [data-testid=fu-no-answer], [data-testid=fu-open-failed], [data-testid=fu-prepare-failed])"));
        Assert.Equal("Uploading the photo…", cut.Find("[data-testid=fu-opening]").TextContent.Trim());

        // #10178: the person's next move differs by cause, so the line says which it is - and only an unreadable photo is the photo's fault.
        Assert.Equal("The app did not respond. Check your connection and try again.", cut.Find("[data-testid=fu-no-answer]").TextContent.Trim());
        Assert.Equal("Could not open this photo. Choose another one.", cut.Find("[data-testid=fu-open-failed]").TextContent.Trim());
        Assert.Equal("Could not prepare the photo. Try again.", cut.Find("[data-testid=fu-prepare-failed]").TextContent.Trim());
        Assert.Equal(["noanswer", "unreadable", "prepare"], cut.FindAll(".fu-pick-failed").Select(e => e.GetAttribute("data-reason") ?? string.Empty).ToArray());
    }

    // The galleries keep the lines in a status row above the tiles (boards GalleryEditUploading / GalleryEditUploadFailed);
    // inside the narrow add tile the failure line spilled over the tile's border.
    [Fact]
    public void WhenTheSurfaceHostsTheLines_TheControlCarriesNoneOfItsOwn()
    {
        var cut = Render<FlowUpload>(p => p
            .Add(c => c.Label, "Додати фото")
            .Add(c => c.CropShape, CropShape.Free)
            .Add(c => c.StatusInHost, true)
            .Add(c => c.OnCropped, _ => { }));

        Assert.Empty(cut.FindAll("[data-testid=fu-opening], [data-testid=fu-no-answer], [data-testid=fu-open-failed], [data-testid=fu-prepare-failed]"));
        Assert.Equal("1", cut.Find("input.fu-input").GetAttribute("data-crop"));
    }

    [Fact]
    public void AControlWithoutACrop_DoesNotMarkItsInput()
    {
        var cut = Render<FlowUpload>(p => p
            .Add(c => c.Label, "Додати фото")
            .Add(c => c.OnUpload, _ => { }));

        Assert.False(cut.Find("input.fu-input").HasAttribute("data-crop"));
    }

    [Fact]
    public void WhenTheScriptFindsNothingToOpen_TheEmptySheetIsTakenAway()
    {
        JSInterop.Setup<bool>("flowosCrop.begin", _ => true).SetResult(false);
        var cut = Render(CropShape.Free);

        Pick(cut);

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".fsh-sheet")));
    }

    [Fact]
    public void WhenTheScriptThrows_TheEmptySheetIsTakenAway()
    {
        JSInterop.Setup<bool>("flowosCrop.begin", _ => true).SetException(new JSException("boom"));
        var cut = Render(CropShape.Free);

        Pick(cut);

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".fsh-sheet")));
    }

    [Fact]
    public void WhenThePhotoCannotBeDecodedLater_TheScriptCallsBack_AndTheSheetCloses()
    {
        JSInterop.Setup<bool>("flowosCrop.begin", _ => true).SetResult(true);
        var cut = Render(CropShape.Free);

        Pick(cut);
        cut.WaitForAssertion(() => Assert.Single(JSInterop.Invocations, i => i.Identifier == "flowosCrop.begin"));
        Assert.Single(cut.FindAll(".fsh-sheet"));

        var begin = Assert.Single(JSInterop.Invocations, i => i.Identifier == "flowosCrop.begin");
        var self = Assert.IsType<DotNetObjectReference<FlowUpload>>(begin.Arguments[2]);
        cut.InvokeAsync(() => self.Value.OnReadFailed());

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".fsh-sheet")));
    }

    [Fact]
    public void WhenTheFramedPhotoIsRefused_AndNoMessageIsWired_TheControlSaysSoItself()
    {
        JSInterop.Setup<bool>("flowosCrop.begin", _ => true).SetResult(true);
        JSInterop.Setup<string>("flowosCrop.apply", _ => true).SetResult("error");
        JSInterop.SetupVoid("flowosCrop.failed", _ => true);
        var cut = Render(CropShape.Free);

        Pick(cut);
        cut.Find(".fu-crop-acts button").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".fsh-sheet")));
        var said = Assert.Single(JSInterop.Invocations, i => i.Identifier == "flowosCrop.failed");
        Assert.Equal(cut.Find("input.fu-input").Id, said.Arguments[0]);
    }

    [Fact]
    public void WhenTheFramedPhotoIsRefused_AndAMessageIsWired_ThatMessageIsTheOnlyVoice()
    {
        JSInterop.Setup<bool>("flowosCrop.begin", _ => true).SetResult(true);
        JSInterop.Setup<string>("flowosCrop.apply", _ => true).SetResult("error");
        var unsupported = 0;
        var cut = Render<FlowUpload>(p => p
            .Add(c => c.Label, "Додати фото")
            .Add(c => c.CropShape, CropShape.Free)
            .Add(c => c.OnCropped, _ => { })
            .Add(c => c.OnUnsupported, () => { unsupported++; }));

        Pick(cut);
        cut.Find(".fu-crop-acts button").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".fsh-sheet")));
        Assert.Equal(1, unsupported);
        Assert.DoesNotContain(JSInterop.Invocations, i => i.Identifier == "flowosCrop.failed");
    }

    private IRenderedComponent<FlowUpload> Render(CropShape shape) => Render<FlowUpload>(p => p
        .Add(c => c.Label, "Додати фото")
        .Add(c => c.CropShape, shape)
        .Add(c => c.OnCropped, _ => { }));

    private static void Pick(IRenderedComponent<FlowUpload> cut) =>
        cut.FindComponent<InputFile>().UploadFiles(
            InputFileContent.CreateFromText("the original picked bytes", "photo.jpg", contentType: "image/jpeg"));
}
