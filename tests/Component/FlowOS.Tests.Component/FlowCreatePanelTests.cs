using Bunit;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2065 — an editor surface must replace the nav-dock with its Save action rather than carry an inline
// button. FlowCreatePanel drives ShellDockState when OnSave is supplied.
public sealed class FlowCreatePanelTests : FlowOSTestContext
{
    private static readonly RenderFragment Body = b => b.AddMarkupContent(0, "<p>body</p>");

    [Fact]
    public void WithOnSave_EntersContextualDock_WithSaveLabel_AndCarriesNoInlineButton()
    {
        var dock = Services.GetRequiredService<ShellDockState>();

        var cut = Render<FlowCreatePanel>(p => p
            .Add(c => c.Title, "Нове")
            .Add(c => c.ParentLabel, "Назад")
            .Add(c => c.ParentHref, "/back")
            .Add(c => c.OnSave, () => Task.CompletedTask)
            .Add(c => c.SaveLabel, "Створити")
            .Add(c => c.ChildContent, Body));

        Assert.True(dock.ContextActive);                    // nav keys → Close · Save
        Assert.Equal("Створити", dock.Current!.SaveLabel);
        Assert.Empty(cut.FindAll(".flow-form-actions"));    // the action lives in the dock, not inline
    }

    [Fact]
    public void CanSave_False_DisablesTheDockSaveKey()
    {
        var dock = Services.GetRequiredService<ShellDockState>();

        Render<FlowCreatePanel>(p => p
            .Add(c => c.Title, "Нове").Add(c => c.ParentLabel, "Назад").Add(c => c.ParentHref, "/back")
            .Add(c => c.OnSave, () => Task.CompletedTask).Add(c => c.SaveLabel, "Створити")
            .Add(c => c.CanSave, false)
            .Add(c => c.ChildContent, Body));

        Assert.True(dock.ContextActive);
        Assert.False(dock.CanSave);
    }

    [Fact]
    public void WithoutOnSave_LeavesTheNavKeys()
    {
        var dock = Services.GetRequiredService<ShellDockState>();

        Render<FlowCreatePanel>(p => p
            .Add(c => c.Title, "Нове").Add(c => c.ParentLabel, "Назад").Add(c => c.ParentHref, "/back")
            .Add(c => c.ChildContent, Body));

        Assert.False(dock.ContextActive);
    }
}
