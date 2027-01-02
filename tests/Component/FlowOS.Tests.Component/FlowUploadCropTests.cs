using Microsoft.Extensions.DependencyInjection;
using Bunit;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components.Forms;

namespace FlowOS.Tests.Component;

// #2933 — the crop step. Three properties, and they failed in different places, so they are asserted
// separately:
//
//   · it must APPEAR when a surface asked for it, and never when it did not;
//   · cancelling must leave EXACTLY the state that existed before the pick — no upload, no callback;
//   · what the caller receives must be the CROPPED bytes, not the picked file.
//
// The last one is the whole point of the task and the easiest to fake: a control that opened a crop
// editor, ignored the selection and uploaded the original would look completely correct on screen and
// in every screenshot. Only an assertion on the delivered bytes can tell the difference.
public sealed class FlowUploadCropTests : FlowOSTestContext
{
    // "cropped" — stands in for canvas output. The point is that it is NOT what was picked.
    private const string CroppedBase64 = "Y3JvcHBlZA==";

    [Fact]
    public void NoCropShape_KeepsTodaysBehaviour_NoEditorAndOnUploadFires()
    {
        var uploaded = 0;
        var cut = Render<FlowUpload>(p => p
            .Add(c => c.Label, "Додати фото")
            .Add(c => c.OnUpload, _ => { uploaded++; }));

        Pick(cut);

        Assert.Empty(cut.FindAll(".fsh-sheet"));
        Assert.Equal(1, uploaded);
    }

    // `OnUpload` is wired here on purpose, and asserted to stay silent. Without that assertion this suite
    // passes on a control that opens the editor AND uploads the original underneath it — verified by
    // making exactly that change: all five tests stayed green. On screen and in a screenshot such a
    // control is indistinguishable from a correct one; the person crops, sees success, and the full
    // picture is what got stored.
    [Fact]
    public void WithCropShape_ThePickOpensTheEditor_AndUploadsNothingBehindIt()
    {
        var cropped = 0;
        var uploaded = 0;
        var cut = Render<FlowUpload>(p => p
            .Add(c => c.Label, "Додати фото")
            .Add(c => c.CropShape, CropShape.Square)
            .Add(c => c.OnCropped, _ => cropped++)
            .Add(c => c.OnUpload, _ => uploaded++));

        Pick(cut);

        Assert.Single(cut.FindAll(".fsh-sheet"));
        Assert.Equal(0, cropped);
        Assert.Equal(0, uploaded);
    }

    // §4d (#6851) — the crop step is the shared FlowSheet, not a native <dialog>: a dialog's top layer
    // covers the dock, so the confirm key could not stay reachable. bUnit has no layout, so this proves the
    // contract's structure — a FlowSheet panel, no Cancel of its own — and the live half (the confirm key
    // is hit-testable) stays in `.claude/skills/verify/scripts/crop-claims.js`.
    [Fact]
    public void TheCropSheet_IsAFlowSheet_WithNoCancelOfItsOwn()
    {
        var cut = RenderWithCrop(_ => { });
        Pick(cut);

        Assert.Equal("SECTION", cut.Find(".fsh-sheet").TagName.ToUpperInvariant());
        Assert.Empty(cut.FindAll(".fu-ghost"));
        // The confirm key and the 1440 px panel's Cancel (hidden below 1024 px by CSS, #9156): never a ghost.
        Assert.Equal(2, cut.FindAll(".fu-crop-acts button").Count);
        Assert.Contains("fu-crop-cancel", cut.FindAll(".fu-crop-acts button")[1].ClassName!);
    }

    // #9156 — rotate and flip are buttons the script answers; nothing in the markup posts to the server, so
    // the original photo has no way to cross the circuit. The buttons carry the stage they act on and a
    // localized aria label; the ratio presets belong to `Free` alone.
    [Fact]
    public void TheCropSheet_OffersRotateAndFlip_AsLabelledButtonsBoundToTheStage()
    {
        var cut = RenderWithCrop(_ => { });
        Pick(cut);

        var stageId = cut.Find(".fu-crop").Id;
        var tools = cut.FindAll(".fu-crop-tool");

        Assert.Equal(["rotate", "flip"], tools.Select(t => t.GetAttribute("data-action")));
        Assert.All(tools, t =>
        {
            Assert.Equal(stageId, t.GetAttribute("data-stage"));
            Assert.False(string.IsNullOrWhiteSpace(t.GetAttribute("aria-label")));
            Assert.Equal("button", t.GetAttribute("type"));
        });
        Assert.Empty(cut.FindAll(".fu-ratios"));
        Assert.Empty(cut.FindAll(".fu-crop-handle"));
    }

