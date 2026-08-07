using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace FlowOS.Tests.Component;

// The shared role-projection Profile (page-canon §5a). Avatar rendering migrated here from the retired
// ProfilePage (#1331 regressions preserved: the file input keeps the hidden class; the edit affordance
// only appears in own mode).
public sealed class ProfileComponentTests : FlowOSTestContext
{
    private static EventCallback<CroppedImage> NoopAvatar(object receiver) =>
        EventCallback.Factory.Create<CroppedImage>(receiver, static _ => { });

    [Fact]
    public void ShowsInitial_WhenNoAvatar()
    {
        var cut = Render<Profile>(p => p
            .Add(c => c.DisplayName, "Daria Koval")
            .Add(c => c.RoleLabel, "Викладач"));

        // Profile renders the shared FlowAvatar SVG (#1902): the initial shows as an SVG <text>, no <image>.
        Assert.Empty(cut.FindAll("image"));
        Assert.Contains("D", cut.Find("text").TextContent);
    }

    [Fact]
    public void ShowsAvatarImage_WhenAvatarRefSet()
    {
        var cut = Render<Profile>(p => p
            .Add(c => c.DisplayName, "Daria Koval")
            .Add(c => c.AvatarRef, "p.abc123.def456"));

        // FlowAvatar clips the photo into the ring via an SVG <image href="/media/…">.
        var img = cut.Find("image");
        Assert.Equal("/media/p.abc123.def456", img.GetAttribute("href"));
    }

    // #2933 — the avatar is a FlowUpload now, so the input it renders is FlowUpload's (`.fu-input`, hidden
    // by `.fu ::deep .fu-input`), not the hand-rolled `.pf-av-input` #1331 guarded. The regression intent
    // survives the migration: an own-mode avatar still offers a file input, and the label still carries the
    // class the styling hangs on — handed through `TriggerClass` instead of written here.
    [Fact]
    public void OwnMode_WithAvatarHandler_RendersFlowUploadsHiddenFileInput()
    {
        var cut = Render<Profile>(p => p
            .Add(c => c.DisplayName, "Daria Koval")
            .Add(c => c.OwnEditable, true)
            .Add(c => c.OnAvatarCropped, NoopAvatar(this)));

        var input = cut.Find("input[type=file]");
        Assert.Contains("fu-input", input.ClassName ?? string.Empty);

        // The trigger is the LABEL, and `for` must point at that input — the avatar's whole affordance is
        // the click landing on the photo (#2487).
        var label = cut.Find("label.pf-av-edit");
        Assert.Equal(input.GetAttribute("id"), label.GetAttribute("for"));
    }

    // The crop is the reason this migration happened: the avatar renders into a ROUND frame, so something
    // was always deciding which part of a face to show. `Square` is what hands that choice back.
    [Fact]
    public void OwnMode_Avatar_CropsSquare()
    {
        var cut = Render<Profile>(p => p
            .Add(c => c.DisplayName, "Daria Koval")
            .Add(c => c.OwnEditable, true)
            .Add(c => c.OnAvatarCropped, NoopAvatar(this)));

        Assert.Equal(CropShape.Square, cut.FindComponent<FlowUpload>().Instance.CropShape);
    }

    // #2487 — "you cannot press this" lives on the LABEL, because InputFile's `disabled` renders
    // unconditionally. The avatar had that bug; it must not re-acquire it by delegating the label away.
    [Fact]
    public void OwnMode_AvatarBusy_DisablesTheLabel()
    {
        var cut = Render<Profile>(p => p
            .Add(c => c.DisplayName, "Daria Koval")
            .Add(c => c.OwnEditable, true)
            .Add(c => c.AvatarBusy, true)
            .Add(c => c.OnAvatarCropped, NoopAvatar(this)));

        var label = cut.Find("label.pf-av-edit");
        Assert.Contains("fu-trigger--disabled", label.ClassName ?? string.Empty);
        Assert.Equal("true", label.GetAttribute("aria-disabled"));
        Assert.NotEmpty(cut.FindAll(".pf-av-busy"));
    }

    [Fact]
    public void PeerMode_HasNoEditAffordances()
    {
        var cut = Render<Profile>(p => p
            .Add(c => c.DisplayName, "Daria Koval")
            .Add(c => c.AvatarRef, "p.abc123.def456")
            .Add(c => c.OwnEditable, false)
            .Add(c => c.OnAvatarCropped, NoopAvatar(this)));

        Assert.Empty(cut.FindAll(".pf-av-edit"));
        Assert.Empty(cut.FindAll("input[type=file]"));
        Assert.Empty(cut.FindAll(".pf-loc-add"));
        Assert.Empty(cut.FindAll("a.pf-edit"));
    }

    // #2823 — a page that supplies EditHref (the practitioner profile) folds every per-field edit behind
    // ONE «Edit» button → the §4a drum; no scattered inline location editor.
    [Fact]
    public void OwnMode_WithEditHref_ShowsSingleEditButton_NoInlineLocationEditor()
    {
        var cut = Render<Profile>(p => p
            .Add(c => c.DisplayName, "Daria Koval")
            .Add(c => c.OwnEditable, true)
            .Add(c => c.Location, "Kyiv")
            .Add(c => c.EditHref, "/practitioner/profile/edit"));

        Assert.Equal("/practitioner/profile/edit", cut.Find("a.pf-edit").GetAttribute("href"));
        Assert.Empty(cut.FindAll(".pf-loc-add"));
        Assert.Empty(cut.FindAll(".pf-loc-edit"));
    }

