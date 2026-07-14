using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Profile;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Xunit;

namespace FlowOS.Tests.Component;

// #2057 — profile hero regressions: role label follows the ACTIVE facet (not raw role membership),
// the nebula is edge-free, and the avatar overlay is a circle (symmetric inset).
public sealed class ProfileHeroFacetAndCssTests
{
    // #2057, tightened by #2762. The hero follows the ACTIVE facet and nothing else — the raw-role fallback
    // for the unresolved window is gone, because it was load-bearing (it papered over a missing subscription)
    // and it showed a Teacher-active host the Host hero. Unresolved is now simply "not host yet"; the page
    // re-resolves and reloads when ActiveFacetRoles.Changed fires (see ActiveFacetRolesTests).
    [Theory]
    [InlineData(AppFacet.Host, true)]       // active Host facet → host
    [InlineData(AppFacet.Teacher, false)]   // active Teacher, even holding the host role → NOT host (the bug)
    [InlineData(null, false)]               // facet unresolved → not host (no raw-role guess)
    public void ResolveIsHost_IsTrueOnlyWhenTheHostFacetIsActive(AppFacet? facet, bool expected)
        => Assert.Equal(expected, PractitionerProfilePage.ResolveIsHost(facet));

    // #2647 — FacetRoutes.Profile maps BOTH Teacher and Host to /practitioner/profile (the shared
    // role-profile destination, page-canon §5a), but the page's own authorization policy only accepted
    // Teacher — a Host-only account (no Teacher facet activated) was routed here by the nav-dock itself
    // straight into a 403. The page must accept whichever policy actually allows Host, not the narrow
    // Teacher-only "practitioner" policy the rest of the folder uses.
    [Fact]
    public void AuthorizePolicy_AcceptsHostAsWellAsTeacher()
    {
        // Two [Authorize] attributes stack on this class (the page's own policy-scoped one, plus the
        // bare one every page under Components/Pages inherits from Components/Pages/_Imports.razor) —
        // that's fine at runtime (they combine with AND: authenticated AND (Teacher or Host)), but
        // GetCustomAttribute<T>() throws on ambiguity, so assert over all of them.
        var attributes = typeof(PractitionerProfilePage).GetCustomAttributes<AuthorizeAttribute>().ToList();
        Assert.Contains(attributes, a => a.Policy == AuthorizationPolicies.PractitionerOrHost);
        Assert.DoesNotContain(attributes, a => a.Policy == AuthorizationPolicies.Practitioner);
    }

    [Fact]
    public void AvatarOverlay_IsSquare_NotElliptical()
    {
        var body = Rule(@"\.pf-av-overlay,\s*\.pf-av-busy");
        Assert.Contains("inset: 0;", body);
        Assert.DoesNotContain("16px", body);   // the old asymmetric inset made it an ellipse
    }

    [Fact]
    public void Nebula_IsEdgeFree_ViaAFadeMask()
    {
        // #2490 — strengthened: it is not enough that SOME mask exists. The old rule faded only the
        // BOTTOM, and the cloud was capped to the content column, so on a wide screen the aura read as a
        // tinted panel with two hard vertical edges down the middle of the page. An ambient field has no
        // boundary you can point at: the moment you can see where it stops, it has become a box.
        var nebula = Rule(@"\.pf-nebula");

        Assert.Contains("mask-image:", nebula);
        Assert.Contains("to bottom", nebula);   // the bottom dissolves into the content below…
        Assert.Contains("to right", nebula);    // …and the sides dissolve into the paper
        Assert.Contains("100vw", nebula);       // spans the window, not the column
    }

    [Fact]
    public void Hero_IsFullBleedToTheWindow_NotJustOutOfThePadding()
    {
        // The clip is what actually caged the cloud: .pf-hero has overflow:hidden, so a 100vw nebula is
        // still cut to the hero's own box. Escaping .flow-content's padding is not the same as escaping
        // the centred column (#2490).
        var hero = Rule(@"\.pf-hero");

        Assert.Contains("100vw", hero);
        Assert.Contains("50% - 50vw", hero);
    }

    private static string Rule(string selectorPattern)
    {
        var match = Regex.Match(ReadCss(), selectorPattern + @"\s*\{(?<body>[^}]*)\}");
        Assert.True(match.Success, $"CSS rule '{selectorPattern}' not found in Profile.razor.css");
        return match.Groups["body"].Value;
    }

    private static string ReadCss()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!,
            "src", "Web", "FlowOS.Web", "Components", "Shared", "Profile.razor.css"));
    }
}