    [Fact]
    public void TheStage_IsKeyboardReachable_AndSaysWhichKeysItAnswers()
    {
        var cut = RenderWithCrop(_ => { });
        Pick(cut);

        var stage = cut.Find(".fu-crop");

        Assert.Equal("0", stage.GetAttribute("tabindex"));
        Assert.False(string.IsNullOrWhiteSpace(stage.GetAttribute("aria-label")));
    }

    [Fact]
    public void Free_AddsTheRatioPresets_AndNoCornerHandles_ThatSquareAndWideDoNot()
    {
        var cut = Render<FlowUpload>(p => p
            .Add(c => c.Label, "Додати фото")
            .Add(c => c.CropShape, CropShape.Free)
            .Add(c => c.OnCropped, _ => { }));
        Pick(cut);

        var presets = cut.FindAll(".fu-ratio");

        Assert.Equal(["free", "1-1", "4-5", "16-9"], presets.Select(b => b.GetAttribute("data-ratio")));
        Assert.Equal("0.8", presets.Single(b => b.GetAttribute("data-ratio") == "4-5").GetAttribute("data-value"));
        Assert.Equal("true", presets[0].GetAttribute("aria-pressed"));
        Assert.Empty(cut.FindAll(".fu-crop-handle"));
    }

    // A rotate is the browser's business: pressing it must not raise OnCropped, and what the caller then
    // receives on confirm is still exactly the cropped bytes (the `OnCropped` contract is unchanged).
    [Fact]
    public void Rotating_DeliversNothing_AndConfirmStillDeliversTheCroppedBytes()
    {
        var received = new List<CroppedImage>();
        var cut = RenderWithCrop(received.Add);
        Pick(cut);

        // No Blazor handler is bound: the turn is answered by a delegated script listener, so there is no
        // circuit message for the photo to ride on.
        Assert.Throws<Bunit.MissingEventHandlerException>(() => cut.Find(".fu-crop-tool[data-action=rotate]").Click());
        Assert.Throws<Bunit.MissingEventHandlerException>(() => cut.Find(".fu-crop-tool[data-action=flip]").Click());
        Assert.Empty(received);

        cut.Find(".fu-crop-acts .fu-trigger").Click();

        var only = Assert.Single(received);
        Assert.Equal(Convert.FromBase64String(CroppedBase64), only.Bytes);
    }

    [Fact]
    public void TheDesktopCancel_ClosesTheEditor_AndDeliversNothing()
    {
        var cropped = 0;
        var cut = RenderWithCrop(_ => cropped++);
        Pick(cut);

        cut.Find(".fu-crop-cancel").Click();

        Assert.Empty(cut.FindAll(".fsh-sheet"));
        Assert.Equal(0, cropped);
    }

    [Fact]
    public void TheScrimTap_ClosesTheEditor_AndDeliversNothing()
    {
        var cropped = 0;
        var cut = RenderWithCrop(_ => cropped++);
        Pick(cut);

        cut.Find(".fsh-scrim").Click();

        Assert.Empty(cut.FindAll(".fsh-sheet"));
        Assert.Equal(0, cropped);
    }

    [Fact]
    public void Escape_ClosesTheEditor_AndDeliversNothing()
    {
        var cropped = 0;
        var cut = RenderWithCrop(_ => cropped++);
        Pick(cut);

        cut.Find(".fsh-sheet").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" });

        Assert.Empty(cut.FindAll(".fsh-sheet"));
        Assert.Equal(0, cropped);
    }

    // The assertion the task exists for: the caller receives the crop, not the pick.
    [Fact]
    public void Confirming_DeliversTheCroppedBytes_NotThePickedFile()
    {
        CroppedImage? received = null;
        var cut = RenderWithCrop(image => received = image);
        Pick(cut);

        cut.Find(".fu-crop-acts .fu-trigger").Click();

        Assert.NotNull(received);
        Assert.Equal(Convert.FromBase64String(CroppedBase64), received!.Bytes);
        Assert.NotEqual("the original picked bytes", System.Text.Encoding.UTF8.GetString(received.Bytes));
        Assert.Empty(cut.FindAll(".fsh-sheet"));
    }

