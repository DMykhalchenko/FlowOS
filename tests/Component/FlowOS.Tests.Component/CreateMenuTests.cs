using FlowOS.Web.Components.Shared;

namespace FlowOS.Tests.Component;

// #2467 — the nested create-menu is a SECOND-LEVEL FlowMasterDetail drill-in (component-canon §6b),
// not a self-owned scrim + sheet that becomes a centred panel on wide. The surface (bottom sheet on
// narrow, detail pane on wide) belongs to FlowMasterDetail; CreateMenu supplies only the trigger row
// and the option rows.
public sealed class CreateMenuTests : FlowOSTestContext
{
    [Fact]
    public void Trigger_OpensTheDrillIn_WithHintAndOptions_AndTogglesClosed()
    {
        var cut = Render<CreateMenu>(p => p
            .Add(x => x.TriggerTitle, "Додати подію")
            .Add(x => x.Hint, "Що створюємо?")
            .AddChildContent<AssistRow>(a => a
                .Add(r => r.Title, "Заняття")
                .Add(r => r.Href, "/admin/schedule/new")));

        // Closed: the trigger row only. The drill-in is not open and no option is rendered.
        Assert.Empty(cut.FindAll(".fmd-detail-open"));
        Assert.Empty(cut.FindAll(".cm-options"));
        Assert.Empty(cut.FindAll("a.asr"));

        cut.Find("button.asr").Click();

        // Open: FlowMasterDetail owns the surface (sheet on narrow, pane on wide — one CSS breakpoint).
        Assert.Single(cut.FindAll(".fmd-detail-open"));
        Assert.Equal("Що створюємо?", cut.Find(".cm-hint").TextContent);
        Assert.Contains("Заняття", cut.Find(".cm-options").TextContent);

        // The trigger toggles it shut — there is no scrim to click, because there is no bespoke surface.
        cut.Find("button.asr").Click();
        Assert.Empty(cut.FindAll(".fmd-detail-open"));
        Assert.Empty(cut.FindAll(".cm-options"));
    }

    [Fact]
    public void TheRetiredBespokeSurfaceIsGone()
    {
        // Guards the actual defect (#2467): a hand-rolled scrim/sheet that rendered the drill-in itself
        // and turned into a centred 440px floating panel at ≥720px — a parallel implementation of the
        // very law §6b names this component in. If either class returns, so has the divergence.
        var cut = Render<CreateMenu>(p => p
            .Add(x => x.TriggerTitle, "Додати подію")
            .AddChildContent<AssistRow>(a => a.Add(r => r.Title, "Заняття")));

        cut.Find("button.asr").Click();

        Assert.Empty(cut.FindAll(".cm-scrim"));
        Assert.Empty(cut.FindAll(".cm-sheet"));
        Assert.DoesNotContain("aria-modal", cut.Markup);
    }
}
