using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// F1c — the Стрічка ring + feed toolbar (component-canon §6a).
public sealed class FlowFeedComponentsTests : FlowOSTestContext
{
    private static readonly IReadOnlyList<FlowFeedTab> ThreeTabs =
    [
        new("actual", "Актуальне", 4),
        new("schedule", "Розклад", null),
        new("studio", "Студія", 2),
    ];

    [Fact]
    public void Ring_CentresActive_AndPeeksNeighbours()
    {
        var cut = Render<FlowFeedGroupBar>(ps => ps
            .Add(p => p.Tabs, ThreeTabs)
            .Add(p => p.ActiveId, "schedule"));

        Assert.Contains("fr-active", cut.Markup);
        Assert.Contains("Розклад", cut.Markup);          // active centred
        Assert.Contains("Актуальне", cut.Markup);        // prev peek (wraps)
        Assert.Contains("Студія", cut.Markup);           // next peek
        Assert.Contains("fr-prev", cut.Markup);
        Assert.Contains("fr-next", cut.Markup);
    }

    [Fact]
    public void Ring_SingleTab_HasNoPeeks()
    {
        var cut = Render<FlowFeedGroupBar>(ps => ps
            .Add(p => p.Tabs, new[] { new FlowFeedTab("actual", "Актуальне", 1) })
            .Add(p => p.ActiveId, "actual"));

        Assert.Contains("fr-active", cut.Markup);
        Assert.DoesNotContain("fr-peek", cut.Markup);
    }

    // #1984-adjacent regression: FlowFeedGroupBar forwarded ActiveId to FlowRing as `ActiveId="ActiveId"`
    // (no @), which Razor compiles as the literal string "ActiveId" rather than the parameter's value.
    // FlowRing's IndexOf never matched, so it silently fell back to index 0 — the ring always centred
    // the *first* tab regardless of ActiveId, decoupled from whatever feed group was actually active.
    // `Assert.Contains(label, cut.Markup)` in the test above doesn't catch this: all three labels are
    // present in the markup (active + both peeks) regardless of which one is centred.
    [Fact]
    public void ActiveTab_IsTheOneCentredInTheRing_NotJustTheFirst()
    {
        var cut = Render<FlowFeedGroupBar>(ps => ps
            .Add(p => p.Tabs, ThreeTabs)
            .Add(p => p.ActiveId, "schedule"));

        Assert.Equal("Розклад", cut.Find(".fr-active-label").TextContent);
    }

    [Fact]
    public void Toolbar_ConsumerFeed_KeepsFullSearch_AndOmitsCreate()
    {
        var cut = Render<FlowFeedToolbar>(ps => ps.Add(p => p.AllowsCreate, false));

        Assert.Contains("type=\"search\"", cut.Markup);  // search always open for consumers
        Assert.DoesNotContain("Створити", cut.Markup);
    }

    [Fact]
    public void Toolbar_CreatorFeed_CollapsesSearch_AndCarriesCreate()
    {
        var cut = Render<FlowFeedToolbar>(ps => ps.Add(p => p.AllowsCreate, true));

        // Labels are localized (#2016): under the invariant/EN test culture they render in English,
        // never the previously-hardcoded Ukrainian.
        Assert.Contains("Create", cut.Markup);
        Assert.DoesNotContain("Створити", cut.Markup);
        Assert.DoesNotContain("type=\"search\"", cut.Markup);  // collapsed behind the лупа until expanded
        Assert.Contains("ftb-icon", cut.Markup);
    }

    [Fact]
    public void Toolbar_CreatorCreate_OpensRoleSheetOfEventTypes()
    {
        var cut = Render<FlowFeedToolbar>(ps => ps
            .Add(p => p.AllowsCreate, true)
            .Add(p => p.IsHost, true));

        cut.Find(".ftb-create").Click();

        // Event types + host hint are localized (#2016) — English under the test culture.
        Assert.Contains("ftb-sheet", cut.Markup);
        Assert.Contains("Class", cut.Markup);
        Assert.Contains("Masterclass", cut.Markup);
        Assert.Contains("Space", cut.Markup);            // host-specific hint ("Space & instructor…")
        Assert.DoesNotContain("Заняття", cut.Markup);
    }
}