    // MaxBytes moved to the cropped output on purpose (spec §7). Checking the pick would turn away a big
    // photo the person was about to make small.
    [Fact]
    public void TheSizeGuard_RunsOnTheCroppedOutput_NotThePick()
    {
        long? refused = null;
        CroppedImage? received = null;
        var cut = Render<FlowUpload>(p => p
            .Add(c => c.Label, "Додати фото")
            .Add(c => c.CropShape, CropShape.Square)
            .Add(c => c.MaxBytes, 3)
            .Add(c => c.OnCropped, image => received = image)
            .Add(c => c.OnTooLarge, size => refused = size));

        Pick(cut);
        cut.Find(".fu-crop-acts .fu-trigger").Click();

        Assert.Equal(7, refused); // "cropped" is 7 bytes, over the 3-byte budget
        Assert.Null(received);
    }

    // #3033 — the defect that reached production. A surface that never wired `OnTooLarge` (VenuesPage,
    // CreateProductPage) left the person cropping, pressing confirm, and getting NOTHING: no message, no
    // close, no upload. `EventCallback` with no delegate is a silent no-op, and the first version returned
    // with the sheet still open, so the refusal reached nobody and the button stayed dead for ever.
    //
    // The suite missed it because every crop test wired the callbacks it was asserting on. The one case
    // that mattered was the one nobody wired — so this test deliberately wires NOTHING but OnCropped.
    [Fact]
    public void ARefusedCrop_ClosesTheEditor_EvenWhenNobodyIsListening()
    {
        CroppedImage? received = null;
        var cut = Render<FlowUpload>(p => p
            .Add(c => c.Label, "Додати фото")
            .Add(c => c.CropShape, CropShape.Square)
            .Add(c => c.MaxBytes, 3)
            .Add(c => c.OnCropped, image => received = image));
        // deliberately NO OnTooLarge — this is the wiring that shipped broken

        Pick(cut);
        cut.Find(".fu-crop-acts .fu-trigger").Click();

        Assert.Empty(cut.FindAll(".fsh-sheet"));
        Assert.Null(received);
    }

    // #2933 (the avatar half) — a surface whose trigger is not a text button used to be a reason to
    // hand-roll a second uploader. `TriggerContent` makes it a parameter instead. What must survive the
    // swap is everything law 1 puts on the LABEL: the `for`/`id` pairing, and the disabled rule (#2487).
    [Fact]
    public void CustomTrigger_ReplacesTheChrome_ButTheLabelStillDrivesTheInput()
    {
        var cut = Render<FlowUpload>(p => p
            .Add(c => c.Label, "Змінити фото")
            .Add(c => c.TriggerClass, "pf-av-edit")
            .Add(c => c.TriggerContent, b => b.AddMarkupContent(0, "<span class=\"my-face\">Д</span>"))
            .Add(c => c.CropShape, CropShape.Square)
            .Add(c => c.OnCropped, _ => { }));

        var label = cut.Find("label");
        Assert.Contains("fu-trigger-custom", label.ClassName!);
        Assert.Contains("pf-av-edit", label.ClassName!);

        // The text trigger's chrome is GONE — not merely overlaid. `.fu-trigger`'s padding and take-coloured
        // text would fight an avatar, and a stray "+" beside a photo is the visual bug this replaces.
        Assert.Empty(cut.FindAll(".fu-icon"));
        Assert.Empty(cut.FindAll(".fu-label"));
        Assert.Single(cut.FindAll(".my-face"));
        Assert.DoesNotContain("fu-trigger ", label.ClassName! + " ");

        // `Label` still reaches assistive tech even with no visible text.
        Assert.Equal("Змінити фото", label.GetAttribute("aria-label"));
        Assert.Equal(cut.Find("input[type=file]").GetAttribute("id"), label.GetAttribute("for"));
    }

    [Fact]
    public void CustomTrigger_Disabled_LandsOnTheLabel_NotTheInput()
    {
        var cut = Render<FlowUpload>(p => p
            .Add(c => c.Label, "Змінити фото")
            .Add(c => c.Disabled, true)
            .Add(c => c.TriggerContent, b => b.AddMarkupContent(0, "<span class=\"my-face\">Д</span>"))
            .Add(c => c.CropShape, CropShape.Square)
            .Add(c => c.OnCropped, _ => { }));

        var label = cut.Find("label");
        Assert.Contains("fu-trigger--disabled", label.ClassName!);
        Assert.Equal("-1", label.GetAttribute("tabindex"));
    }

