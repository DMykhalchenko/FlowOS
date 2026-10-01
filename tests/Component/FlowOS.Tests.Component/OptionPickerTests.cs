using FlowOS.Web.Components.Shared;

namespace FlowOS.Tests.Component;

public sealed class OptionPickerTests : FlowOSTestContext
{
    private static readonly IReadOnlyList<PickerOption<Guid?>> ThreeOptions =
    [
        new(Guid.NewGuid(), "Перший візит"),
        new(Guid.NewGuid(), "Про простір"),
        new(Guid.NewGuid(), "Ціни"),
    ];

    // #6135 — the Clearable "Немає" chip is semantically selected whenever Value is null (exactly the
    // state a freshly-added LearningPath step starts in), but its markup never carried opt-chip--sel or
    // the check glyph: only the Options loop computed isSel. Every chip therefore rendered identical and
    // unselected-looking, which a live tester read as "absolutely uninformative."
    [Fact]
    public void OptionPicker_ClearableChip_ShowsSelected_WhenValueIsNull()
    {
        var cut = Render<OptionPicker<Guid?>>(p => p
            .Add(x => x.Options, ThreeOptions)
            .Add(x => x.Clearable, true)
            .Add(x => x.Value, (Guid?)null));

        var clearChip = cut.Find(".opt-inline .opt-chip");

        Assert.Contains("opt-chip--sel", clearChip.ClassList);
        Assert.Equal("true", clearChip.GetAttribute("aria-checked"));
        Assert.NotNull(clearChip.QuerySelector("svg"));
    }

    [Fact]
    public void OptionPicker_ClearableChip_NotSelected_WhenAnOptionIsPicked()
    {
        var selected = ThreeOptions[0];

        var cut = Render<OptionPicker<Guid?>>(p => p
            .Add(x => x.Options, ThreeOptions)
            .Add(x => x.Clearable, true)
            .Add(x => x.Value, selected.Value));

        var clearChip = cut.Find(".opt-inline .opt-chip");

        Assert.DoesNotContain("opt-chip--sel", clearChip.ClassList);
        Assert.Equal("false", clearChip.GetAttribute("aria-checked"));
        Assert.Null(clearChip.QuerySelector("svg"));
    }

    // #6723 — the Inline container rendered `op-inline` while every rule in app.css was written for
    // `.opt-inline`, so it computed display:block with no gap and chips sat 0px apart at every call
    // site. Both sides were self-consistent, which is why nothing failed: this ties the class the
    // component renders to a rule that actually exists.
    [Fact]
    public void OptionPicker_InlineContainerClass_HasARuleInAppCss()
    {
        var cut = Render<OptionPicker<Guid?>>(p => p
            .Add(x => x.Options, ThreeOptions)
            .Add(x => x.Value, (Guid?)null));

        var containerClass = cut.Find("[role=radiogroup]").ClassList.Single();

        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        var css = File.ReadAllText(Path.Combine(dir!, "src", "Web", "FlowOS.Web", "wwwroot", "css", "app.css"));

        Assert.Contains($"\n.{containerClass} {{", css);
    }

    // #6727 — the add action used to be a dashed chip INSIDE the radiogroup, so it read as one more
    // value to pick. It is an action: outside the group, never a chip, never role=radio.
    [Fact]
    public void OptionPicker_AddNew_IsOutsideTheRadiogroup_AndNotAChip()
    {
        var cut = Render<OptionPicker<Guid?>>(p => p
            .Add(x => x.Options, ThreeOptions)
            .Add(x => x.Value, (Guid?)null)
            .Add(x => x.Required, true)
            .Add(x => x.AddNewLabel, "Додати викладача")
            .Add(x => x.OnAddNew, () => { }));

        var group = cut.Find("[role=radiogroup]");
        Assert.Equal(ThreeOptions.Count, group.QuerySelectorAll("[role=radio]").Length);
        Assert.DoesNotContain("Додати викладача", group.TextContent);

        var add = cut.Find(".op-add");
        Assert.Contains("Додати викладача", add.TextContent);
        Assert.DoesNotContain("opt-chip", add.ClassList);
        Assert.Null(add.GetAttribute("role"));
    }
}
