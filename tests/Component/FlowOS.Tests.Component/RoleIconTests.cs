using FlowOS.Web.Components.Shared;

namespace FlowOS.Tests.Component;

// #4798 — the role glyphs are the owner's own artwork, traced, and they are the only icons in
// FlowIcon that are filled outlines rather than strokes (icon-system-spec.md → Role icons). Two
// properties carry the whole design and neither is visible in a diff of path data:
//
//   * the DRAWING never changes — same geometry at every optical tier, no detail added or dropped;
//   * the RENDERING does — a traced outline is ~0.5px wide at 16px, so it is stroked in its own
//     colour to bring the weight back, most at sm and none at lg.
//
// Swap those two by accident — grade the drawing, or drop the outline weight — and the icons look
// correct at 24px in review and turn into ghosts on a phone. These tests hold both.
public sealed class RoleIconTests : FlowOSTestContext
{
    public static TheoryData<string> Names => ["role-teacher", "role-student", "role-host"];

    [Theory]
    [MemberData(nameof(Names))]
    public void TheDrawing_IsIdenticalAtEveryOpticalTier(string name)
    {
        // 16 = sm, 24 = md, 40 = lg — one from each band of FlowIcon's own `_tier` split.
        var small = Paths(name, 16);
        var medium = Paths(name, 24);
        var large = Paths(name, 40);

        Assert.Equal(small, medium);
        Assert.Equal(medium, large);
        Assert.NotEmpty(small);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void TheOutline_ThickensAsTheIconShrinks(string name)
    {
        // The mechanism that makes a traced 256px drawing survive at 16. Asserted as an ORDER rather
        // than as three numbers, so tuning the weights stays a design decision and only removing the
        // gradient — or inverting it — fails here.
        var small = Outline(name, 16);
        var medium = Outline(name, 24);
        var large = Outline(name, 40) ?? 0;

        Assert.NotNull(small);
        Assert.NotNull(medium);
        Assert.True(small > medium, $"{name}: sm outline {small} is not heavier than md {medium}");
        Assert.True(medium > large, $"{name}: md outline {medium} is not heavier than lg {large}");
    }

    [Fact]
    public void OnlyTheStudent_CarriesWeightAtTheLargestTier()
    {
        // #4839 — lg is where the tier gradient stops adding weight, so it is where a per-GLYPH
        // difference is visible on its own. Student is the only glyph that still carries an outline
        // there, and this test exists to say that is deliberate rather than a leftover.
        Assert.Null(Outline("role-host", 40));
        Assert.Null(Outline("role-teacher", 40));
        Assert.NotNull(Outline("role-student", 40));
    }

    [Theory]
    [InlineData(16)]
    [InlineData(24)]
    [InlineData(40)]
    public void TheStudent_IsInkedHeavierThanItsSiblings_AtEveryTier(int size)
    {
        // #4839 — measured ink coverage of the 24 box at the shipped fit was teacher 18.2%, bell
        // 16.2%, host 15.0%, STUDENT 9.3%: a narrow standing figure reads far lighter than its
        // siblings in the same header slot. It cannot be fixed by scaling — matching the others
        // would need ~26 units of height inside a 24 viewBox — so the weight is added through the
        // outline the set already uses for exactly this.
        //
        // Pinned as an ORDER, like the tier gradient above: the constant is a design decision and may
        // be retuned, but the student must never fall back to its siblings' weight, which is what
        // silently reintroduces the defect. Ink itself needs rasterisation, so the outline that
        // produces it is the checkable proxy.
        var student = Outline("role-student", size) ?? 0;
        var host = Outline("role-host", size) ?? 0;
        var teacher = Outline("role-teacher", size) ?? 0;

        Assert.True(student > host, $"student outline {student} is not heavier than host {host} at {size}");
        Assert.True(student > teacher, $"student outline {student} is not heavier than teacher {teacher} at {size}");
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void EachGlyph_CarriesItsOwnFitTransform(string name)
    {
        // The three sketches were drawn at different scales; each glyph's transform ends with a fit
        // measured from its rendered bounding box, so the family sits at one optical size. Pasting
        // fresh trace output in without re-measuring is the way that silently breaks — one icon a
        // tenth larger than its neighbours reads as sloppy rather than as a bug, and nobody files it.
        var transform = Group(name, 24).GetAttribute("transform")!;

        Assert.StartsWith("translate(", transform);
        Assert.Contains("scale(0.09375) translate(0,256) scale(0.1,-0.1)", transform);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void EachGlyph_IsTheArtwork_NotTheMissingIconFallback(string name)
    {
        // FlowIcon's switch has a `default` arm — a circle with a plus through it — so a name that
        // does not exist still renders shapes at the right size and colour. "The svg is not empty"
        // therefore proves nothing; comparing against the fallback itself does.
        Assert.NotEqual(Paths("role-nonexistent", 24), Paths(name, 24));
    }

    [Fact]
    public void TheFallbackThisSetIsComparedAgainst_IsARealDrawing_NotAnEmptySvg()
    {
        // Stated as its own case because the comparison above is only meaningful if the fallback
        // draws something — and because an earlier version of this file asserted the opposite
        // ("unknown renders nothing") and failed, which is the only reason anybody looked.
        var cut = Render<FlowIcon>(p => p.Add(x => x.Name, "role-nonexistent").Add(x => x.Size, 24));

        Assert.NotEmpty(cut.FindAll("svg > *"));
    }

    private AngleSharp.Dom.IElement Group(string name, int size)
    {
        var cut = Render<FlowIcon>(p => p.Add(x => x.Name, name).Add(x => x.Size, size));

        return cut.Find("svg > g");
    }

    // The drawing itself: every path's `d`, in order. Nothing about how it is painted.
    private List<string> Paths(string name, int size)
    {
        var cut = Render<FlowIcon>(p => p.Add(x => x.Name, name).Add(x => x.Size, size));

        return [.. cut.FindAll("svg path").Select(e => e.GetAttribute("d") ?? string.Empty)];
    }

    // How it is painted: the outline weight, or null when the glyph is filled with no stroke at all.
    private int? Outline(string name, int size)
    {
        var group = Group(name, size);
        if (group.GetAttribute("stroke") is not "currentColor")
            return null;

        return int.Parse(group.GetAttribute("stroke-width")!);
    }
}
