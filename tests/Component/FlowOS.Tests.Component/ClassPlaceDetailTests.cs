// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// INV-SCH-020 (#8950; boards ActionClassPlace / DeskActionClassPlace): the detail «Адреса заняття» that the item «Додайте адресу заняття» opens — the class, one sentence, one
// field, the dock «Закрити · Зберегти» with «Зберегти» waiting for an address and the reason said one line above. (The test context runs the default resource: English words.)
public sealed class ClassPlaceDetailTests : FlowOSTestContext
{
    private static readonly PlatformActorId Actor = PlatformActorId.New();
    private static readonly Guid Slot = Guid.NewGuid();
    private static readonly DateTimeOffset Start = new(2026, 10, 14, 15, 30, 0, TimeSpan.Zero);

    private readonly ISlotPlaceClient _places = Substitute.For<ISlotPlaceClient>();
    private int _closed;
    private int _saved;

    private IRenderedComponent<ClassPlaceDetail> RenderSheet()
    {
        Services.AddSingleton(_places);
        return Render<ClassPlaceDetail>(p => p
            .Add(x => x.Actor, Actor)
            .Add(x => x.SlotId, Slot)
            .Add(x => x.Title, "Хатха-йога")
            .Add(x => x.StartUtc, Start)
            .Add(x => x.EndUtc, Start.AddHours(1))
            .Add(x => x.OnClose, EventCallback.Factory.Create(this, () => _closed++))
            .Add(x => x.OnSaved, EventCallback.Factory.Create(this, () => _saved++)));
    }

    private DockKey DockKeyOf(string label) => Services.GetRequiredService<ShellDockState>().Current!.Keys!.Single(k => k.Label == label);

    [Fact]
    public void TheSheet_NamesTheClass_SaysWhyAnAddressIsAsked_AndWaitsForOne()
    {
        var cut = RenderSheet();

        Assert.Contains("Class address", cut.Find(".cps-title").TextContent);
        Assert.Contains("Хатха-йога", cut.Find(".cps-class").TextContent);
        Assert.Contains("needs an address", cut.Find(".cps-why").TextContent);
        Assert.Equal(["Close", "Save"], Services.GetRequiredService<ShellDockState>().Current!.Keys!.Select(k => k.Label));
        Assert.False(DockKeyOf("Save").Enabled);
        Assert.Contains("Enter an address", cut.Find(".cps-reason").TextContent);
    }

    [Fact]
    public void TypingAnAddress_EnablesSave_AndTheReasonGoes()
    {
        var cut = RenderSheet();

        cut.Find("input[name='class-place-address']").Input("Park Shevchenko, by the fountain");

        Assert.True(DockKeyOf("Save").Enabled);
        Assert.Empty(cut.FindAll(".cps-reason"));
    }

    [Fact]
    public async Task Save_GivesTheClassItsAddress_AndReportsIt()
    {
        var cut = RenderSheet();
        cut.Find("input[name='class-place-address']").Input("Park Shevchenko");

        await cut.InvokeAsync(() => DockKeyOf("Save").OnClick.InvokeAsync());

        await _places.Received(1).SetPlaceAsync(new ScheduleSlotId(Slot), Actor, "Park Shevchenko", null, Arg.Any<CancellationToken>());
        Assert.Equal(1, _saved);
    }

    [Fact]
    public async Task ARefusal_IsShown_AndIsNotReportedAsSaved()
    {
        var cut = RenderSheet();
        cut.Find("input[name='class-place-address']").Input("Park");
        _places.SetPlaceAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<PlatformActorId>(), Arg.Any<string?>(), Arg.Any<FlowOS.BuildingBlocks.Domain.Geo.GeoCoordinates?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<ScheduleSlotDto>(new InvalidOperationException("schedule.class_cancelled")));

        await cut.InvokeAsync(() => DockKeyOf("Save").OnClick.InvokeAsync());

        Assert.Equal(0, _saved);
        Assert.Single(cut.FindAll(".cps-notice"));
    }

    [Fact]
    public async Task Close_LeavesTheItemOpen_AndSavesNothing()
    {
        var cut = RenderSheet();

        await cut.InvokeAsync(() => DockKeyOf("Close").OnClick.InvokeAsync());

        Assert.Equal(1, _closed);
        Assert.Equal(0, _saved);
        await _places.DidNotReceiveWithAnyArgs().SetPlaceAsync(default, default, default, default, default);
    }

    // D52-D1 (#10828, board DeskAddressStep): from 1024 px «Обрати на мапі» replaces this pane's content with the map step — «‹ Class address» on top, the typed address echoed, the dock's keys «Back · Choose».
    [Fact]
    public void AtADesk_TheMapPin_IsAStepOfThePane_AndBackBringsTheTypedAddressAndTheDockBack()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        JSInterop.SetupModule($"./js/viewport.js?v={FlowOS.Web.AssetVersion.Current}").Setup<bool>("isAtLeast", 1024).SetResult(true);
        var cut = RenderSheet();
        cut.Find("input[name='class-place-address']").Input("Park Shevchenko");

        cut.Find("button.amp-trigger").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".psc")));
        Assert.Empty(cut.FindAll(".fsh-sheet"));
        Assert.Empty(cut.FindAll(".cps-why"));
        Assert.Contains("Class address", cut.Find("button.psc-up").TextContent);
        Assert.Equal("Park Shevchenko", cut.Find(".ams-addr").TextContent.Trim());
        Assert.Equal(["Back", "Choose"], Services.GetRequiredService<ShellDockState>().Current!.Keys!.Select(k => k.Label));

        cut.Find("button.psc-up").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cps-why")));
        Assert.Empty(cut.FindAll(".psc"));
        Assert.Equal("Park Shevchenko", cut.Find("input[name='class-place-address']").GetAttribute("value"));
        Assert.Equal(["Close", "Save"], Services.GetRequiredService<ShellDockState>().Current!.Keys!.Select(k => k.Label));
    }

    // Esc is one step back, as the sheet's Esc closed the sheet: the pane has no FlowSheet to hear it, so the step listens itself.
    [Fact]
    public void AtADesk_EscapeInTheMapStep_GoesBackToThePane()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        JSInterop.SetupModule($"./js/viewport.js?v={FlowOS.Web.AssetVersion.Current}").Setup<bool>("isAtLeast", 1024).SetResult(true);
        var cut = RenderSheet();
        cut.Find("input[name='class-place-address']").Input("Park Shevchenko");
        cut.Find("button.amp-trigger").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".psc")));

        cut.Find(".cps").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" });

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cps-why")));
        Assert.Empty(cut.FindAll(".psc"));
        Assert.Equal("Park Shevchenko", cut.Find("input[name='class-place-address']").GetAttribute("value"));

        // The control: a key that is not Escape leaves the step where it is.
        cut.Find("button.amp-trigger").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".psc")));
        cut.Find(".cps").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "a" });
        Assert.NotEmpty(cut.FindAll(".psc"));
    }

    // The negative half: below the panel's line the pane is not swapped — the map is the sheet over it, as before.
    [Fact]
    public void BelowTheDesk_TheMapPin_OpensTheSheetOverThePane_NotAStep()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        JSInterop.SetupModule($"./js/viewport.js?v={FlowOS.Web.AssetVersion.Current}").Setup<bool>("isAtLeast", 1024).SetResult(false);
        var cut = RenderSheet();

        cut.Find("button.amp-trigger").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fsh-sheet .psc")));
        Assert.NotEmpty(cut.FindAll(".cps-why"));
    }
}
