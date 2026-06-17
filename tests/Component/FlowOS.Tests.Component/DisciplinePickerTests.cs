using FlowOS.Modules.Practitioner.Application.Taxonomy;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Tests.Component;

public sealed class DisciplinePickerTests : FlowOSTestContext
{
    private static readonly IReadOnlyList<DisciplineTaxonomyEntry> Entries =
    [
        new("Hatha Yoga", "Earth"),
        new("Vinyasa",    "Wood"),
        new("Hot Yoga",   "Fire"),
    ];

    [Fact]
    public void Select_ValidDiscipline_EmitsEntry()
    {
        DisciplineTaxonomyEntry? captured = null;

        var cut = Render<DisciplinePicker>(p => p
            .Add(x => x.Entries, Entries)
            .Add(x => x.SelectedChanged, entry => captured = entry));

        cut.Find("select").Change("Vinyasa");

        Assert.NotNull(captured);
        Assert.Equal("Vinyasa", captured!.Name);
        Assert.Equal("Wood", captured.Element);
    }

    [Fact]
    public void Select_PlaceholderOption_EmitsNull()
    {
        DisciplineTaxonomyEntry? captured = new("Vinyasa", "Wood");

        var cut = Render<DisciplinePicker>(p => p
            .Add(x => x.Entries, Entries)
            .Add(x => x.Selected, captured)
            .Add(x => x.SelectedChanged, entry => captured = entry));

        cut.Find("select").Change(string.Empty);

        Assert.Null(captured);
    }

    [Fact]
    public void ArbitraryText_IsNotSubmittable()
    {
        var cut = Render<DisciplinePicker>(p => p
            .Add(x => x.Entries, Entries));

        // The rendered element is a <select>, never a free-form <input>.
        Assert.Empty(cut.FindAll("input"));
        Assert.NotEmpty(cut.FindAll("select"));
    }

    [Fact]
    public void RendersOptgroups_PerElement()
    {
        var cut = Render<DisciplinePicker>(p => p
            .Add(x => x.Entries, Entries));

        var groups = cut.FindAll("optgroup");
        Assert.Equal(3, groups.Count);
        Assert.Contains(groups, g => g.GetAttribute("label") == "Earth");
        Assert.Contains(groups, g => g.GetAttribute("label") == "Wood");
        Assert.Contains(groups, g => g.GetAttribute("label") == "Fire");
    }
}