    // #3654 — `Location` used to also render as a standalone `.pf-loc-line` right above the Edit button,
    // duplicating the city verbatim under the pf-meta line the caller already builds it into
    // (ProfileMetaFormatter). The component must never render the city a second time on its own account.
    [Fact]
    public void OwnMode_WithEditHref_NeverRendersASecondStandaloneLocationLine()
    {
        var cut = Render<Profile>(p => p
            .Add(c => c.DisplayName, "Daria Koval")
            .Add(c => c.OwnEditable, true)
            .Add(c => c.Location, "Kyiv")
            .Add(c => c.MetaPrimary, (IReadOnlyList<string>)["Kyiv", "3 роки практики"])
            .Add(c => c.EditHref, "/practitioner/profile/edit"));

        Assert.Empty(cut.FindAll(".pf-loc-line"));
        Assert.Equal("Kyiv · 3 роки практики", cut.Find(".pf-meta").TextContent.Trim());
    }

    // The student profile (no EditHref, no edit drum) keeps its inline location editor — #2823 must not
    // regress the shared component's other consumer.
    [Fact]
    public void OwnMode_WithoutEditHref_KeepsInlineLocationEditor()
    {
        var cut = Render<Profile>(p => p
            .Add(c => c.DisplayName, "Ivan Les")
            .Add(c => c.OwnEditable, true)
            .Add(c => c.OnLocationSaved, EventCallback.Factory.Create<string>(this, static _ => { })));

        Assert.NotEmpty(cut.FindAll(".pf-loc-add"));
        Assert.Empty(cut.FindAll("a.pf-edit"));
    }

    [Fact]
    public void Student_HasNoGallery_EvenWhenRefsSupplied()
    {
        var cut = Render<Profile>(p => p
            .Add(c => c.DisplayName, "Ivan Les")
            .Add(c => c.ShowGallery, false)
            .Add(c => c.GalleryRefs, new[] { "g.one", "g.two" }));

        Assert.Empty(cut.FindAll(".pf-gallery-wrap"));
    }

    [Fact]
    public void OwnMode_EmptyGallery_StillShowsEditEntryPoint()
    {
        // #2324 — before this fix, an own-mode practitioner with zero photos had no way to ever add
        // the first one from Profile itself (the whole gallery section was hidden on Count == 0).
        var cut = Render<Profile>(p => p
            .Add(c => c.DisplayName, "Daria Koval")
            .Add(c => c.ShowGallery, true)
            .Add(c => c.GalleryRefs, Array.Empty<string>())
            .Add(c => c.OwnEditable, true)
            .Add(c => c.GalleryEditHref, "/practitioner/profile/edit?active=gallery"));

        var link = cut.Find(".pf-gallery-edit");
        Assert.Equal("/practitioner/profile/edit?active=gallery", link.GetAttribute("href"));
        Assert.Empty(cut.FindAll(".gallery")); // no drum to render — zero photos
    }

    [Fact]
    public void PeerMode_EmptyGallery_RendersNothing()
    {
        // Unlike own-mode, a peer viewing an empty gallery still sees nothing — only the owner needs
        // the empty-state entry point (#2324).
        var cut = Render<Profile>(p => p
            .Add(c => c.DisplayName, "Daria Koval")
            .Add(c => c.ShowGallery, true)
            .Add(c => c.GalleryRefs, Array.Empty<string>())
            .Add(c => c.OwnEditable, false));

        Assert.Empty(cut.FindAll(".pf-gallery-wrap"));
    }

    [Fact]
    public void NeverRendersTrust()
    {
        // Довіра is never shown on a profile (page-canon §5a) — no trust/reviews leak through.
        var cut = Render<Profile>(p => p
            .Add(c => c.DisplayName, "Daria Koval")
            .Add(c => c.RoleLabel, "Викладач")
            .Add(c => c.MetaPrimary, new[] { "Київ", "практикує 8 років", "320 занять" }));

        Assert.DoesNotContain("Довіра", cut.Markup);
        Assert.DoesNotContain("trust", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RendersTheAmbientNebulaLayer_BehindTheHeroContentWrapper()
    {
        // #1988 — the ambient nebula CSS (page-canon §5a) already existed with element-specific
        // gradients, but the <div class="pf-nebula"> element was never added to the markup, so it
        // never rendered at all: the "aura" was only the small avatar-scoped FlowAvatar cloud.
        var cut = Render<Profile>(p => p
            .Add(c => c.DisplayName, "Daria Koval")
            .Add(c => c.PrimaryElement, "fire"));

        Assert.Single(cut.FindAll(".pf-nebula"));
        Assert.Contains("pf-hero--fire", cut.Find(".pf-hero").ClassName);

        // .pf-nebula must render BEFORE .pf-hero-content in DOM order — a negative z-index on the
        // nebula itself does not reliably paint in this rendering path (confirmed empirically: it
        // silently fails to render at all here), so painting order relies on DOM order instead.
        var heroMarkup = cut.Find(".pf-hero").InnerHtml;
        Assert.True(heroMarkup.IndexOf("pf-nebula", StringComparison.Ordinal) <
            heroMarkup.IndexOf("pf-hero-content", StringComparison.Ordinal));
    }
}
