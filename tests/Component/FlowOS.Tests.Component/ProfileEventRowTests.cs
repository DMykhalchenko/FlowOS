using System.Text.RegularExpressions;
using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// ProfileEventRow — the light static sibling of FlowFeedItem (component-canon §6): teacher/studio
// focus, a completed (attended) variant, and NONE of fc-card's live-feed affordances.
public sealed class ProfileEventRowTests : FlowOSTestContext
{
    [Fact]
    public void TeacherFocus_RendersCircleAvatar_PersonTitle_NoSquircle()
    {
        var cut = Render<ProfileEventRow>(ps => ps
            .Add(p => p.Focus, ProfileEventFocus.Teacher)
            .Add(p => p.Element, "fire")
            .Add(p => p.Initial, "Х")
            .Add(p => p.Context, "Зал А · Вечірня Виньяса")
            .Add(p => p.Title, "Харитина Мамій")
            .Add(p => p.Trailing, "18:00"));

        // #5483 — the row must actually compose FlowAvatar (component-canon §6), not a hand-rolled span:
        // the nebula aura gradient ("nbo-…") only renders when FlowAvatar has a discipline → _hasAura.
        Assert.DoesNotContain("per-av--sq", cut.Find(".per-av").GetAttribute("class"));
        Assert.Contains("nbo-", cut.Markup);
        Assert.Equal("Х", cut.Find(".per-av svg").GetAttribute("aria-label"));
        Assert.Equal("Харитина Мамій", cut.Find(".per-title").TextContent);
        Assert.Equal("18:00", cut.Find(".per-when").TextContent);
    }

    [Fact]
    public void StudioFocus_RendersSquircleAvatar()
    {
        var cut = Render<ProfileEventRow>(ps => ps
            .Add(p => p.Focus, ProfileEventFocus.Studio)
            .Add(p => p.Element, "wood")
            .Add(p => p.Title, "Sunrise Yoga"));

        // The squircle clip lives on the wrapper — FlowAvatar itself is always a circle (§7).
        Assert.Contains("per-av--sq", cut.Find(".per-av").GetAttribute("class"));
        Assert.Equal("Sunrise Yoga", cut.Find(".per-title").TextContent);
    }

    // #5487 — asserting the `per-av--sq` CLASS (above) is not enough: a `border-radius` clip only
    // removes paint in the box's CORNER region, and FlowAvatar deliberately paints nothing there
    // (its outer glow/core/filaments all stay within r<50 of a 0 0 100 100 viewBox — the corner is
    // at r≈70.7, #1988). So `.per-av--sq` alone is invisible unless `.per-av` itself paints a
    // boundary that the radius actually clips. This reads the real CSS rule, the only thing that
    // can catch a regression the class-presence test cannot.
    [Fact]
    public void PerAvWrapper_PaintsABorder_SoTheRadiusClipHasSomethingToClip()
    {
        var rule = ExtractRuleBlock(ReadProfileEventRowCss(), @"\.per-av\s");

        // "border:" not "border" — the rule also declares "border-radius: 50%" for the circle clip
        // itself, which contains the substring "border" and would make this assertion pass even
        // with the actual stroke declaration deleted (verified by mutation).
        Assert.Contains("border:", rule);
    }

    [Fact]
    public void WithAvatarRef_ComposesFlowAvatarPhoto()
    {
        // #5483 — AvatarRef must reach FlowAvatar as an SVG <image>, the same photo path every other
        // avatar-bearing surface uses (component-canon §7), not a dropped parameter.
        var cut = Render<ProfileEventRow>(ps => ps
            .Add(p => p.Title, "Харитина Мамій")
            .Add(p => p.AvatarRef, "p.abc123.def456"));

        var img = cut.Find("image");
        Assert.Equal("/media/p.abc123.def456?variant=thumbnail", img.GetAttribute("href"));
    }

    [Fact]
    public void Completed_MarksRow_ShowsAttended_NoTrailingWhen()
    {
        var cut = Render<ProfileEventRow>(ps => ps
            .Add(p => p.Completed, true)
            .Add(p => p.Title, "Корнелій Петришин")
            .Add(p => p.Trailing, "18:00")); // ignored when Completed

        Assert.Contains("per--completed", cut.Find(".per").GetAttribute("class"));
        Assert.Contains("Attended", cut.Find(".per-status").TextContent);
        Assert.Empty(cut.FindAll(".per-when")); // Trailing suppressed by Completed
    }

    [Fact]
    public void UnknownElement_FallsBackToNeutral_NoAura()
    {
        // An unrecognised element (or none) must reach FlowAvatar as an EMPTY Disciplines dict, not a
        // synthetic "neutral" key — FlowAvatar spec: empty ⇒ no aura at all, never a grey default.
        var cut = Render<ProfileEventRow>(ps => ps
            .Add(p => p.Element, "plasma")
            .Add(p => p.Title, "X"));

        Assert.DoesNotContain("nbo-", cut.Markup);
    }

    [Fact]
    public void IsALightSibling_NoCapacityDots_NoChevron_NoOpenButton()
    {
        var cut = Render<ProfileEventRow>(ps => ps
            .Add(p => p.Title, "Sunrise Yoga")
            .Add(p => p.Trailing, "завтра\n09:00"));

        Assert.Empty(cut.FindAll(".fc-dot"));   // no capacity meter
        Assert.Empty(cut.FindAll(".fc-open"));  // no open-detail chevron
        Assert.Empty(cut.FindAll("button"));    // static record — nothing interactive
    }

    private static string ReadProfileEventRowCss()
    {
        var path = Path.Combine(FindRepoRoot(),
            "src", "Web", "FlowOS.Web", "Components", "Shared", "ProfileEventRow.razor.css");
        Assert.True(File.Exists(path), $"ProfileEventRow.razor.css not found at {path}");
        return File.ReadAllText(path);
    }

    private static string ExtractRuleBlock(string css, string selectorPattern)
    {
        var match = Regex.Match(css, selectorPattern + @"\{(?<body>[^}]*)\}");
        Assert.True(match.Success, $"CSS rule matching '{selectorPattern}' not found in ProfileEventRow.razor.css");
        return match.Groups["body"].Value;
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;
            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }
        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
