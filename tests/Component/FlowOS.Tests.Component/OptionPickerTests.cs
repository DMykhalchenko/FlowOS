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

        var clearChip = cut.Find(".op-inline .opt-chip");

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

        var clearChip = cut.Find(".op-inline .opt-chip");

        Assert.DoesNotContain("opt-chip--sel", clearChip.ClassList);
        Assert.Equal("false", clearChip.GetAttribute("aria-checked"));
        Assert.Null(clearChip.QuerySelector("svg"));
    }
}
