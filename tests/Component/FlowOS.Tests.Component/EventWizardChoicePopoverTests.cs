// SPDX-License-Identifier: Apache-2.0
using Bunit;
using Bunit.TestDoubles;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #10933 — boards DeskEventTeach / DeskEventOrg: from 1024px a wizard choice is a list under the field, one choice is a tick and close, and the page dock is not touched; below it the phone
// sheet (EventTeach / EventOrg) is unchanged. A host that cannot answer «wide» keeps the sheet.
public sealed class EventWizardChoicePopoverTests : FlowOSTestContext
{
    private ShellDockState Dock => Services.GetRequiredService<ShellDockState>();

    private static readonly StudioInstructorDto Marija = new(Guid.NewGuid(), "Марія Бондар", Guid.NewGuid());
    private static readonly StudioInstructorDto Ostap = new(Guid.NewGuid(), "Остап Гнатюк", null);

    private IRenderedComponent<EventWizardLeaderRow> RenderRow(bool wide, Action<StudioInstructorDto>? onSelect = null, bool withAdd = false)
    {
        var module = JSInterop.SetupModule($"./js/option-popover.js?v={FlowOS.Web.AssetVersion.Current}");
        module.Mode = JSRuntimeMode.Loose;
        module.Setup<bool>("isWide").SetResult(wide);
        return Render<EventWizardLeaderRow>(p =>
        {
            p.Add(x => x.Leaders, [Marija, Ostap]);
            p.Add(x => x.Selected, Marija);
            p.Add(x => x.OnSelect, EventCallback.Factory.Create<StudioInstructorDto>(this, l => onSelect?.Invoke(l)));
            if (withAdd)
                p.Add(x => x.OnAdd, EventCallback.Factory.Create(this, () => { }));
        });
    }

    [Fact]
    public void Wide_TheChoiceIsAListUnderTheField_WithNoSheetAndNoConfirmKey()
    {
        var cut = RenderRow(wide: true);

        cut.Find(".wzr-row").Click();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".wzc-pop-item").Count));
        Assert.Empty(cut.FindAll(".fsh-sheet"));
        Assert.Null(Dock.Current);
        Assert.Equal("-1", cut.Find(".wzc-pop").GetAttribute("tabindex"));
        Assert.Equal("true", cut.FindAll(".wzc-pop-item")[0].GetAttribute("aria-selected"));
    }

    [Fact]
    public void Wide_ATapOnARow_ChoosesItAndClosesTheList()
    {
        StudioInstructorDto? chosen = null;
        var cut = RenderRow(wide: true, onSelect: l => chosen = l);
        cut.Find(".wzr-row").Click();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".wzc-pop-item").Count));

        cut.FindAll(".wzc-pop-item")[1].Click();

        Assert.Equal(Ostap.Id, chosen?.Id);
        Assert.Empty(cut.FindAll(".wzc-pop"));
    }

    [Fact]
    public void Wide_Escape_ClosesTheListWithoutChoosing()
    {
        StudioInstructorDto? chosen = null;
        var cut = RenderRow(wide: true, onSelect: l => chosen = l);
        cut.Find(".wzr-row").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".wzc-pop")));

        cut.Find(".wzc-pop").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" });

        Assert.Empty(cut.FindAll(".wzc-pop"));
        Assert.Null(chosen);
    }

    [Fact]
    public void Wide_TheAddLineIsTheFootOfTheList()
    {
        var cut = RenderRow(wide: true, withAdd: true);

        cut.Find(".wzr-row").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".wzc-pop-add")));
    }

    [Fact]
    public void Phone_TheSheetWithItsConfirmKeyIsUnchanged()
    {
        var cut = RenderRow(wide: false);

        cut.Find(".wzr-row").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fsh-sheet")));
        Assert.Empty(cut.FindAll(".wzc-pop"));
        Assert.NotNull(Dock.Current);
    }
}
