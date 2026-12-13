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

    // D49-D10 (#7670): the filter finds a discipline by its synonym, and a word nobody has finds nothing.
    [Fact]
    public void Cloud_Search_FindsADisciplineByItsSynonym()
    {
        var cut = Render<DisciplineMultiSelect>(p => p
            .Add(c => c.Entries, new DisciplineTaxonomyEntry[] { new("Vinyasa", "Wood", Synonyms: ["Power yoga"]), new("Yin", "Water") })
            .Add(c => c.Selected, new HashSet<string>())
            .Add(c => c.Label, "Дисципліни")
            .Add(c => c.Mode, DisciplineMultiSelectMode.Cloud));

        cut.Find(".dms-search input").Input("power yo");

        Assert.Contains("Vinyasa", cut.Find(".dms-panel").TextContent);
        Assert.DoesNotContain("Yin", cut.Find(".dms-panel").TextContent);
    }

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

    private IRenderedComponent<DisciplineMultiSelect> RenderCloud(
        ISet<string> selected, int? max = null, Action<string>? onToggle = null) =>
        Render<DisciplineMultiSelect>(p => p
            .Add(c => c.Entries, Entries)
            .Add(c => c.Selected, selected)
            .Add(c => c.Label, "Дисципліни")
            .Add(c => c.Mode, DisciplineMultiSelectMode.Cloud)
            .Add(c => c.MaxSelected, max)
            .Add(c => c.OnToggle, name => onToggle?.Invoke(name)));

    // #7150 — Cloud is an always-open panel like Inline, but the disciplines are toggle tags: no trigger,
    // no checkbox rows, no select-all. Positive half (tags present) beside the absences in the same render.
    [Fact]
    public void Cloud_RendersTagsNotCheckboxRows_AndNoTriggerOrSelectAll()
    {
        var cut = RenderCloud(new HashSet<string>());

        Assert.Equal(3, cut.FindAll(".dms-cloud button.dms-tag").Count);
        Assert.Empty(cut.FindAll(".dms-trigger"));
        Assert.Empty(cut.FindAll(".dms-row"));
        Assert.Empty(cut.FindAll(".dms-all input"));
        Assert.Single(cut.FindAll(".dms-search input"));
    }

    // Each tag is a focusable toggle whose state a screen reader hears — and a selected tag carries a
    // check glyph, so selection is not colour alone.
    [Fact]
    public void Cloud_Tag_ExposesItsSelectedState_AndMarksSelectionWithAGlyph()
    {
        var cut = RenderCloud(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Ashtanga" });

        var tags = cut.FindAll(".dms-tag");
        Assert.Equal(["false", "true", "false"], tags.Select(t => t.GetAttribute("aria-pressed")));
        Assert.Contains("dms-tag--on", tags[1].GetAttribute("class"));
        Assert.Contains("dms-tag--fire", tags[1].GetAttribute("class"));
        Assert.Single(cut.FindAll(".dms-tag .dms-check"));
        Assert.NotNull(tags[1].QuerySelector(".dms-check"));
        Assert.All(tags, t => Assert.NotNull(t.QuerySelector(".dms-dot")));
    }

    [Fact]
    public void Cloud_ClickingATag_InvokesToggle_WithTheDisciplineName()
    {
        string? toggled = null;
        var cut = RenderCloud(new HashSet<string>(), onToggle: n => toggled = n);

        cut.FindAll(".dms-tag")[2].Click();

        Assert.Equal("Yin", toggled);
    }

    // The cap behaves as it did on the rows: a live N / Max count, unselected tags disabled with the reason
    // as their title, selected tags still togglable, and the limit note below.
    [Fact]
    public void Cloud_AtTheCap_DisablesOnlyUnselectedTags_AndShowsCountAndNote()
    {
        var cut = RenderCloud(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Hatha" }, max: 1);

        Assert.Contains("1", cut.Find(".dms-count").TextContent);
        var tags = cut.FindAll(".dms-tag");
        Assert.Null(tags[0].GetAttribute("disabled"));
        Assert.NotNull(tags[1].GetAttribute("disabled"));
        Assert.NotNull(tags[2].GetAttribute("disabled"));
        Assert.False(string.IsNullOrWhiteSpace(tags[1].GetAttribute("title")));
        Assert.Single(cut.FindAll(".dms-limit-note"));
    }

    [Fact]
    public void Cloud_BelowTheCap_DisablesNothing_AndShowsNoNote()
    {
        var cut = RenderCloud(new HashSet<string>(), max: 3);

        Assert.All(cut.FindAll(".dms-tag"), t => Assert.Null(t.GetAttribute("disabled")));
        Assert.Empty(cut.FindAll(".dms-limit-note"));
        Assert.Single(cut.FindAll(".dms-count"));
    }

    // Search keeps working in the cloud — on the raw name, and the control for it: a miss leaves no tags.
    [Fact]
    public void Cloud_Search_FiltersTheTags()
    {
        var cut = RenderCloud(new HashSet<string>());

        cut.Find(".dms-search input").Input("yin");
        Assert.Equal(["Yin"], cut.FindAll(".dms-tag .dms-name").Select(n => n.TextContent.Trim()));

        cut.Find(".dms-search input").Input("zzz-no-such");
        Assert.Empty(cut.FindAll(".dms-tag"));
    }

    // The cloud is chosen per consumer — Inline keeps the checkbox rows, so the other three Inline consumers
    // (gate, admin, onboarding) are unchanged by #7150.
    [Fact]
    public void Inline_StillRendersCheckboxRows_NotTags()
    {
        var cut = Render<DisciplineMultiSelect>(p => p
            .Add(c => c.Entries, Entries)
            .Add(c => c.Selected, new HashSet<string>())
            .Add(c => c.Label, "Дисципліни")
            .Add(c => c.Mode, DisciplineMultiSelectMode.Inline));

        Assert.Equal(3, cut.FindAll(".dms-row").Count);
        Assert.Empty(cut.FindAll(".dms-tag"));
        Assert.Empty(cut.FindAll(".dms-cloud"));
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
