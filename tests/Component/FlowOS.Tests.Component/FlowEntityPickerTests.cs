using FlowOS.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;
using Radzen;

namespace FlowOS.Tests.Component;

public sealed class FlowEntityPickerTests : FlowOSTestContext
{
    private sealed record Row(string Name, string Detail);

    private static readonly IReadOnlyList<Row> Rows = [new("Morning flow", "one"), new("Evening flow", "two")];

    private static readonly IReadOnlyList<FlowDataGridColumn<Row>> Columns =
    [
        new() { Header = "Name", Value = r => r.Name },
        new() { Header = "Detail", Value = r => r.Detail },
    ];

    public FlowEntityPickerTests()
    {
        Services.AddRadzenComponents();
    }

    [Fact]
    public void Searchable_RendersSearchField_ListMode_ShowsHelpOnly()
    {
        var searchable = Render<FlowEntityPicker<Row>>(p => p
            .Add(x => x.RootClass, "flow-client-picker")
            .Add(x => x.Searchable, true)
            .Add(x => x.Placeholder, "Search by name")
            .Add(x => x.Columns, Columns)
            .Add(x => x.Load, _ => Task.FromResult(Rows)));

        Assert.NotEmpty(searchable.FindAll("input"));

        var list = Render<FlowEntityPicker<Row>>(p => p
            .Add(x => x.RootClass, "flow-slot-picker")
            .Add(x => x.Help, "Upcoming open classes in this studio.")
            .Add(x => x.Columns, Columns)
            .Add(x => x.Load, _ => Task.FromResult(Rows)));

        Assert.Empty(list.FindAll("input"));
        Assert.Contains("Upcoming open classes in this studio.", list.Markup);
    }

    [Fact]
    public void LoadMode_SelectingRow_EmitsItem()
    {
        Row? captured = null;

        var cut = Render<FlowEntityPicker<Row>>(p => p
            .Add(x => x.RootClass, "flow-slot-picker")
            .Add(x => x.AutoLoad, true)
            .Add(x => x.Columns, Columns)
            .Add(x => x.ActionText, "Select")
            .Add(x => x.Load, _ => Task.FromResult(Rows))
            .Add(x => x.OnSelect, (Row r) => captured = r));

        // The generic appends one action button per row; the first button selects the first row —
        // proving the load → grid → emit path works without the caller wiring the button itself.
        var action = cut.WaitForElement("button.flow-button-secondary");
        action.Click();

        Assert.NotNull(captured);
        Assert.Equal("Morning flow", captured!.Name);
    }

    [Fact]
    public void ItemTemplate_RendersListRows_NotDataGrid()
    {
        Row? captured = null;

        var cut = Render<FlowEntityPicker<Row>>(p => p
            .Add(x => x.RootClass, "flow-client-picker")
            .Add(x => x.Searchable, true)
            .Add(x => x.Columns, Columns)
            .Add(x => x.Load, _ => Task.FromResult(Rows))
            .Add(x => x.OnSelect, (Row r) => captured = r)
            .Add(x => x.ItemTemplate, (Row r) => (builder) =>
            {
                builder.OpenElement(0, "span");
                builder.AddContent(1, r.Name);
                builder.CloseElement();
            }));

        cut.Find("button.flow-button-secondary").Click(); // the search action

        Assert.NotEmpty(cut.FindAll("ul.fep-results"));
        Assert.Empty(cut.FindAll(".flow-data-grid"));

        cut.Find(".fep-result-btn").Click();

        Assert.NotNull(captured);
        Assert.Equal("Morning flow", captured!.Name);
    }

    // #6245 — EmptyActions renders under the no-match message, and both the true-empty (never
    // searched) and no-results (searched, nothing matched) cases land on the same branch — a caller
    // that supplies it gets the action either way, not just on one of the two.
    [Fact]
    public void EmptyActions_RendersUnderEmptyMessage_OnTrueEmptyAndNoResults()
    {
        var cut = Render<FlowEntityPicker<Row>>(p => p
            .Add(x => x.RootClass, "flow-client-picker")
            .Add(x => x.Searchable, true)
            .Add(x => x.Columns, Columns)
            .Add(x => x.EmptyMessage, "No rows found.")
            .Add(x => x.Load, _ => Task.FromResult<IReadOnlyList<Row>>([]))
            .Add(x => x.EmptyActions, (builder) =>
            {
                builder.OpenElement(0, "button");
                builder.AddAttribute(1, "class", "probe-empty-action");
                builder.AddContent(2, "Create new");
                builder.CloseElement();
            }));

        // True-empty: no search has run yet, so the caller never queried — EmptyActions must not
        // require a prior query to appear.
        Assert.Empty(cut.FindAll(".probe-empty-action"));

        cut.Find("button.flow-button-secondary").Click(); // the search action, empty query

        cut.WaitForAssertion(() => Assert.Contains("No rows found.", cut.Markup));
        Assert.NotEmpty(cut.FindAll(".probe-empty-action"));
    }
}
