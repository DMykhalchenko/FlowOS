// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #7359 — the host of the five-step premises wizard (dark behind Release.Spaces.PremisesWizard): which step the person is on, and where «Скасувати» goes.
// The rows of each step arrive in later slices, so these tests pin the navigation and the dock, which is all the host does today.
public sealed class PremisesWizardHostTests : FlowOSTestContext
{
    private ShellDockState Dock => Services.GetRequiredService<ShellDockState>();

    private string[] KeyLabels() => Dock.Current!.Keys!.Select(k => k.Label).ToArray();

    private Task PressAsync(IRenderedComponent<PremisesWizardHost> cut, int key) =>
        cut.InvokeAsync(() => Dock.Current!.Keys![key].OnClick.InvokeAsync());

    [Fact]
    public void Opens_OnStepOne_WithTheFiveTitles_AndTheCreateDock()
    {
        var cut = Render<PremisesWizardHost>();

        Assert.Equal("New premises · step 1 of 5", cut.Find(".wiz-eyebrow").TextContent);
        Assert.Equal("Your premises", cut.Find("h1").TextContent);
        Assert.Equal(5, cut.FindAll(".wiz-seg").Count);
        Assert.Equal(["Cancel", "Draft", "Next"], KeyLabels());
    }

    [Fact]
    public async Task TheFiveStepsAreTheOnesOfD16()
    {
        var cut = Render<PremisesWizardHost>();
        var titles = new List<string> { cut.Find("h1").TextContent };

        for (var i = 0; i < 4; i++)
        {
            await PressAsync(cut, 2);
            titles.Add(cut.Find("h1").TextContent);
        }

        Assert.Equal(["Your premises", "How to find you", "Conditions", "During an alarm", "Rental terms"], titles);
    }

    [Fact]
    public async Task Next_GoesForward_AndBack_GoesBack()
    {
        var cut = Render<PremisesWizardHost>();

        await PressAsync(cut, 2);
        Assert.Equal("How to find you", cut.Find("h1").TextContent);
        Assert.Equal(["Back", "Draft", "Next"], KeyLabels());

        await PressAsync(cut, 0);
        Assert.Equal("Your premises", cut.Find("h1").TextContent);
    }

    [Fact]
    public async Task OnTheLastStep_TheDockOffersCreate_AndNextCannotGoPastIt()
    {
        var cut = Render<PremisesWizardHost>();
        for (var i = 0; i < 6; i++)
            await PressAsync(cut, 2);

        Assert.Equal("Rental terms", cut.Find("h1").TextContent);
        Assert.Equal(["Back", "Draft", "Create"], KeyLabels());
        Assert.Equal("step", cut.FindAll(".wiz-seg")[4].GetAttribute("aria-current"));
    }

    [Fact]
    public async Task BackOnStepOne_StaysOnStepOne()
    {
        var cut = Render<PremisesWizardHost>();

        // On step one the left key is «Cancel», so press «Back» only after going forward and back again.
        await PressAsync(cut, 2);
        await PressAsync(cut, 0);
        Assert.Equal("Your premises", cut.Find("h1").TextContent);
        Assert.Equal("Cancel", KeyLabels()[0]);
    }

    [Fact]
    public async Task ATapOnASegment_JumpsToThatStep()
    {
        var cut = Render<PremisesWizardHost>();

        await cut.InvokeAsync(() => cut.FindAll(".wiz-seg")[3].Click());

        Assert.Equal("During an alarm", cut.Find("h1").TextContent);
    }

    [Fact]
    public async Task Cancel_GoesToTheVenuesList()
    {
        var cut = Render<PremisesWizardHost>();

        await PressAsync(cut, 0);

        Assert.EndsWith("/practitioner/venues", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void StepOne_OffersTheKindAndTheThreeModes_RentalFirst()
    {
        var cut = Render<PremisesWizardHost>();

        Assert.Equal(["Hourly rental", "Own schedule", "Both"], cut.FindAll(".seg-item").Select(e => e.TextContent.Trim()).ToArray());
        Assert.Equal("true", cut.FindAll(".seg-item")[0].GetAttribute("aria-checked"));
        Assert.Contains("Teachers book free hours of the hall", cut.Markup);
    }

    [Fact]
    public async Task StepOne_ChoosingAMode_ChangesTheHint_AndSurvivesALeaveAndReturn()
    {
        var cut = Render<PremisesWizardHost>();

        await cut.InvokeAsync(() => cut.FindAll(".seg-item")[2].Click());
        Assert.Contains("your own schedule has priority", cut.Markup);

        await PressAsync(cut, 2);
        await PressAsync(cut, 0);

        Assert.Equal("true", cut.FindAll(".seg-item")[2].GetAttribute("aria-checked"));
    }

    [Fact]
    public async Task StepTwo_ShowsNoStepOneControls()
    {
        var cut = Render<PremisesWizardHost>();

        await PressAsync(cut, 2);

        Assert.Empty(cut.FindAll(".seg-item"));
    }

    // PremisesKind.Studio = 0 is default(PremisesKind), which OptionPicker reads as «nothing chosen» — a bare enum showed the default kind as an empty field (seen live, #7359).
    [Fact]
    public void StepOne_ShowsTheDefaultKind_NotAnEmptyField()
    {
        var cut = Render<PremisesWizardHost>();

        Assert.Equal("Studio", cut.Find(".op-sheet-value").TextContent.Trim());
        Assert.DoesNotContain("op-sheet-value--empty", cut.Find(".op-sheet-value").ClassName);
    }
}
