using System.Text.RegularExpressions;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using Xunit;

namespace FlowOS.Tests.Component;

// #2057 — profile hero regressions: role label follows the ACTIVE facet (not raw role membership),
// the nebula is edge-free, and the avatar overlay is a circle (symmetric inset).
public sealed class ProfileHeroFacetAndCssTests
{
    [Theory]
    [InlineData(AppFacet.Host, false, true)]      // active Host facet → host
    [InlineData(AppFacet.Teacher, true, false)]   // active Teacher, even holding the host role → NOT host (the bug)
    [InlineData(null, true, true)]                // facet unresolved + holds host role → host (fallback)
    [InlineData(null, false, false)]              // facet unresolved + no host role → not host
    public void ResolveIsHost_FollowsActiveFacet_NotRawRole(AppFacet? facet, bool hasHostRole, bool expected)
        => Assert.Equal(expected, PractitionerProfilePage.ResolveIsHost(facet, hasHostRole));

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
        Assert.Contains("mask:", Rule(@"\.pf-nebula"));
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
