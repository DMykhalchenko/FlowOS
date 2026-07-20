namespace FlowOS.Tests.Component;

/// <summary>
/// #3063 — proves the guard's comment-stripping narrowed what it READS without narrowing what it
/// CATCHES. The two must be pinned together: a guard reports nothing when the code is clean, and it
/// also reports nothing when it has gone blind, and those are the same green from outside.
///
/// The narrowing itself is #3002's: the first version parsed raw text, so a comment in
/// Profile.razor.css explaining that a plain <c>.pf-av-edit[b-profile]</c> would match nothing was
/// read as a scoped selector — the guard reported, fourteen times, the sentence documenting the bug
/// it exists to catch.
/// </summary>
public sealed class ScopedCssRenderGuardTests
{
    [Fact]
    public void ASelectorAppearingOnlyInAComment_IsNotADeclaration()
    {
        // The Profile.razor.css shape verbatim: prose ABOUT a selector, not a rule.
        var css = """
            /* A plain .pf-av-edit[b-profile] would match nothing — InputFile is a child component,
               so Blazor never stamps b-profile on its markup. Reach it with ::deep instead. */
            .pf-av-overlay[b-profile] { opacity: 0; }
            """;

        var parsed = ScopedCssRenderGuard.ParseScopedComponents(css, "Profile");

        var classes = parsed.SelectMany(c => c.Classes).ToList();
        Assert.DoesNotContain("pf-av-edit", classes);
    }

    [Fact]
    public void ARealScopedSelector_IsStillRead()
    {
        // The other direction, and the one that makes the test above worth anything: had comment
        // stripping eaten the stylesheet, the assertion above would pass for the wrong reason.
        var css = """
            /* documentation mentioning .pf-av-edit[b-profile] */
            .pf-av-overlay[b-profile] { opacity: 0; }
            """;

        var parsed = ScopedCssRenderGuard.ParseScopedComponents(css, "Profile");

        var component = Assert.Single(parsed);
        Assert.Equal("b-profile", component.Scope);
        Assert.Equal("Profile", component.Owner);
        Assert.Contains("pf-av-overlay", component.Classes);
    }

    [Fact]
    public void DeepSelectors_AreExcludedByShapeRatherThanBySpecialCase()
    {
        // `::deep .foo` compiles to `[b-xx] .foo` — the attribute PRECEDES the class, so the
        // scoped-selector pattern cannot match it. Recorded as a test because it is the reason the
        // guard needs no ::deep branch, and a future rewrite of the regex could silently lose it.
        var css = "[b-profile] .fu-input { border: 0; }";

        Assert.Empty(ScopedCssRenderGuard.ParseScopedComponents(css, "Profile"));
    }
}
