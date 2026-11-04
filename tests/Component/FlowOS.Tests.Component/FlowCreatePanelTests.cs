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

        Assert.True(dock.ContextActive);                    // nav keys → Cancel · Create form dock
        Assert.Equal("Створити", dock.Current!.SaveLabel);
        Assert.Empty(cut.FindAll(".flow-form-actions"));    // the action lives in the dock, not inline

        // Create form = 2 keys (Cancel + take-coloured Confirm) via the DockContext.Keys mechanism.
        Assert.NotNull(dock.Current.Keys);
        Assert.Equal(2, dock.Current.Keys!.Count);
        Assert.Equal(DockKeyKind.Default, dock.Current.Keys[0].Kind);   // Cancel
        Assert.Equal(DockKeyKind.Primary, dock.Current.Keys[1].Kind);   // Create (take)
        Assert.Equal("Створити", dock.Current.Keys[1].Label);
    }

    [Fact]
    public void WithOnDelete_EditForm_LeadsWithADangerKey_ThenConfirm()
    {
        var dock = Services.GetRequiredService<ShellDockState>();

        Render<FlowCreatePanel>(p => p
            .Add(c => c.Title, "Заняття").Add(c => c.ParentLabel, "Назад").Add(c => c.ParentHref, "/back")
            .Add(c => c.OnSave, () => Task.CompletedTask).Add(c => c.SaveLabel, "Зберегти")
            .Add(c => c.OnDelete, () => Task.CompletedTask).Add(c => c.DeleteLabel, "Скасувати подію")
            .Add(c => c.ChildContent, Body));

        Assert.True(dock.ContextActive);
        var keys = dock.Current!.Keys!;
        Assert.Equal(3, keys.Count);
        Assert.Null(keys[0].Role);     // the form's own way out is the FIRST key of the row, at the left (owner 04.11, #9483) — no link at the top of the page, so no page-back role
        Assert.Equal(DockKeyKind.Danger, keys[1].Kind);     // Скасувати подію (--ouchre)
        Assert.Equal("Скасувати подію", keys[1].Label);
        Assert.Equal(DockKeyKind.Primary, keys[2].Kind);    // Зберегти (take)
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

    // #5606 — OnSaveAsDraft adds a THIRD, secondary key between Cancel and the confirm key. Absent by
    // default (every consumer above keeps its 2-key dock), so this is additive, never a redesign.
    [Fact]
    public void WithOnSaveAsDraft_AddsAThirdGhostKey_BetweenCancelAndConfirm()
    {
        var dock = Services.GetRequiredService<ShellDockState>();

        Render<FlowCreatePanel>(p => p
            .Add(c => c.Title, "Нове").Add(c => c.ParentLabel, "Назад").Add(c => c.ParentHref, "/back")
            .Add(c => c.OnSave, () => Task.CompletedTask).Add(c => c.SaveLabel, "Створити")
            .Add(c => c.OnSaveAsDraft, () => Task.CompletedTask).Add(c => c.SaveAsDraftLabel, "Чернетка")
            .Add(c => c.ChildContent, Body));

        var keys = dock.Current!.Keys!;
        Assert.Equal(3, keys.Count);
        Assert.Equal(DockKeyKind.Default, keys[0].Kind);   // Cancel
        Assert.Equal(DockKeyKind.Default, keys[1].Kind);   // Чернетка — secondary, not primary/danger
        Assert.Equal("Чернетка", keys[1].Label);
        Assert.Equal(DockKeyKind.Primary, keys[2].Kind);   // Confirm
    }

    [Fact]
    public async Task DraftKey_InvokesOnSaveAsDraft()
    {
        var dock = Services.GetRequiredService<ShellDockState>();
        var draftCalled = false;

        Render<FlowCreatePanel>(p => p
            .Add(c => c.Title, "Нове").Add(c => c.ParentLabel, "Назад").Add(c => c.ParentHref, "/back")
            .Add(c => c.OnSave, () => Task.CompletedTask).Add(c => c.SaveLabel, "Створити")
            .Add(c => c.OnSaveAsDraft, () => { draftCalled = true; return Task.CompletedTask; })
            .Add(c => c.SaveAsDraftLabel, "Чернетка")
            .Add(c => c.ChildContent, Body));

        await dock.Current!.Keys![1].OnClick.InvokeAsync();

        Assert.True(draftCalled);
    }

    // #5606 — TitleEditable off by default: every existing consumer's plain, non-interactive <h1> is
    // unaffected (no pencil, no input renders).
    [Fact]
    public void TitleEditable_False_RendersPlainNonInteractiveHeader()
    {
        var cut = Render<FlowCreatePanel>(p => p
            .Add(c => c.Title, "Нове").Add(c => c.ParentLabel, "Назад").Add(c => c.ParentHref, "/back")
            .Add(c => c.ChildContent, Body));

        Assert.Equal("Нове", cut.Find("h1.flow-create-title").TextContent.Trim());
        Assert.Empty(cut.FindAll("button.flow-create-title-edit"));
        Assert.Empty(cut.FindAll("input.flow-create-title-input"));
    }

    // Owner review (2026-09-14) — the pencil is an affordance on an EXISTING name, not a standing
    // control: it must not appear beside empty/whitespace text (a page composing its title from other
    // fields, e.g. create-slot's Дисципліна/Викладач, starts with nothing to edit yet).
    [Fact]
    public void TitleEditable_True_ButTitleEmpty_RendersNoPencil()
    {
        var cut = Render<FlowCreatePanel>(p => p
            .Add(c => c.Title, string.Empty).Add(c => c.ParentLabel, "Назад").Add(c => c.ParentHref, "/back")
            .Add(c => c.TitleEditable, true)
            .Add(c => c.ChildContent, Body));

        Assert.Empty(cut.FindAll("button.flow-create-title-edit"));
    }

    // #5606 — the pencil reveals an inline editor; committing (blur) emits the edited text via
    // OnTitleChanged and reverts to the plain header display.
    [Fact]
    public async Task TitleEditable_True_PencilRevealsEditor_AndCommitsOnBlur()
    {
        string? emitted = null;

        var cut = Render<FlowCreatePanel>(p => p
            .Add(c => c.Title, "Хатха").Add(c => c.ParentLabel, "Назад").Add(c => c.ParentHref, "/back")
            .Add(c => c.TitleEditable, true)
            .Add(c => c.OnTitleChanged, (string? v) => emitted = v)
            .Add(c => c.ChildContent, Body));

        cut.Find("button.flow-create-title-edit").Click();
        var input = cut.Find("input.flow-create-title-input");
        Assert.Equal("Хатха", input.GetAttribute("value"));

        input.Input("Ранкова практика");
        await cut.InvokeAsync(() => input.Blur());

        Assert.Equal("Ранкова практика", emitted);
        Assert.Empty(cut.FindAll("input.flow-create-title-input"));
    }

    // Escape cancels the edit without emitting — the caller's Title is left untouched.
    [Fact]
    public void TitleEditable_True_EscapeRevertsWithoutEmitting()
    {
        var emitted = false;

        var cut = Render<FlowCreatePanel>(p => p
            .Add(c => c.Title, "Хатха").Add(c => c.ParentLabel, "Назад").Add(c => c.ParentHref, "/back")
            .Add(c => c.TitleEditable, true)
            .Add(c => c.OnTitleChanged, (string? _) => emitted = true)
            .Add(c => c.ChildContent, Body));

        cut.Find("button.flow-create-title-edit").Click();
        cut.Find("input.flow-create-title-input").KeyDown("Escape");

        Assert.False(emitted);
        Assert.Empty(cut.FindAll("input.flow-create-title-input"));
        Assert.Equal("Хатха", cut.Find("h1.flow-create-title").TextContent.Trim());
    }
}