    // The pick has exactly one destination and it depends on the mode, which `EditorRequired` could not
    // express: it asked for `OnUpload` unconditionally, so it warned the crop-only callers about a callback
    // they must NOT wire while saying nothing about `OnCropped`, which they must. An unwired destination is
    // a trigger that opens a picker and drops the file — #2666 and #3033 both wore that shape.
    // #14115 — the photo of a story stays in the browser: nothing but its name crosses the circuit.
    [Fact]
    public void AKeptPhoto_IsNotSentToTheServer()
    {
        JSInterop.Setup<string?>("flowosCrop.keep", _ => true).SetResult("kept");
        var kept = 0;
        var cropped = 0;
        var cut = Render<FlowUpload>(p => p
            .Add(c => c.Label, "Додати фото")
            .Add(c => c.CropShape, CropShape.Story)
            .Add(c => c.KeepAs, "story-1.1")
            .Add(c => c.OnKept, () => kept++)
            .Add(c => c.OnCropped, _ => cropped++));
        Pick(cut);

        cut.FindAll(".fu-crop-acts button")[0].Click();

        cut.WaitForAssertion(() => Assert.Equal(1, kept));
        Assert.Equal(0, cropped);
        Assert.Equal("story-1.1", Assert.Single(JSInterop.Invocations["flowosCrop.keep"]).Arguments[1]);
        Assert.Empty(JSInterop.Invocations["flowosCrop.apply"]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(CropShape.Square)]
    public void AControlWithNowhereToDeliver_FailsLoudly(CropShape? shape)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Render<FlowUpload>(p => p
                .Add(c => c.Label, "Додати фото")
                .Add(c => c.CropShape, shape)));

