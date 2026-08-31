using System.Globalization;
using System.Text.RegularExpressions;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Tests.Component;

// #4798 — the role set grades in ONE direction only (icon-system-spec.md → Role icons): the
// silhouette is identical at every optical tier, and lg (Size >= 28) may ADD the эталон's interior
// detail — the joined hands, the raised arms — on top of it. It may never remove or move anything.
//
// That asymmetry is the whole legibility decision, and nothing in the component enforces it: the
// detail is ~3 grid units wide, which is under 2px at 16, so an `@if` moved one tier down compiles,
// renders, and looks correct at 24 while bringing back the smudge that got the first draft of this
// issue rejected. These tests hold the decision.
public sealed class RoleIconTests : FlowOSTestContext
{
    public static TheoryData<string> Names => ["role-teacher", "role-student", "role-host"];

    [Theory]
    [MemberData(nameof(Names))]
    public void RoleSilhouette_IsIdenticalBelowLarge(string name)
    {
        // 16 = sm, 24 = md — the two tiers every real call site uses (account menu 18–20, AssistRow 16,
        // Collaborations link 16). Nothing may differ between them.
        Assert.Equal(Geometry(name, 16), Geometry(name, 24));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void LargeTier_AddsDetailOnTopOfTheSilhouette_NeverChangesIt(string name)
    {
        var silhouette = Geometry(name, 24);
        var large = Geometry(name, 40);

        // A PREFIX comparison, not a set one: the silhouette's shapes must still be there, in the same
        // order, at the same coordinates. That is what makes "lg only adds" checkable — a set check
        // would pass a glyph whose body had been redrawn as long as the count went up.
        Assert.Equal(silhouette, large[..silhouette.Count]);
        Assert.True(large.Count > silhouette.Count, $"{name} adds nothing at lg — the эталон detail is missing");
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void TheAddedDetail_AppearsOnlyFrom28px(string name)
    {
        // The boundary itself, both sides of it. 27 is the last md size and 28 the first lg one; naming
        // them is what makes an `@if` moved one tier down fail here rather than in someone's eyes.
        Assert.Equal(Geometry(name, 24), Geometry(name, 27));
        Assert.True(Geometry(name, 28).Count > Geometry(name, 27).Count);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void RoleGlyph_IsADrawing_NotTheMissingIconFallback(string name)
    {
        // FlowIcon's switch has a `default` arm — a circle with a plus through it — so a name that
        // does not exist still renders three shapes at the right size and colour. That is why "the
        // svg is not empty" and even "it has three shapes" are both worthless here: the fallback
        // passes them. Compare against the fallback itself.
        var glyph = Geometry(name, 24);
        var missing = Geometry("role-nonexistent", 24);

        Assert.NotEqual(missing, glyph);
        Assert.True(glyph.Count >= 3, $"{name} rendered fewer than 3 shapes");
    }

    [Fact]
    public void TheFallbackThisSetIsComparedAgainst_IsThreeShapes_NotAnEmptySvg()
    {
        // Stated as its own case because the comparison above is only meaningful if the fallback is
        // a real drawing — and because the first draft of this file asserted the opposite ("unknown
        // renders nothing") and failed, which is the only reason anybody looked.
        Assert.Equal(3, Geometry("role-nonexistent", 24).Count);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void RoleGlyph_StaysInsideTheLiveArea(string name)
    {
        // §8: viewBox 24 with 2px padding — the live area is 2…22, and a glyph drawn outside it is
        // clipped by its own container at the tier where it matters most. role-host's arrow heads
        // reach x=2 and x=22 exactly; nothing may go past them.
        foreach (var shape in Geometry(name, 24))
        {
            foreach (var (x, y) in Points(shape))
            {
                Assert.InRange(x, 2.0, 22.0);
                Assert.InRange(y, 2.0, 22.0);
            }
        }
    }

    // The drawing, as the ordered list of every shape's geometry — `d` for paths, centre/radius for a
    // circle. Size is what selects the tier, so rendering at three sizes and comparing these lists is
    // the whole grading question.
    private List<string> Geometry(string name, int size)
    {
        var cut = Render<FlowIcon>(p => p.Add(x => x.Name, name).Add(x => x.Size, size));

        return [.. cut.FindAll("svg > *").Select(e => e.NodeName.ToLowerInvariant() switch
        {
            "circle" => $"circle {e.GetAttribute("cx")} {e.GetAttribute("cy")} {e.GetAttribute("r")}",
            "line" => $"line {e.GetAttribute("x1")} {e.GetAttribute("y1")} {e.GetAttribute("x2")} {e.GetAttribute("y2")}",
            _ => $"path {e.GetAttribute("d")}",
        })];
    }

    // Every POSITION the shape occupies. A path's numbers are not interchangeable — `A rx ry rot
    // large-arc sweep x y` carries two radii and three flags before its endpoint, and a naive "every
    // number must be within 2…22" would both fail on a flag and pass over a real overflow. So walk the
    // commands. Only the ones this icon set actually uses are handled; an unhandled one throws rather
    // than being skipped, because silently ignoring a command is how a bounds test stops testing.
    private static IEnumerable<(double X, double Y)> Points(string shape)
    {
        // Drop the "path "/"circle " prefix first — its own letters would otherwise be read as path
        // commands ('a', 't', 'h' are all valid SVG command letters in lower case).
        var body = shape[(shape.IndexOf(' ') + 1)..];
        var numbers = Regex.Matches(body, @"-?\d+(\.\d+)?")
            .Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture))
            .ToArray();

        if (shape.StartsWith("circle", StringComparison.Ordinal))
        {
            var (cx, cy, r) = (numbers[0], numbers[1], numbers[2]);
            return [(cx - r, cy - r), (cx + r, cy + r)];
        }

        if (shape.StartsWith("line", StringComparison.Ordinal))
        {
            return [(numbers[0], numbers[1]), (numbers[2], numbers[3])];
        }

        var points = new List<(double, double)>();
        var i = 0;
        double lastX = 0, lastY = 0;
        foreach (var command in Regex.Matches(body, "[A-Za-z]").Select(m => m.Value))
        {
            switch (command)
            {
                case "M" or "L":
                    (lastX, lastY) = (numbers[i], numbers[i + 1]);
                    points.Add((lastX, lastY));
                    i += 2;
                    break;
                case "H":
                    lastX = numbers[i];
                    points.Add((lastX, lastY));
                    i += 1;
                    break;
                case "V":
                    lastY = numbers[i];
                    points.Add((lastX, lastY));
                    i += 1;
                    break;
                case "Q":
                    points.Add((numbers[i], numbers[i + 1]));
                    (lastX, lastY) = (numbers[i + 2], numbers[i + 3]);
                    points.Add((lastX, lastY));
                    i += 4;
                    break;
                case "A":
                    // rx ry x-axis-rotation large-arc-flag sweep-flag x y — only the endpoint is a point.
                    (lastX, lastY) = (numbers[i + 5], numbers[i + 6]);
                    points.Add((lastX, lastY));
                    i += 7;
                    break;
                case "Z":
                    break;
                default:
                    throw new NotSupportedException($"Unhandled path command '{command}' in: {body}");
            }
        }

        return points;
    }
}
