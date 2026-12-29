using NSubstitute;
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #2324 — retargeted from the retired /practitioner/media-library page (MediaLibraryPageTests) to the
// extracted Profile §4a edit-form drum body. Same upload/remove/12-cap logic, now behind the canon
// Gallery drum (Editable=true) instead of a flat .ml-grid, plus the stuck-loading and role="alert" fixes.
public sealed class ProfileGalleryEditBodyTests : FlowOSTestContext
{
    private readonly PlatformActorId _actorId = new(Guid.NewGuid());

    // Base64 the stubbed canvas returns. "error" means the browser could not decode the pick.
    private string _cropResult = Convert.ToBase64String(new byte[] { 1, 2, 3 });

    // What the stubbed canvas hands back on the next confirm. Re-registered rather than mutated: bUnit
    // resolves a stub once, so changing a field after setup would leave the first answer in place — a
    // test that silently keeps asserting the previous case.
    private void CanvasReturns(string base64)
    {
        _cropResult = base64;
        JSInterop.Setup<string>("flowosCrop.apply", _ => true).SetResult(base64);
    }
    private readonly FakePractitionerClient _client;

    public ProfileGalleryEditBodyTests()
    {
        _client = new FakePractitionerClient(_actorId);
        Services.AddSingleton<IPractitionerClient>(_client);

        // #2933 — the gallery crops before uploading, so a pick no longer uploads: it opens the editor,
        // and the upload happens on confirm. The browser half is stubbed; each test sets what the canvas
        // hands back via _cropResult, which is the ONLY thing these assertions depend on.
        // The tile grid hands its element to the drag script; the browser half is not under test here.
        JSInterop.SetupVoid("flowosGalleryReorder.attach", _ => true);
        JSInterop.SetupVoid("flowosGalleryReorder.detach", _ => true);
        JSInterop.Setup<bool>("flowosCrop.begin", _ => true).SetResult(true);
        JSInterop.Setup<string>("flowosCrop.apply", _ => true).SetResult(_cropResult);
        // D52-G1, DEC-424: the cover's screen hands back the point the person tapped («fx,fy»).
        JSInterop.Setup<string>("flowosCrop.focus", _ => true).SetResult("0.25,0.75");
    }