        Assert.Contains(shape is null ? "OnUpload" : "OnCropped", ex.Message);
    }

    // #3072 — the editor was a rectangle you DREW over the photo, and whatever you drew became the whole
    // image, so marking a face produced a small image the render frame then blew up. Positioning and
    // zooming were the same gesture. The fix inverts it: the stage IS the destination frame and the photo
    // moves behind it.
    //
    // Read the limit of these four honestly. The no-upscale invariant is arithmetic in `window.flowosCrop`
    // — cover-floor, a zoom ceiling of 1:1 source pixels, a canvas sized in source pixels — and bUnit has
    // no canvas, no layout and no `naturalWidth`, so it CANNOT execute any of it. `flowosCrop.apply` is
    // stubbed in this suite's constructor; it would return the same string for a correct implementation
    // and for the magnifying one. What these guard is the half that lives in C#: the frame the person
    // aims through, and the absence of the control that caused the defect. The arithmetic is verified
    // live against a real image in the browser (see the PR's Validation section) — which is the only
    // place it can be.
    // `Free` declares NO aspect — it takes the photo's own, which the script can only know once the image
    // decodes. A null here is therefore the correct answer, not a missing one.
    [Theory]
    [InlineData(CropShape.Square, "1")]
    [InlineData(CropShape.Wide, "16 / 9")]
    [InlineData(CropShape.Portrait, "3 / 4")]
    [InlineData(CropShape.Story, "9 / 16")]
    [InlineData(CropShape.Free, null)]
    public void TheStageDeclaresTheDestinationsAspect_SoFramingAndResultAreTheSamePicture(CropShape shape, string? expected)
    {
        var cut = RenderWithCrop(_ => { }, shape);

        Pick(cut);

        Assert.Equal(expected, cut.Find(".fu-crop").GetAttribute("data-aspect"));
    }

    // The regression assertion. A `.fu-crop-sel` or a `.fu-handle` reappearing means somebody restored the
    // draw-a-box control, which is the defect itself and not merely a styling difference.
    [Fact]
    public void NothingIsDrawnOnTopOfThePhoto_TheSelectionRectangleIsGone()
    {
        var cut = RenderWithCrop(_ => { });
        Pick(cut);

        Assert.Empty(cut.FindAll(".fu-crop-sel"));
        Assert.Empty(cut.FindAll(".fu-handle"));
    }

    [Theory]
    [InlineData(CropShape.Square, 1)]
    [InlineData(CropShape.Wide, 0)]
    [InlineData(CropShape.Portrait, 0)]
    [InlineData(CropShape.Free, 0)]
    public void OnlyTheAvatarGetsTheRoundMask(CropShape shape, int expected)
    {
        var cut = RenderWithCrop(_ => { }, shape);

        Pick(cut);

        Assert.Equal(expected, cut.FindAll(".fu-crop-mask").Count);
    }

    [Theory]
    [InlineData(CropShape.Portrait, 1)]
    [InlineData(CropShape.Square, 0)]
    [InlineData(CropShape.Wide, 0)]
    [InlineData(CropShape.Free, 0)]
    public void OnlyThePortraitCoverFrameGetsTheThirdsGrid_AndItHasNoRatioPresetsOrHandles(CropShape shape, int expectedGrid)
    {
        var cut = RenderWithCrop(_ => { }, shape);

        Pick(cut);

        Assert.Equal(expectedGrid, cut.FindAll(".fu-crop-thirds").Count);
        if (shape == CropShape.Portrait)
        {
            Assert.Empty(cut.FindAll(".fu-ratio"));
            Assert.Empty(cut.FindAll(".fu-crop-handle"));
        }
    }

    // Two uploaders on one surface is the case the ids exist for (#2933). A zoom rail addressing the wrong
    // stage would move the OTHER photo — and would look perfectly fine in a single-uploader screenshot.
    [Fact]
    public void TheZoomRailAddressesItsOwnStage()
    {
        var cut = RenderWithCrop(_ => { });
        Pick(cut);

        Assert.Equal(cut.Find(".fu-crop").Id, cut.Find(".fu-zoom-range").GetAttribute("data-stage"));
    }

    // D52-P7 boards UploadCrop* / DeskUploadCrop* (#10197; the test host speaks English, the Ukrainian wording is the board's and sits in SharedResource.uk.resx): a visible title and the instruction line above the frame, per shape.
    [Theory]
    [InlineData(CropShape.Square, "Crop photo", "Drag the photo so the face sits in the circle. Only what is in the circle is saved.")]
    [InlineData(CropShape.Wide, "Crop cover", "Drag the photo so what matters sits in the frame. Only what is in the frame is saved.")]
    [InlineData(CropShape.Free, "Crop photo", "Drag the photo and pinch to zoom. What is in the frame is saved.")]
    public void TheCropStep_DrawsTheBoardsTitleAndInstruction_ForEachShape(CropShape shape, string title, string instruction)
    {
        var cut = RenderWithCrop(_ => { }, shape);
        Pick(cut);

        var heading = cut.Find(".fu-crop-title");
        Assert.Equal(title, heading.TextContent);
        Assert.Equal(instruction, cut.Find(".fu-crop-instruction").TextContent);
        Assert.Equal(heading.Id, cut.Find(".fsh-sheet").GetAttribute("aria-labelledby"));
    }

    // On a phone the crop's «Готово» is the dock key; the key of the surface beneath must not stay under it (it would drop the crop).
    [Fact]
    public async Task TheCropStep_TakesTheDockOver_WithOneDoneKeyThatConfirms_AndGivesItBack()
    {
        var dock = Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>();
        var beneath = new FlowOS.Web.Components.DockContext(
            OnSave: Microsoft.AspNetCore.Components.EventCallback.Empty, SaveLabel: string.Empty, OnClose: () => { }, CloseLabel: string.Empty,
            Keys: [new FlowOS.Web.Components.DockKey("Готово", "check", Microsoft.AspNetCore.Components.EventCallback.Empty)]);
        dock.Enter(beneath);
        var cropped = 0;
        var cut = RenderWithCrop(_ => cropped++);

        Pick(cut);

        var key = Assert.Single(dock.Current!.Keys!);
        Assert.Equal("Done", key.Label);
        Assert.NotSame(beneath, dock.Current);
        // #13713 — from 1024 px the panel has its own «Скасувати · Готово» (boards DeskUploadCrop*), so the foot does not draw a second one.
        Assert.True(dock.Current!.HiddenOnDesktop);
        await cut.InvokeAsync(() => key.OnClick.InvokeAsync());
        Assert.Equal(1, cropped);
        Assert.Same(beneath, dock.Current);
    }

    private IRenderedComponent<FlowUpload> RenderWithCrop(Action<CroppedImage> onCropped, CropShape shape = CropShape.Square)
        => Render<FlowUpload>(p => p
            .Add(c => c.Label, "Додати фото")
            .Add(c => c.CropShape, shape)
            .Add(c => c.OnCropped, onCropped));

    public FlowUploadCropTests()
    {
        // The browser half is stubbed: the canvas is the browser's job, and a bUnit DOM has none. What is
        // under test is the CONTRACT — what the control does with what the browser hands back.
        JSInterop.Setup<bool>("flowosCrop.begin", _ => true).SetResult(true);
        JSInterop.Setup<string>("flowosCrop.apply", _ => true).SetResult(CroppedBase64);
    }

    private static void Pick(IRenderedComponent<FlowUpload> cut)
        => cut.FindComponent<InputFile>().UploadFiles(
            InputFileContent.CreateFromText("the original picked bytes", "photo.jpg", contentType: "image/jpeg"));
}
