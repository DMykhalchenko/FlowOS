// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Admin;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Components.Shared.Settings;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #11406, D52-X33/X34 — the gallery of a space is the SAME GalleryEditor the practitioner's gallery is, and a tap on any photo (the cover too, and with a full gallery) opens it on
// the crop screen. The practitioner's side is covered in ProfileGalleryEditBodyTests; this is the space's side, which had no test of its own, and the editing of a stored photo.
public sealed class GalleryEditorTests : FlowOSTestContext
{
    private static readonly TenantId Tenant = TenantId.New();
    private readonly IStudioSettingsClient _settings = Substitute.For<IStudioSettingsClient>();
    private readonly ICoverFocusClient _focus = Substitute.For<ICoverFocusClient>();

    public GalleryEditorTests()
    {
        Services.AddSingleton(_settings);
        Services.AddSingleton(_focus);
        JSInterop.Setup<bool>("flowosCrop.begin", _ => true).SetResult(true);
        JSInterop.Setup<string>("flowosCrop.apply", _ => true).SetResult("Y3JvcHBlZA==");
        JSInterop.Setup<string>("flowosCrop.focus", _ => true).SetResult("0.25,0.75");
        JSInterop.SetupVoid("flowosGalleryReorder.attach", _ => true);
        JSInterop.SetupVoid("flowosGalleryReorder.detach", _ => true);
    }

    private static StudioSettingsDto Held(params string[] refs) =>
        new("Space", null, null, null, null, "Europe/Kyiv", false, false, GalleryRefs: refs);

    private IRenderedComponent<SpaceGallerySheet> RenderSheet(params string[] refs)
    {
        _settings.AddGalleryItemAsync(Tenant, Arg.Any<string>(), Arg.Any<Stream>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(Held([.. refs, "p.new.photo"])));
        _settings.RemoveGalleryItemAsync(Tenant, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(Held([.. refs.Where(r => r != call.ArgAt<string>(1))])));
        _settings.ReorderGalleryAsync(Tenant, Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(Held([.. call.ArgAt<IReadOnlyList<string>>(1)])));

        return Render<SpaceGallerySheet>(p => p
            .Add(c => c.Tenant, Tenant)
            .Add(c => c.Refs, refs)
            .Add(c => c.OnClose, () => { }));
    }

    private static void PickAndConfirm(IRenderedComponent<SpaceGallerySheet> cut)
    {
        cut.FindComponents<InputFile>()[0].UploadFiles(InputFileContent.CreateFromBinary([1, 2, 3], "photo.jpg", contentType: "image/jpeg"));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fu-crop-acts .fu-trigger")));
        cut.Find(".fu-crop-acts .fu-trigger").Click();
    }

    private void TapAndConfirmEdit(IRenderedComponent<SpaceGallerySheet> cut, int tile)
    {
        cut.FindAll(".gre-edit")[tile].Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fu-crop-acts .fu-trigger")));
        cut.Find(".fu-crop-acts .fu-trigger").Click();
    }

    [Fact]
    public void TheSpaceGallery_IsTheSharedEditor_WithTheSameCoverScreenAsThePractitioners()
    {
        var cut = RenderSheet();

        Assert.NotNull(cut.FindComponent<GalleryEditor>());
        var add = cut.FindComponent<GalleryEditor>().FindComponents<FlowUpload>()[0].Instance;
        Assert.Equal(CropShape.Free, add.CropShape);   // no 16:9 rectangle of its own (D52-X33)
        Assert.True(add.CoverMode);
        Assert.Contains("Space page", add.CoverPageLabel, StringComparison.Ordinal);
    }

    [Fact]
    public void TheFirstPhotoOfASpace_IsStoredWithThePointTheOwnerTapped()
    {
        var cut = RenderSheet();

        PickAndConfirm(cut);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".gre-img")));
        _focus.Received(1).SetSpaceCoverFocusAsync(Tenant, 0.25, 0.75, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ATapOnAPhoto_OpensTheStoredPhotoOnTheCropScreen_AndTheEditedOneTakesItsPlace()
    {
        var cut = RenderSheet("p.a.1", "p.b.2", "p.c.3");

        cut.FindAll(".gre-edit")[1].Click();

        // The crop screen opens without a file having been picked (the script reads the stored photo from its own address — the live pass is the proof of that half).
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fu-crop")));

        cut.Find(".fu-crop-acts .fu-trigger").Click();

        cut.WaitForAssertion(() => Assert.Equal(["/media/p.a.1", "/media/p.new.photo", "/media/p.c.3"], cut.FindAll(".gre-img").Select(i => i.GetAttribute("src"))));
        // Nothing is removed until «Зберегти»: the old photo is a staged removal like any other.
        _settings.DidNotReceiveWithAnyArgs().RemoveGalleryItemAsync(default, default!, default);
    }

    [Fact]
    public void SavingAnEditedPhoto_RemovesTheOldOne_AndWritesTheNewOrder()
    {
        var cut = RenderSheet("p.a.1", "p.b.2", "p.c.3");
        TapAndConfirmEdit(cut, 1);
        cut.WaitForAssertion(() => Assert.Contains("/media/p.new.photo", cut.FindAll(".gre-img").Select(i => i.GetAttribute("src"))));

        cut.Find(".sfs-foot .flow-round-key--primary, .sfs-foot [data-testid=save], .sfs-foot button:last-of-type").Click();

        cut.WaitForAssertion(() => _settings.Received(1).RemoveGalleryItemAsync(Tenant, "p.b.2", Arg.Any<CancellationToken>()));
    }

    [Fact]
    public void EditingTheCover_WritesItsPointOnlyAfterTheReorder_BecauseAReorderGivesTheCentre()
    {
        var cut = RenderSheet("p.a.1", "p.b.2");
        TapAndConfirmEdit(cut, 0);
        cut.WaitForAssertion(() => Assert.Equal("/media/p.new.photo", cut.FindAll(".gre-img")[0].GetAttribute("src")?.Replace("?variant=medium&r=2", "")));
        _focus.DidNotReceiveWithAnyArgs().SetSpaceCoverFocusAsync(default, default, default, default);

        cut.Find(".sfs-foot .flow-round-key--primary, .sfs-foot [data-testid=save], .sfs-foot button:last-of-type").Click();

        cut.WaitForAssertion(() => _focus.Received(1).SetSpaceCoverFocusAsync(Tenant, 0.25, 0.75, Arg.Any<CancellationToken>()));
        Received.InOrder(() =>
        {
            _settings.RemoveGalleryItemAsync(Tenant, "p.a.1", Arg.Any<CancellationToken>());
            _settings.ReorderGalleryAsync(Tenant, Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>());
            _focus.SetSpaceCoverFocusAsync(Tenant, 0.25, 0.75, Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public void EditingAPhoto_OfAFullGallery_FreesItsPlaceFirst_SoItIsNotRefusedAsAThirteenth()
    {
        var refs = Enumerable.Range(0, 12).Select(i => $"p.x.{i}").ToArray();
        var cut = RenderSheet(refs);

        TapAndConfirmEdit(cut, 5);

        cut.WaitForAssertion(() => Assert.Contains("/media/p.new.photo", cut.FindAll(".gre-img").Select(i => i.GetAttribute("src"))));
        Received.InOrder(() =>
        {
            _settings.RemoveGalleryItemAsync(Tenant, "p.x.5", Arg.Any<CancellationToken>());
            _settings.AddGalleryItemAsync(Tenant, Arg.Any<string>(), Arg.Any<Stream>(), Arg.Any<long>(), Arg.Any<CancellationToken>());
        });
    }
}
