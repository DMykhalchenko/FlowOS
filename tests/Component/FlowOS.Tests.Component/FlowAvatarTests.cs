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
}
