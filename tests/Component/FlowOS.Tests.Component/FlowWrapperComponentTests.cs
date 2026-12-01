using FlowOS.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;
using Radzen;

namespace FlowOS.Tests.Component;

public sealed class FlowWrapperComponentTests : FlowOSTestContext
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
        string? value = "Studio";
        var cut = Render<FlowInput>(parameters => parameters
            .Add(p => p.Value, value)
            .Add(p => p.ValueExpression, () => value)
            .Add(p => p.Placeholder, "Studio name"));

        Assert.Contains("flow-input", cut.Markup);
        Assert.Contains("Studio", cut.Markup);
    }

    // TS-001 (#5848) — FlowSelect retired; OptionPicker<TValue> is the choice-control primitive now.
    // 2 options always resolves Auto mode to Inline, so the selection renders as a chip, not a native
    // <select> value.
    [Fact]
    public void Should_Render_OptionPicker_With_Op_Class_And_Options()
    {
        string? value = "Europe/Kyiv";
        var cut = Render<OptionPicker<string>>(parameters => parameters
            .Add(p => p.Value, value)
            .Add(p => p.Name, "time-zone")
            .Add(p => p.Options, new List<PickerOption<string>> { new("UTC", "UTC"), new("Europe/Kyiv", "Europe/Kyiv") }));

        Assert.Contains("opt-inline", cut.Markup);
        Assert.Contains("Europe/Kyiv", cut.Markup);
        Assert.Equal("Europe/Kyiv", cut.Find(".opt-chip--sel").TextContent.Trim());
    }

    [Fact]
    public void Should_Toggle_Value_Through_FlowCheckbox()
    {
        var toggled = false;
        var cut = Render<FlowCheckbox>(parameters => parameters
            .Add(p => p.Value, false)
            .Add(p => p.ValueChanged, (bool v) => toggled = v));

        Assert.Contains("flow-checkbox", cut.Markup);
        cut.Find("input[type=checkbox]").Change(true);

        Assert.True(toggled);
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

    [Theory]
    [InlineData("dashboard")]
    [InlineData("attendance")]
    [InlineData("gamification")]
    public void FlowIcon_Renders_Washi_MonoLine_No_Hardcoded_Colours(string name)
    {
        // Washi spec: stroke: currentColor only; no hardcoded hex or CSS token fills in SVG source.
        var cut = Render<FlowIcon>(parameters => parameters.Add(p => p.Name, name));

        Assert.Contains("<svg", cut.Markup);
        Assert.Contains("currentColor", cut.Markup);
        Assert.DoesNotContain("#87cf3e", cut.Markup);
        Assert.DoesNotContain("#8b919a", cut.Markup);
        Assert.DoesNotContain("#e1e2e3", cut.Markup);
        Assert.DoesNotContain("#d9c29a", cut.Markup);
    }

    [Fact]
    public void FlowIcon_Renders_Fallback_For_Unknown_Name()
    {
        var cut = Render<FlowIcon>(parameters => parameters.Add(p => p.Name, "not-a-real-icon"));

        Assert.Contains("<svg", cut.Markup);
        Assert.DoesNotContain("aria-label", cut.Markup);
    }

    [Fact]
    public void FlowIcon_WithALabel_NamesItselfByThatSentence_NotByItsKey()
    {
        // D33-I5 — a standalone icon announces the sentence it is given; its key never reaches a screen reader.
        var cut = Render<FlowIcon>(parameters => parameters
            .Add(p => p.Name, "settings")
            .Add(p => p.Label, "Налаштування"));

        Assert.Contains("role=\"img\"", cut.Markup);
        Assert.Contains("aria-label=\"Налаштування\"", cut.Markup);
        Assert.DoesNotContain("aria-label=\"settings\"", cut.Markup);
        Assert.DoesNotContain("aria-hidden", cut.Markup);
    }

    [Fact]
    public void FlowIcon_WithoutALabel_IsHidden_AndNeverExposesItsKey()
    {
        var cut = Render<FlowIcon>(parameters => parameters.Add(p => p.Name, "settings"));

        Assert.Contains("aria-hidden=\"true\"", cut.Markup);
        Assert.DoesNotContain("aria-label", cut.Markup);
        Assert.DoesNotContain("role=\"img\"", cut.Markup);
    }

    [Fact]
    public void FlowIcon_Decorative_IsHidden_And_Unlabelled()
    {
        // #2790 — inside an already-labelled control the icon is redundant; Decorative hides it
        // (aria-hidden) and drops role/aria-label so the parent announces once, not twice.
        var cut = Render<FlowIcon>(parameters => parameters
            .Add(p => p.Name, "theme-toggle")
            .Add(p => p.Decorative, true));

        Assert.Contains("aria-hidden=\"true\"", cut.Markup);
        Assert.DoesNotContain("aria-label", cut.Markup);
        Assert.DoesNotContain("role=\"img\"", cut.Markup);
    }

    [Fact]
    public void FlowButton_Renders_Icon_As_Inline_Svg_Not_Material_Ligature()
    {
        var cut = Render<FlowButton>(parameters => parameters
            .Add(p => p.Text, "New client")
            .Add(p => p.Icon, "add"));

        Assert.Contains("<svg", cut.Markup);
        Assert.Contains("New client", cut.Markup);
        // The Radzen Material ligature font (class "rzi") degrades to raw text under the CSP.
        Assert.DoesNotContain("rzi", cut.Markup);
    }

    [Theory]
    [InlineData("add")]
    [InlineData("search")]
    [InlineData("arrow_back")]
    [InlineData("chevron_right")]
    [InlineData("refresh")]
    [InlineData("check")]
    [InlineData("person_add")]
    [InlineData("shopping_cart")]
    [InlineData("payment")]
    public void FlowIcon_Renders_Functional_Glyph_For_Button_Icon_Names(string name)
    {
        var cut = Render<FlowIcon>(parameters => parameters.Add(p => p.Name, name));

        Assert.Contains("<svg", cut.Markup);
        // Functional glyphs stroke with currentColor; the generic fallback does not.
        Assert.Contains("currentColor", cut.Markup);
        Assert.DoesNotContain("aria-label", cut.Markup);
    }

    [Fact]
    public void FlowDataGrid_Renders_Column_Headers()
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

        Assert.Contains("Class", cut.Markup);
        Assert.Contains("Status", cut.Markup);
    }

    [Fact]
    public void FlowDataGrid_Renders_EmptyText_When_Items_Is_Empty()
    {
        var columns = new[]
        {
            new FlowDataGridColumn<TestRow> { Header = "Class", Value = row => row.Name }
        };

        var cut = Render<FlowDataGrid<TestRow>>(parameters => parameters
            .Add(p => p.Items, Array.Empty<TestRow>())
            .Add(p => p.Columns, columns)
            .Add(p => p.EmptyText, "No classes found.")
            .Add(p => p.AllowPaging, false));

        Assert.Contains("No classes found.", cut.Markup);
    }

    [Fact]
    public void FlowInput_Disabled_State_Sets_Html_Attribute()
    {
        string? value = null;
        var cut = Render<FlowInput>(parameters => parameters
            .Add(p => p.Value, value)
            .Add(p => p.ValueExpression, () => value)
            .Add(p => p.Disabled, true));

        Assert.True(cut.Find("input").HasAttribute("disabled"));
    }

    [Fact]
    public void FlowInput_ReadOnly_State_Sets_Html_Attribute()
    {
        string? value = "Studio";
        var cut = Render<FlowInput>(parameters => parameters
            .Add(p => p.Value, value)
            .Add(p => p.ValueExpression, () => value)
            .Add(p => p.ReadOnly, true));

        Assert.True(cut.Find("input").HasAttribute("readonly"));
    }

    [Fact]
    public void FlowInput_Renders_Placeholder()
    {
        string? value = null;
        var cut = Render<FlowInput>(parameters => parameters
            .Add(p => p.Value, value)
            .Add(p => p.ValueExpression, () => value)
            .Add(p => p.Placeholder, "Enter your name"));

        Assert.Equal("Enter your name", cut.Find("input").GetAttribute("placeholder"));
    }

    private sealed record TestRow(string Name, string Status);
}
