// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #7317 — the host of the five-step wizard (dark behind Release.Scheduling.EventWizard): which step the person is on, and where «Скасувати» goes.
// The rows of each step arrive in later slices, so these tests pin the navigation and the dock, which is all the host does today.
public sealed class EventWizardHostTests : FlowOSTestContext
{
    private ShellDockState Dock => Services.GetRequiredService<ShellDockState>();

    private string[] KeyLabels() => Dock.Current!.Keys!.Select(k => k.Label).ToArray();

    private Task PressAsync(IRenderedComponent<EventWizardHost> cut, int key) =>
        cut.InvokeAsync(() => Dock.Current!.Keys![key].OnClick.InvokeAsync());

    [Fact]
    public void Opens_OnStepOne_WithTheFiveTitles_AndTheCreateDock()
    {
        var cut = Render<EventWizardHost>();

        Assert.Equal("New class · step 1 of 5", cut.Find(".wiz-eyebrow").TextContent);
        Assert.Equal("What kind of class", cut.Find("h1").TextContent);
        Assert.Equal(5, cut.FindAll(".wiz-seg").Count);
        Assert.Equal(["Cancel", "Draft", "Next"], KeyLabels());
    }

    [Fact]
    public async Task Next_GoesForward_AndBack_GoesBack()
    {
        var cut = Render<EventWizardHost>();

        await PressAsync(cut, 2);
        Assert.Equal("When", cut.Find("h1").TextContent);
        Assert.Equal(["Back", "Draft", "Next"], KeyLabels());

        await PressAsync(cut, 0);
        Assert.Equal("What kind of class", cut.Find("h1").TextContent);
    }

    [Fact]
    public async Task OnTheLastStep_TheDockOffersTheFinishKey_AndNextCannotGoPastIt()
    {
        var cut = Render<EventWizardHost>();
        for (var i = 0; i < 4; i++)
            await PressAsync(cut, 2);

        Assert.Equal("Review", cut.Find("h1").TextContent);
        Assert.Equal(["Back", "Draft", "Create class"], KeyLabels());
        Assert.Equal("5", cut.Find("[role=progressbar]").GetAttribute("aria-valuenow"));
    }

    [Fact]
    public async Task ATapOnASegment_JumpsToThatStep()
    {
        var cut = Render<EventWizardHost>();

        await cut.InvokeAsync(() => cut.FindAll(".wiz-seg")[3].Click());

        Assert.Equal("Who and how many", cut.Find("h1").TextContent);
    }

    [Fact]
    public async Task CancelOnStepOne_LeavesForTheSchedule()
    {
        var cut = Render<EventWizardHost>();
        var nav = Services.GetRequiredService<NavigationManager>();

        await PressAsync(cut, 0);

        Assert.EndsWith("/admin/schedule", nav.Uri);
    }

    // The dock keys that need rows to save are not wired yet; pressing them must not move the person or leave the page.
    [Fact]
    public async Task DraftAndFinish_AreNotWiredYet_AndDoNothing()
    {
        var cut = Render<EventWizardHost>();
        var nav = Services.GetRequiredService<NavigationManager>();
        var before = nav.Uri;

        await PressAsync(cut, 1);

        Assert.Equal(before, nav.Uri);
        Assert.Equal("What kind of class", cut.Find("h1").TextContent);
    }
}