    // #13714 — the help key hung over the close key of the panel: it is an item of the same row, before the close key.
    [Fact]
    public void TheHelpKey_StandsInTheHeadRow_BeforeTheCloseKey()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.HelpChoice));
        var cut = RenderBody();

        cut.WaitForElement(".pge-head .fhk--mark");
        var row = cut.Find(".pge-head").Children;
        Assert.Equal(["pge-title", "fhk-head fhk-head--end", "pge-close"], row.Select(e => e.ClassName));
        Assert.Empty(cut.FindAll(".fhk-head--row"));
    }

    [Fact]
    public void TheFirstPhotoIsTheCover_OutlinedAndStarred_AndTilesAreMediaImages()
    {
        _client.GalleryRefs = ["p.abc.def1", "p.abc.def2", "p.abc.def3"];

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".gre-img").Count));

        Assert.All(cut.FindAll(".gre-img"), img => Assert.StartsWith("/media/", img.GetAttribute("src")));
        var cover = Assert.Single(cut.FindAll(".gre-tile--cover"));
        Assert.Equal("p.abc.def1", cover.GetAttribute("data-ref"));
        Assert.Single(cut.FindAll(".gre-star"));
    }

    [Fact]
    public void TheCounterNamesHowManyOfTwelve_AndTheCover()
    {
        _client.GalleryRefs = ["p.abc.def1", "p.abc.def2"];

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Contains("2", cut.Find(".ge-sub").TextContent));
        Assert.Contains("12", cut.Find(".ge-sub").TextContent);
    }

    [Fact]
    public void Empty_ShowsOnlyTheAddTile_AndSaysTheFirstPhotoBecomesTheCover()
    {
        _client.GalleryRefs = [];

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".gre-add")));
        Assert.Empty(cut.FindAll(".gre-tile"));
        Assert.Contains("cover", cut.Find(".ge-sub").TextContent);
    }

    // The editor stages the order and the removals; nothing reaches the server until «Зберегти».
    [Fact]
    public void MovingAndRemoving_AreStaged_AndTheDockSaveKeyIsOnlyLitWhenSomethingChanged()
    {
        _client.GalleryRefs = ["p.abc.def1", "p.abc.def2", "p.abc.def3"];
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".gre-tile").Count));
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.False(dock.Current!.Keys![1].Enabled);

        cut.FindAll(".gre-handle")[0].KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "ArrowRight" });

        cut.WaitForAssertion(() => Assert.True(dock.Current!.Keys![1].Enabled));
        Assert.Equal(["p.abc.def2", "p.abc.def1", "p.abc.def3"], cut.FindAll(".gre-tile").Select(t => t.GetAttribute("data-ref")));
        Assert.Empty(_client.Reordered);
        Assert.Empty(_client.Removed);
    }

    [Fact]
    public void Save_RemovesTheStagedPhotos_ThenWritesTheNewOrder()
    {
        _client.GalleryRefs = ["p.abc.def1", "p.abc.def2", "p.abc.def3"];
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".gre-tile").Count));
        cut.FindAll(".gre-remove")[0].Click();
        cut.FindAll(".gre-handle")[0].KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "ArrowRight" });
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.True(dock.Current!.Keys![1].Enabled));

        cut.InvokeAsync(() => dock.Current!.Keys![1].OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal(["p.abc.def1"], _client.Removed));
        Assert.Equal(["p.abc.def3", "p.abc.def2"], _client.Reordered.Single());
    }

    [Fact]
    public void Cancel_WritesNothing()
    {
        _client.GalleryRefs = ["p.abc.def1", "p.abc.def2"];
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".gre-tile").Count));
        cut.FindAll(".gre-remove")[0].Click();
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.InvokeAsync(() => dock.Current!.Keys![0].OnClick.InvokeAsync());

        Assert.Empty(_client.Removed);
        Assert.Empty(_client.Reordered);
        Assert.Equal(DockRoles.Exit, dock.Current!.Keys![0].Role);
    }

    [Fact]
    // #2662 — the file input belongs to FlowUpload now, not to the gallery. That is the whole change: there is
    // ONE upload control, so there is one input, one class, one place the traps are solved.
    public void FileInput_BelongsToFlowUpload()
    {
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[type=file]")));

        var input = cut.Find("input[type=file]");
        Assert.Contains("fu-input", input.ClassName ?? string.Empty);
    }

    // #2821 — THE ::deep IS REQUIRED, and #2662's removal of it was the bug.
    //
    // #2662 believed that once FlowUpload OWNED the input, a plain scoped `.fu-input {}` would reach it and
    // `::deep` could go. It cannot: `<InputFile>` is a CHILD COMPONENT whatever component hosts it, and Blazor
    // CSS isolation never stamps the host's `b-*` scope on the <input> InputFile renders — so `.fu-input[b-…]`
    // matched NOTHING and the raw "Choose File" chrome showed live on every platform, next to the canon
    // "+ Add photo" trigger. Ownership was never the axis; being rendered by a child component is. The old
    // test asserted the CSS *shape* (a plain rule, no ::deep) and never that the input was actually hidden, so
    // it stayed green while the control was visibly broken. The hide must reach through `::deep` from the
    // scope-carrying `.fu` ancestor.
    [Fact]
    public void TheInputIsHiddenThroughDeep_BecauseInputFileIsAChildComponent()
    {
        var css = File.ReadAllText(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowUpload.razor.css"));

        Assert.Contains(".fu ::deep .fu-input", css);
        Assert.Contains("opacity: 0", css);
    }

    // #5542 — a real dispatched click (CDP mousePressed+mouseReleased) on .gre-remove /
    // .gallery-default-chip landed on the outer .gallery container instead of the button, even though
    // elementFromPoint at the same coordinates agreed the button was there. It looked like a Chromium
    // compositor hit-test divergence under 3D transforms — the CSS drives that theory (perspective,
    // preserve-3d, an animated translateZ) — but stripping perspective, preserve-3d, the scroll-driven
    // animation, scroll-snap-type and even overflow-x one at a time (rebuilding and reloading between
    // each, to rule out a live-mutation artifact) showed only removing overflow (i.e. making .gallery
    // non-scrollable) fixed it. The real cause is this file's OWN drag-to-scroll handler: bindScroll's
    // `pointerdown` called `gallery.setPointerCapture(e.pointerId)` unconditionally whenever the drum had
    // overflow, and pointer capture retargets the compatibility mouseup/click to the CAPTURING element
    // (.gallery) — not wherever the pointer physically released. mousedown, dispatched before capture
    // takes hold, still correctly named the button, which is what made this look like elementFromPoint
    // and the real hit test disagreeing. bUnit's synthetic .Click() cannot reproduce any of this — it
    // dispatches straight to the target and never touches pointer capture — so this guard instead pins
    // the actual fix (skip capture when the press starts on a button) that a future edit to bindScroll
    // could otherwise drop without any test noticing.
    [Fact]
    public void DrumDragCapture_SkipsPointerCapture_WhenThePressStartsOnAButton()
    {
        var js = File.ReadAllText(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "wwwroot", "js", "app.js"));

        var start = js.IndexOf("gallery.addEventListener('pointerdown'", StringComparison.Ordinal);
        Assert.True(start >= 0, "bindScroll's pointerdown handler not found in js/app.js");
        var end = js.IndexOf("gallery.addEventListener('pointermove'", StringComparison.Ordinal);
        var handler = js[start..end];

        Assert.Contains("e.target.closest('button')", handler);
        // The guard must come before the ACTUAL setPointerCapture call, or it guards nothing — searched
        // as the call itself (not the bare word) since the guard's own explanatory comment also says
        // "setPointerCapture" and sits before the guard.
        Assert.True(handler.IndexOf("e.target.closest('button')", StringComparison.Ordinal)
            < handler.IndexOf("gallery.setPointerCapture(e.pointerId)", StringComparison.Ordinal));
    }

    [Fact]
    public void UnresolvableActorId_DoesNotStayLoadingForever()
    {
        // #2324 fix: the retired page's early `return` on an unresolved actor id skipped setting
        // _loading = false, so the skeleton spun forever. No PlatformActorId claim here reproduces that.
        var user = new ClaimsPrincipal(new ClaimsIdentity([], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<ProfileGalleryEditBody>());

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".pge-loading")));
    }

    [Fact]
    public void UploadSuccess_AddsItem_ToTheDrum()
    {
        _client.GalleryRefs = [];
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[type=file]")));

        PickAndConfirm(cut);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".gre-img")));
    }

    // #2487: client-side rejections (too large / wrong type — the user's own input, actionable) and
    // server-side failures (unresolved actor / unexpected exception — not the user's fault) were
    // collapsed into one "-error" banner; the user couldn't tell which of the two they could act on.
    // Too-large/invalid-type are now "warning" tone; a genuine server failure stays "error" tone —
    // see UploadWithUnresolvableActor_ShowsErrorBanner_InsteadOfSilentReturn below for that side.
    [Fact]
    public void UploadTooLarge_ShowsWarningAsAlert_NotStatus()
    {
        _client.GalleryRefs = [];
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[type=file]")));

        // #2933 — the size that matters is the CROP, not the pick: a huge photo cropped small is now
        // accepted, which is the point of the feature. So the oversized bytes are what the canvas returns.
        CanvasReturns(Convert.ToBase64String(new byte[11 * 1024 * 1024]));
        PickAndConfirm(cut);

        cut.WaitForAssertion(() =>
        {
            var alert = cut.Find("[role=alert]");
            Assert.Contains("flow-inline-message-warning", alert.ClassName);
        });
        Assert.Empty(cut.FindAll(".gre-img"));
    }

    [Fact]
    public void UploadInvalidType_ShowsWarningAsAlert()
    {
        _client.GalleryRefs = [];
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[type=file]")));

        // #2933 — with crop on, a file the browser cannot paint is refused by the canvas rather than by a
        // content-type string. The surface must still say the same thing: this file will not do.
        CanvasReturns("error");
        PickAndConfirm(cut, expectSheetClosed: true);

        cut.WaitForAssertion(() =>
        {
            var alert = cut.Find("[role=alert]");
            Assert.Contains("flow-inline-message-warning", alert.ClassName);
        });
    }

    // #2487 — the actual reported bug: an unresolvable actor at upload time was a bare `return`, so the
    // spinner just stopped with zero feedback, indistinguishable from nothing having happened. This
    // reaches that path via the same "no PlatformActorId claim" identity UnresolvableActorId_... above
    // uses — the gallery UI still renders (it isn't gated on actor presence), so an attempted upload
    // hits the fixed branch.
    [Fact]
    public void UploadWithUnresolvableActor_ShowsErrorBanner_InsteadOfSilentReturn()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<ProfileGalleryEditBody>());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[type=file]")));

        PickAndConfirm(cut);

        cut.WaitForAssertion(() =>
        {
            var alert = cut.Find("[role=alert]");
            // Server-side condition, not the user's fault — error tone, not warning.
            Assert.Contains("flow-inline-message-error", alert.ClassName);
        });
    }

    // #2487: InputFile has no typed Disabled parameter (only OnChange/AdditionalAttributes/Element —
    // verified via reflection), so `disabled="@(...)"` on it rendered unconditionally regardless of the
    // expression's value. The native input must never carry a disabled attribute; the label is the real
    // disable surface instead (gallery-add-label--disabled, styled pointer-events:none).
    [Fact]
    public void FileInput_NeverCarriesADisabledAttribute()
    {
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[type=file]")));

        var input = cut.Find("input[type=file]");
        Assert.Null(input.GetAttribute("disabled"));
    }

    [Fact]
    public void RemoveStagesTheRemoval_TheTileGoesAtOnce_TheServerIsNotTouched()
    {
        _client.GalleryRefs = ["p.abc.def1"];
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".gre-remove")));

        cut.Find(".gre-remove").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".gre-img")));
        Assert.Empty(_client.Removed);
    }

    // D52-P7 (4): the first photo is the cover and is framed by its hero (3:4); every other photo is framed freely.
    [Fact]
    public void TheFirstPhotoIsTheCoverWithAPoint_AndEveryOtherPhotoIsFramedFreelyWithout()
    {
        _client.GalleryRefs = [];
        var empty = RenderBody();
        empty.WaitForAssertion(() => Assert.Single(empty.FindAll(".gre-add")));
        var cover = empty.FindComponent<FlowUpload>().Instance;
        Assert.Equal(CropShape.Free, cover.CropShape);   // one editor for every photo (D52-X34), no rectangle of its own for the cover
        Assert.True(cover.CoverMode);

        _client.GalleryRefs = ["p.abc.def1"];
        var filled = RenderBody();
        filled.WaitForAssertion(() => Assert.Single(filled.FindAll(".gre-img")));
        var upload = filled.FindComponent<FlowUpload>().Instance;
        Assert.Equal(CropShape.Free, upload.CropShape);
        Assert.False(upload.CoverMode);
    }

    // D52-G1, DEC-424: the point tapped on the first photo is stored with it; a photo that is not the cover has none to store.
    [Fact]
    public void TheCoversPoint_IsWrittenWithTheFirstPhoto_AndNotWithTheNext()
    {
        var focus = Services.GetRequiredService<ICoverFocusClient>();
        _client.GalleryRefs = [];
        var first = RenderBody();
        first.WaitForAssertion(() => Assert.NotEmpty(first.FindAll("input[type=file]")));

        PickAndConfirm(first);

        first.WaitForAssertion(() => Assert.Single(first.FindAll(".gre-img")));
        focus.Received(1).SetPractitionerCoverFocusAsync(_actorId, 0.25, 0.75, Arg.Any<CancellationToken>());

        focus.ClearReceivedCalls();
        _client.GalleryRefs = ["p.abc.def1"];
        var second = RenderBody();
        second.WaitForAssertion(() => Assert.NotEmpty(second.FindAll("input[type=file]")));

        PickAndConfirm(second);

        second.WaitForAssertion(() => Assert.Equal(2, second.FindAll(".gre-img").Count));
        focus.DidNotReceiveWithAnyArgs().SetPractitionerCoverFocusAsync(default, default, default, default);
    }

    // D52-P7 (6): the limits are said inside the «Додати» tile BEFORE a file is chosen, whatever the number of photos (boards GalleryEdit, GalleryEditEmpty), and
    // come from PhotoLimits — so the words cannot drift from the numbers the upload enforces.
    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void TheAddTile_SaysTheLimitsBeforeAFileIsChosen_WithAnyNumberOfPhotos(int photos)
    {
        _client.GalleryRefs = [.. Enumerable.Range(0, photos).Select(i => $"p.abc.def{i}")];

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".gre-add .ge-add-hint")));
        var lines = cut.FindAll(".gre-add .ge-add-hint > span").Select(l => l.TextContent).ToList();
        Assert.Equal(3, lines.Count);
        Assert.Contains("JPEG, PNG, WebP", lines[0]);
        Assert.Contains((PhotoLimits.MaxBytes / (1024 * 1024)).ToString(), lines[1]);
        Assert.Contains(PhotoLimits.MaxGalleryPhotos.ToString(), lines[2]);
        Assert.Empty(cut.FindAll("[role=alert]"));
    }

    // D52-U1 (#10169): the pick's lines stand in the status row above the tiles, in the element the script writes `data-pick` on - not inside the add tile.
    [Fact]
    public void ThePickLines_StandAboveTheTiles_InTheHostTheScriptSwitches()
    {
        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ge[data-fu-host] > [data-testid=fu-opening]")));
        Assert.Single(cut.FindAll(".ge[data-fu-host] > [data-testid=fu-open-failed]"));
        Assert.Single(cut.FindAll(".ge[data-fu-host] > [data-testid=fu-no-answer]"));
        Assert.Single(cut.FindAll(".ge[data-fu-host] > [data-testid=fu-prepare-failed]"));
        Assert.Empty(cut.FindAll(".gre-add [data-testid=fu-opening], .gre-add [data-testid=fu-no-answer], .gre-add [data-testid=fu-open-failed], .gre-add [data-testid=fu-prepare-failed]"));
    }

    [Fact]
    public void MaxItemsReached_HidesTheAddTile()
    {
        _client.GalleryRefs = [.. Enumerable.Range(0, 12).Select(i => $"p.abc.def{i}")];
        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal(12, cut.FindAll(".gre-img").Count));
        // The «Додати» tile and its input are gone; the edit door (no trigger, hidden, opened by a tap on a photo) stays so a full gallery can still be edited.
        Assert.Empty(cut.FindAll(".gre-add input[type=file]"));
        Assert.Empty(cut.FindAll(".gre-add"));
        Assert.Single(cut.FindAll(".ge-edit-door[hidden] input[type=file]"));
    }

    private static string FindRepoRoot()
    {
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;
            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }
        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }

    // D52-P10 — the sheet closes to where it was opened: the owner's public page after a tap on its hero, the teaching settings otherwise. The legacy
    // /practitioner/profile it used to close to no longer exists.
    [Theory]
    [InlineData("public", "/p/daria-koval")]
    [InlineData("settings", "/settings?place=teach")]
    [InlineData(null, "/settings?place=teach")]
    public void ClosingTheSheet_GoesBackToWhereItWasOpened(string? from, string expected)
    {
        var cut = RenderBody(from);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pge-close")));

        cut.Find(".pge-close").Click();

        Assert.EndsWith(expected, Services.GetRequiredService<NavigationManager>().Uri);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderBody(string? from = null)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, _actorId.Value.ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<ProfileGalleryEditBody>(c => c.Add(b => b.From, from)));
    }

    private sealed class FakePractitionerClient(PlatformActorId actorId) : IPractitionerClient
    {

        // #5129 — the owner-editable public handle. Not exercised here; the body only calls SetSlugAsync
        // when the value actually changed, so an untouched slug never reaches this.
        public Task SetSlugAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<bool> IsSlugAvailableAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => Task.FromResult(true);
        public List<string> GalleryRefs { get; set; } = ["p.abc.def1", "p.abc.def2"];
        public List<string> Removed { get; } = [];
        public List<IReadOnlyList<string>> Reordered { get; } = [];

        private PractitionerProfileDto Profile() => new(
            Guid.NewGuid(), actorId.Value, "Daria Koval", "daria-koval", "Active",
            Disciplines: [],
            GalleryRefs: GalleryRefs,
            Location: null,
            Bio: null,
            CreatedAtUtc: DateTimeOffset.UtcNow,
            PracticeSinceYear: null);

        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId id, CancellationToken ct) =>
            Task.FromResult<PractitionerProfileDto?>(Profile());

        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId id, string contentType, Stream stream, long size, CancellationToken ct)
        {
            GalleryRefs = [.. GalleryRefs, $"p.abc.new{GalleryRefs.Count}"];
            return Task.FromResult(Profile());
        }

        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId id, string itemRef, CancellationToken ct)
        {
            Removed.Add(itemRef);
            GalleryRefs = [.. GalleryRefs.Where(r => r != itemRef)];
            return Task.FromResult(Profile());
        }

        public Task<PractitionerProfileDto> ReorderGalleryAsync(PlatformActorId id, IReadOnlyList<string> itemRefs, CancellationToken ct)
        {
            Reordered.Add([.. itemRefs]);
            GalleryRefs = [.. itemRefs];
            return Task.FromResult(Profile());
        }

        public Task<PractitionerProfileDto> CreateProfileAsync(PlatformActorId id, string displayName, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> ActivateProfileAsync(PractitionerProfileId profileId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetDisciplinesAsync(PractitionerProfileId profileId, IReadOnlyList<(string Name, string Category)> disciplines, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> AddDisciplineAsync(PractitionerProfileId profileId, string name, string category, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> RemoveDisciplineAsync(PractitionerProfileId profileId, string name, CancellationToken ct) =>
            throw new NotSupportedException();
        public IReadOnlyList<FlowOS.BuildingBlocks.Domain.Taxonomy.DisciplineTaxonomyEntry> GetDisciplineTaxonomy() => [];
        public Task<PublicPractitionerProfileDto?> GetPublicProfileBySlugAsync(string slug, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetPracticeSinceAsync(PlatformActorId actorId, int? year, CancellationToken ct) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetSocialLinksAsync(PlatformActorId actorId, IReadOnlyDictionary<SocialNetwork, string?> links, CancellationToken ct) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetBioAsync(PlatformActorId id, string? bio, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId id, string city, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetDisplayNameAsync(PlatformActorId id, string displayName, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    // #2933 — the gallery's upload is now two acts, not one: pick, then confirm the crop. A test that
    // stops at the pick asserts nothing about uploading, which is why all four of these had to change
    // when crop was switched on for this surface.
    private static void PickAndConfirm(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, bool expectSheetClosed = false)
    {
        cut.FindComponent<InputFile>()
            .UploadFiles(InputFileContent.CreateFromBinary([1, 2, 3], "photo.jpg", contentType: "image/jpeg"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fu-crop-acts .fu-trigger")));
        cut.Find(".fu-crop-acts .fu-trigger").Click();

        if (expectSheetClosed)
            cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".fsh-sheet")));
    }
}
