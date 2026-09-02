using Bunit;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Tests.Component;

// FlowOS#4104 — the shared discipline-selection component (component-canon §2 — Discipline
// multiselect). Each behaviour the retired DisciplineChips/.ob-disc-row surfaces were verified for
// gets its own test: the Dropdown trigger must actually gate the panel; select-all must toggle every
// filtered entry, not just the visible label; Inline mode must never render a trigger at all (it has
// no open/closed state to gate); and the trigger's empty-state summary must not restate the label
// above it (FlowOS#4964). Deliberately not a count — this line said "Three properties" through six
// later additions, which is what a number in a comment does.
public sealed class DisciplineMultiSelectTests : FlowOSTestContext
{
    private static readonly DisciplineTaxonomyEntry[] Entries =
    [
        new("Hatha", "Wood"),
        new("Ashtanga", "Fire"),
        new("Yin", "Water")
    ];

    [Fact]
    public void Dropdown_StartsClosed_AndOpensOnTriggerClick()
    {
        var cut = Render<DisciplineMultiSelect>(p => p
            .Add(c => c.Entries, Entries)
            .Add(c => c.Selected, new HashSet<string>())
            .Add(c => c.Label, "Дисципліни"));

        Assert.Empty(cut.FindAll(".dms-panel"));

        cut.Find(".dms-trigger").Click();

        Assert.Single(cut.FindAll(".dms-panel"));
    }

    [Fact]
    public void Dropdown_TriggerText_ShowsCountWhenMultipleSelected()
    {
        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Hatha", "Ashtanga" };
        var cut = Render<DisciplineMultiSelect>(p => p
            .Add(c => c.Entries, Entries)
            .Add(c => c.Selected, selected)
            .Add(c => c.Label, "Дисципліни"));

        Assert.Contains("2", cut.Find(".dms-trigger .val").TextContent);
    }

    // FlowOS#4964 — the empty slot rendered `Label`, so together with the `dms-label` span directly
    // above it the control printed the same words twice in its DEFAULT state. The assertion is the
    // RELATIONSHIP, not the copy: whatever the empty summary says, it must not restate the label
    // sitting above it, and it must not be blank — deleting the text would satisfy a bare NotEqual.
    [Fact]
    public void Dropdown_TriggerText_DoesNotRepeatTheLabel_WhenNothingIsSelected()
    {
        const string Label = "Дисципліни";

        var cut = Render<DisciplineMultiSelect>(p => p
            .Add(c => c.Entries, Entries)
            .Add(c => c.Selected, new HashSet<string>())
            .Add(c => c.Label, Label));

        Assert.Equal(Label, cut.Find(".dms-label").TextContent.Trim());

        var summary = cut.Find(".dms-trigger .val").TextContent.Trim();
        Assert.NotEmpty(summary);
        Assert.NotEqual(Label, summary);
    }

    [Fact]
    public void Inline_Mode_RendersNoTrigger_AndPanelIsAlwaysVisible()
    {
        var cut = Render<DisciplineMultiSelect>(p => p
            .Add(c => c.Entries, Entries)
            .Add(c => c.Selected, new HashSet<string>())
            .Add(c => c.Label, "Дисципліни")
            .Add(c => c.Mode, DisciplineMultiSelectMode.Inline));

        Assert.Empty(cut.FindAll(".dms-trigger"));
        Assert.Single(cut.FindAll(".dms-panel"));
    }

    [Fact]
    public void ToggleOne_InvokesCallback_WithTheDisciplineName()
    {
        string? toggled = null;
        var cut = Render<DisciplineMultiSelect>(p => p
            .Add(c => c.Entries, Entries)
            .Add(c => c.Selected, new HashSet<string>())
            .Add(c => c.Label, "Дисципліни")
            .Add(c => c.Mode, DisciplineMultiSelectMode.Inline)
            .Add(c => c.OnToggle, name => toggled = name));

        cut.Find(".dms-row input").Change(true);

        Assert.Equal("Hatha", toggled);
    }

    [Fact]
    public void SelectAll_WhenNoneSelected_InvokesToggleAll_WithTrue()
    {
        bool? all = null;
        var cut = Render<DisciplineMultiSelect>(p => p
            .Add(c => c.Entries, Entries)
            .Add(c => c.Selected, new HashSet<string>())
            .Add(c => c.Label, "Дисципліни")
            .Add(c => c.Mode, DisciplineMultiSelectMode.Inline)
            .Add(c => c.OnToggleAll, v => all = v));

        cut.Find(".dms-all input").Change(true);

        Assert.True(all);
    }

    [Fact]
    public void SelectAll_WhenEverySelected_InvokesToggleAll_WithFalse()
    {
        bool? all = null;
        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Hatha", "Ashtanga", "Yin" };
        var cut = Render<DisciplineMultiSelect>(p => p
            .Add(c => c.Entries, Entries)
            .Add(c => c.Selected, selected)
            .Add(c => c.Label, "Дисципліни")
            .Add(c => c.Mode, DisciplineMultiSelectMode.Inline)
            .Add(c => c.OnToggleAll, v => all = v));

        cut.Find(".dms-all input").Change(true);

        Assert.False(all);
    }

    [Fact]
    public void SelectedRow_IsCheckedAndTonesItsElementDot()
    {
        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Ashtanga" };
        var cut = Render<DisciplineMultiSelect>(p => p
            .Add(c => c.Entries, Entries)
            .Add(c => c.Selected, selected)
            .Add(c => c.Label, "Дисципліни")
            .Add(c => c.Mode, DisciplineMultiSelectMode.Inline));

        var row = cut.FindAll(".dms-row").Single(r => r.TextContent.Contains("Ashtanga"));

        Assert.Contains("dms-on", row.ClassList);
        Assert.True(row.QuerySelector("input[type=checkbox]")!.HasAttribute("checked"));
        Assert.Contains("dms-dot--fire", row.QuerySelector(".dms-dot")!.ClassList);
    }

    [Fact]
    public void IndeterminateJsInteropFailure_DoesNotCrashTheComponent()
    {
        // A stale/mismatched app.js (e.g. a live circuit reconnecting across a deploy) must degrade
        // the tri-state visual, not take the whole page down — the interop call is purely cosmetic.
        JSInterop.SetupVoid("flowosSetIndeterminate", _ => true)
            .SetException(new Microsoft.JSInterop.JSException("boom"));

        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Hatha" };
        var cut = Render<DisciplineMultiSelect>(p => p
            .Add(c => c.Entries, Entries)
            .Add(c => c.Selected, selected)
            .Add(c => c.Label, "Дисципліни")
            .Add(c => c.Mode, DisciplineMultiSelectMode.Inline));

        Assert.Single(cut.FindAll(".dms-panel"));
    }

    [Fact]
    public void Error_RendersInlineMessage()
    {
        var cut = Render<DisciplineMultiSelect>(p => p
            .Add(c => c.Entries, Entries)
            .Add(c => c.Selected, new HashSet<string>())
            .Add(c => c.Label, "Дисципліни")
            .Add(c => c.Error, "place.discipline_unknown"));

        Assert.Contains("place.discipline_unknown", cut.Find(".dms-error").TextContent);
    }
}
