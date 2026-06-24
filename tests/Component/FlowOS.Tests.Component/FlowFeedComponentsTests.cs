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

        Assert.Contains("Створити", cut.Markup);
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

        Assert.Contains("ftb-sheet", cut.Markup);
        Assert.Contains("Заняття", cut.Markup);
        Assert.Contains("Майстер-клас", cut.Markup);
        Assert.Contains("Зал і викладач", cut.Markup);   // host-specific hint
    }
}
