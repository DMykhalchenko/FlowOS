using System.Text.RegularExpressions;
using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// #1988 — the discipline-light nebula's filament paths reached out to r≈51 in the 100x100 viewBox,
// whose flat edges sit at exactly r=50. The SVG's own viewBox hard-clips anything past that boundary,
// so paths reaching/exceeding r=50 in the cardinal directions got clipped flush at the edges while the
// (untouched) diagonal/corner directions stayed soft — a visible rounded-square halo around the avatar
// instead of an organic circular fade. Filaments must stay well inside r=50 so the blur (stdDeviation
// 3.3, ~3σ≈10 spread) fully fades before reaching the viewBox boundary in every direction.
public sealed class FlowAvatarTests : FlowOSTestContext
{
    private const double Cx = 50, Cy = 50;
    private const double SafeMaxRadius = 45; // r=38 path bound + ~half the max stroke width, well under 50

    [Fact]
    public void NebulaFilaments_StayWellInsideTheViewBox_NoHardEdgeClip()
    {
        var cut = Render<FlowAvatar>(p => p
            .Add(c => c.FirstLetter, "D")
            .Add(c => c.Disciplines, new Dictionary<string, double> { ["wood"] = 1.0, ["fire"] = 0.6 })
            .Add(c => c.Practice, 80)
            .Add(c => c.Size, 96));

        var paths = cut.FindAll("path");
        Assert.NotEmpty(paths);

        foreach (var path in paths)
        {
            var d = path.GetAttribute("d") ?? "";
            foreach (Match m in Regex.Matches(d, @"(-?\d+(?:\.\d+)?)\s+(-?\d+(?:\.\d+)?)"))
            {
                var x = double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                var y = double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
                var radius = Math.Sqrt(Math.Pow(x - Cx, 2) + Math.Pow(y - Cy, 2));
                Assert.True(radius <= SafeMaxRadius,
                    $"Filament point ({x}, {y}) is at radius {radius:F1} from centre — exceeds the safe {SafeMaxRadius} bound and would clip against the viewBox edge (#1988).");
            }
        }
    }

    // #4006 — Build() computed filament/haze counts purely from Practice, with zero reference to Size,
    // so a 32px list-row avatar paid the same render cost as a 140px hero. Below IconSizeThreshold the
    // nebula must degrade to the dominant discipline colour only, with fewer filaments and no haze.
    [Fact]
    public void IconSize_DegradesToDominantColourOnly_FewerFilaments_NoHaze()
    {
        var disciplines = new Dictionary<string, double> { ["wood"] = 1.0, ["fire"] = 0.6, ["water"] = 0.3 };

        var icon = Render<FlowAvatar>(p => p
            .Add(c => c.FirstLetter, "D")
            .Add(c => c.Disciplines, disciplines)
            .Add(c => c.Practice, 80)
            .Add(c => c.Size, 32));

        var large = Render<FlowAvatar>(p => p
            .Add(c => c.FirstLetter, "D")
            .Add(c => c.Disciplines, disciplines)
            .Add(c => c.Practice, 80)
            .Add(c => c.Size, 96));

        var iconPaths = icon.FindAll("path");
        var largePaths = large.FindAll("path");
        Assert.NotEmpty(iconPaths);
        Assert.True(iconPaths.Count < largePaths.Count,
            $"icon-size ({iconPaths.Count} filaments) should render fewer filaments than large ({largePaths.Count}).");

        var iconColours = iconPaths.Select(p => p.GetAttribute("stroke")).Distinct();
        Assert.Single(iconColours);

        var iconHaze = icon.FindAll("g[filter*='nbf'] circle");
        Assert.Empty(iconHaze);
    }

    // Ambient (profile-hero full-bleed) is never icon-sized — the degradation must not apply there
    // even when a caller passes a small Size, since Ambient ignores Size for layout entirely.
    [Fact]
    public void Ambient_IsExemptFromIconSizeDegradation()
    {
        var cut = Render<FlowAvatar>(p => p
            .Add(c => c.FirstLetter, "D")
            .Add(c => c.Disciplines, new Dictionary<string, double> { ["wood"] = 1.0, ["fire"] = 0.6 })
            .Add(c => c.Practice, 80)
            .Add(c => c.Ambient, true)
            .Add(c => c.Size, 32));

        var haze = cut.FindAll("g[filter*='nbf'] circle");
        Assert.NotEmpty(haze);
    }

    // #4015 — the nebula seed was built from string.GetHashCode(), which .NET randomizes per PROCESS,
    // so an identical person rendered a different nebula after every restart despite the "deterministic
    // per person" contract (avatar-nebula-ring.md, TRC-AVATAR-001). StableHash replaces it with a fixed
    // FNV-1a fold; asserting it against the known FNV-1a value for a literal string is what a
    // GetHashCode()-based seed could never do, since that value changes every run.
    [Theory]
    [InlineData("", 2166136261)]
    [InlineData("D|fire|28", 2015722101)]
    public void StableHash_MatchesFixedFnv1a_NotProcessRandomized(string input, uint expected)
        => Assert.Equal(unchecked((int)expected), FlowAvatar.StableHash(input));
}
