using FlowOS.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;
using Radzen;

namespace FlowOS.Tests.Component;

public sealed class FlowWrapperComponentTests : BunitContext
{
    public FlowWrapperComponentTests()
    {
        Services.AddRadzenComponents();
    }

    [Fact]
    public void Should_Render_Button_Text_Through_FlowButton()
    {
        var cut = Render<FlowButton>(parameters => parameters
            .Add(p => p.Text, "Save")
            .Add(p => p.Style, FlowButtonStyle.Primary));

        Assert.Contains("Save", cut.Markup);
        Assert.Contains("flow-button", cut.Markup);
    }

    [Fact]
    public void Should_Render_Input_With_Flow_Class()
    {
        var cut = Render<FlowInput>(parameters => parameters
            .Add(p => p.Value, "Studio")
            .Add(p => p.Placeholder, "Studio name"));

        Assert.Contains("flow-input", cut.Markup);
        Assert.Contains("Studio", cut.Markup);
    }

    [Fact]
    public void Should_Render_DataGrid_From_Flow_Column_Definitions()
    {
        var rows = new[] { new TestRow("Morning flow", "Active") };
        var columns = new[]
        {
            new FlowDataGridColumn<TestRow> { Header = "Class", Value = row => row.Name },
            new FlowDataGridColumn<TestRow> { Header = "Status", Value = row => row.Status }
        };

        var cut = Render<FlowDataGrid<TestRow>>(parameters => parameters
            .Add(p => p.Items, rows)
            .Add(p => p.Columns, columns)
            .Add(p => p.AllowPaging, false));

        Assert.Contains("Morning flow", cut.Markup);
        Assert.Contains("Active", cut.Markup);
        Assert.Contains("flow-data-grid", cut.Markup);
    }

    private sealed record TestRow(string Name, string Status);
}
