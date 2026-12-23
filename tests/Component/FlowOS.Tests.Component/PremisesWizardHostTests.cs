// SPDX-License-Identifier: Apache-2.0
using NSubstitute;
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Admin;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #7359 — the host of the five-step premises wizard: which step the person is on, and where «Скасувати» goes.
// The rows of each step arrive in later slices, so these tests pin the navigation and the dock, which is all the host does today.
public sealed class PremisesWizardHostTests : FlowOSTestContext
{
    private readonly FakePremisesClient _premises = new();
    private readonly FakeRentalTermsClient _rentals = new();
    private readonly FlowOS.Web.Practitioner.IHostCalendarClient _halls = NSubstitute.Substitute.For<FlowOS.Web.Practitioner.IHostCalendarClient>();
    private readonly FlowOS.Web.Practitioner.IPremisesHallCreator _hallCreator = NSubstitute.Substitute.For<FlowOS.Web.Practitioner.IPremisesHallCreator>();
    private readonly FlowOS.Web.Practitioner.IPremisesSpaceCreator _spaceCreator = NSubstitute.Substitute.For<FlowOS.Web.Practitioner.IPremisesSpaceCreator>();
    private readonly TenantId _tenant = TenantId.New();
    private readonly FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate _flags = NSubstitute.Substitute.For<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>();

    public PremisesWizardHostTests()
    {
        // #10379 — the outage queue row: off unless a test turns the flag on; the shipped cities; a held schedule for Kyiv with two queues.
        Services.AddSingleton(_flags);
        Services.AddSingleton<FlowOS.BuildingBlocks.Domain.Catalogue.ICityReference>(
            FlowOS.Modules.Platform.Infrastructure.Catalogue.JsonCityReference.FromJson(File.ReadAllText(RepoFile("config", "catalogues", "cities.json"))));
        Services.AddSingleton(new FlowOS.Modules.Integrations.Application.PowerSchedule.PowerOutageWindowReader(
            new HeldSchedule(new FlowOS.Modules.Integrations.Application.PowerSchedule.PowerRegionSchedule(
                "kyiv", new DateTimeOffset(2026, 11, 14, 12, 0, 0, TimeSpan.Zero), new Dictionary<DateOnly, IReadOnlyDictionary<string, IReadOnlyList<FlowOS.Modules.Integrations.Application.PowerSchedule.PowerOutageWindow>>>(), ["GPV3.1", "GPV1.1"])),
            TimeProvider.System));
        Services.AddSingleton<IPremisesClient>(_premises);
        Services.AddSingleton<FlowOS.Web.Practitioner.IPremisesHallCreator>(_hallCreator);
        Services.AddSingleton<FlowOS.Web.Practitioner.IPremisesSpaceCreator>(_spaceCreator);
        Services.AddScoped<FlowOS.Web.Practitioner.PremisesWizardSession>();
        Services.AddSingleton(_halls);
        Services.AddSingleton<FlowOS.Web.Leasing.IRentalTermsClient>(_rentals);
        Services.AddSingleton<FlowOS.BuildingBlocks.Domain.Catalogue.ICatalogueReader>(
            FlowOS.Modules.Platform.Infrastructure.Catalogue.JsonCatalogueReader.FromJson([File.ReadAllText(RepoFile("config", "disciplines", "taxonomy.json")), File.ReadAllText(RepoFile("config", "catalogues", "amenities.json"))]));
    }

    // The real catalogue, so the test names what the product ships: which entries are in the top eight and which take a detail.
    private static string RepoFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine([dir.FullName, .. parts])))
            dir = dir.Parent;
        return Path.Combine([dir!.FullName, .. parts]);
    }

    private async Task GoToStepThreeAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        await PressAsync(cut, 1);
        await FillStepTwoAsync(cut);
        await PressAsync(cut, 1);
    }

    // The host reads the studio from the signed-in person's claim, like CreateHallPage.
    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderHost()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Host"),
            new Claim("tenant_id", _tenant.Value.ToString()),
        ], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<PremisesWizardHost>());
    }

    // Step 2 refuses «Next» without a name and an address for the page, so a test that walks through it fills them first.
    private async Task FillStepTwoAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        var inputs = cut.FindAll("input.lf-input");
        // DEC-414: the address follows the name («Prostir» → «prostir») and is a row until tapped, so it is not typed here.
        await cut.InvokeAsync(() => inputs[0].Change("Prostir"));
    }

    private static async Task OpenSlugFieldAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        await cut.InvokeAsync(() => cut.Find("[data-testid=premises-slug-row]").Click());

    private ShellDockState Dock => Services.GetRequiredService<ShellDockState>();

    private string[] KeyLabels() => Dock.Current!.Keys!.Select(k => k.Label).ToArray();

    private Task PressAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, int key) =>
        cut.InvokeAsync(() => Dock.Current!.Keys![key].OnClick.InvokeAsync());

    [Fact]
    public void Opens_OnStepOne_WithTheFiveTitles_AndTheCreateDock()
    {
        var cut = RenderHost();

        Assert.Equal("New premises · step 1 of 5", cut.Find(".wiz-eyebrow").TextContent);
        Assert.Equal("Your premises", cut.Find("h1").TextContent);
        Assert.Equal(5, cut.FindAll(".wiz-seg").Count);
        Assert.Equal(["Cancel", "Next"], KeyLabels());
    }

    [Fact]
    public async Task TheFiveStepsAreTheOnesOfD16()
    {
        var cut = RenderHost();
        var titles = new List<string> { cut.Find("h1").TextContent };

        for (var i = 0; i < 4; i++)
        {
            if (cut.Find("h1").TextContent == "How to find you")
                await FillStepTwoAsync(cut);
            await PressAsync(cut, 1);
            titles.Add(cut.Find("h1").TextContent);
        }

        Assert.Equal(["Your premises", "How to find you", "Conditions", "During an alarm", "Rental terms"], titles);
    }

    [Fact]
    public async Task Next_GoesForward_AndBack_GoesBack()
    {
        var cut = RenderHost();

        await PressAsync(cut, 1);
        Assert.Equal("How to find you", cut.Find("h1").TextContent);
        Assert.Equal(["Back", "Next"], KeyLabels());

        await PressAsync(cut, 0);
        Assert.Equal("Your premises", cut.Find("h1").TextContent);
    }

    [Fact]
    public async Task OnTheLastStep_TheDockOffersCreate_AndNextCannotGoPastIt()
    {
        var cut = RenderHost();
        for (var i = 0; i < 6; i++)
        {
            if (cut.Find("h1").TextContent == "How to find you")
                await FillStepTwoAsync(cut);
            await PressAsync(cut, 1);
        }

        Assert.Equal("Rental terms", cut.Find("h1").TextContent);
        Assert.Equal(["Back", "Create"], KeyLabels());
        Assert.Equal("step", cut.FindAll(".wiz-seg")[4].GetAttribute("aria-current"));
    }

    [Fact]
    public async Task BackOnStepOne_StaysOnStepOne()
    {
        var cut = RenderHost();

        // On step one the left key is «Cancel», so press «Back» only after going forward and back again.
        await PressAsync(cut, 1);
        await PressAsync(cut, 0);
        Assert.Equal("Your premises", cut.Find("h1").TextContent);
        Assert.Equal("Cancel", KeyLabels()[0]);
    }

    [Fact]
    public async Task ATapOnASegment_JumpsToThatStep()
    {
        var cut = RenderHost();

        await cut.InvokeAsync(() => cut.FindAll(".wiz-seg")[3].Click());

        Assert.Equal("During an alarm", cut.Find("h1").TextContent);
    }

    [Fact]
    public async Task Cancel_GoesToTheVenuesList()
    {
        var cut = RenderHost();

        await PressAsync(cut, 0);

        Assert.EndsWith("/practitioner/venues", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void StepOne_OffersTheKindAndTheThreeModes_RentalFirst()
    {
        var cut = RenderHost();

        Assert.Equal(["Hourly rental", "Own schedule", "Both"], cut.FindAll(".seg-item").Select(e => e.TextContent.Trim()).ToArray());
        Assert.Equal("true", cut.FindAll(".seg-item")[0].GetAttribute("aria-checked"));
        Assert.Contains("Teachers book free hours of the hall", cut.Markup);
    }

    [Fact]
    public async Task StepOne_ChoosingAMode_ChangesTheHint_AndSurvivesALeaveAndReturn()
    {
        var cut = RenderHost();

        await cut.InvokeAsync(() => cut.FindAll(".seg-item")[2].Click());
        Assert.Contains("your own schedule has priority", cut.Markup);

        await PressAsync(cut, 1);
        await PressAsync(cut, 0);

        Assert.Equal("true", cut.FindAll(".seg-item")[2].GetAttribute("aria-checked"));
    }

    [Fact]
    public async Task StepTwo_ShowsNoStepOneControls()
    {
        var cut = RenderHost();

        await PressAsync(cut, 1);

        Assert.Empty(cut.FindAll(".seg-item"));
    }

    // PremisesKind.Studio = 0 is default(PremisesKind), which OptionPicker reads as «nothing chosen» — a bare enum showed the default kind as an empty field (seen live, #7359).
    [Fact]
    public void StepOne_ShowsTheDefaultKind_NotAnEmptyField()
    {
        var cut = RenderHost();

        Assert.Equal("Studio", cut.Find(".op-sheet-value").TextContent.Trim());
        Assert.DoesNotContain("op-sheet-value--empty", cut.Find(".op-sheet-value").ClassName);
    }

    [Fact]
    public async Task StepTwo_ShowsFreeForAFreeSlug_AndTakenForATakenOne()
    {
        var cut = RenderHost();
        await PressAsync(cut, 1);
        await OpenSlugFieldAsync(cut);

        await cut.InvokeAsync(() => cut.FindAll("input.lf-input")[1].Change("prostir"));
        Assert.Equal("free ✓", cut.Find(".premises-slug-state").TextContent.Trim());

        _premises.Taken.Add("busy");
        await cut.InvokeAsync(() => cut.FindAll("input.lf-input")[1].Change("Busy"));
        Assert.Equal("taken", cut.Find(".premises-slug-state").TextContent.Trim());
        // DEC-414: a taken address also asks for the first free one after it («busy-2») to offer in a tap.
        Assert.Equal(["prostir", "busy", "busy-2"], _premises.Asked);
        Assert.All(_premises.AskedBy, id => Assert.Equal(_tenant, id));
    }

    [Fact]
    public async Task StepTwo_CannotGoOnWithoutANameAndAnAddress()
    {
        var cut = RenderHost();
        await PressAsync(cut, 1);

        await PressAsync(cut, 1);
        Assert.Equal("How to find you", cut.Find("h1").TextContent);

        await FillStepTwoAsync(cut);
        await PressAsync(cut, 1);
        Assert.Equal("Conditions", cut.Find("h1").TextContent);
    }

    [Fact]
    public async Task StepTwo_KeepsWhatWasTyped_WhenYouLeaveAndReturn()
    {
        var cut = RenderHost();
        await PressAsync(cut, 1);
        await FillStepTwoAsync(cut);

        await PressAsync(cut, 1);
        await PressAsync(cut, 0);

        Assert.Equal("Prostir", cut.FindAll("input.lf-input")[0].GetAttribute("value"));
        // The address follows the name and is a row (DEC-414), so it is read from the row, and the second input is the city.
        Assert.Contains("prostir", cut.Find("[data-testid=premises-slug-row]").TextContent);
    }

    // «Додати зал» needs a space to add the hall to: a notice, not a wizard that cannot get past step 2 (review of #8004).
    [Fact]
    public void TheHallMode_WithoutAStudio_ShowsTheForbiddenNotice_NotTheWizard()
    {
        var cut = Render<PremisesWizardHost>(p => p.Add(h => h.Mode, PremisesWizardMode.Hall));

        Assert.NotNull(cut.Find("[role=alert]"));
        Assert.Empty(cut.FindAll(".wiz-seg"));
        Assert.Null(Dock.Current);
    }

    // «Новий простір» is the way in for a person with no space yet (#8552), so a missing studio is its ordinary case.
    [Fact]
    public void TheSpaceMode_WithoutAStudio_OpensTheWizard()
    {
        var cut = RenderNewSpaceHost();

        Assert.Empty(cut.FindAll("[role=alert]"));
        Assert.Equal(5, cut.FindAll(".wiz-seg").Count);
        Assert.Equal("Your premises", cut.Find("h1").TextContent);
    }

    private readonly Guid _userId = Guid.NewGuid();

    // A person who has an account and no studio: the id of the account, and no tenant claim.
    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderNewSpaceHost()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Olena"),
            new Claim(ClaimTypes.NameIdentifier, _userId.ToString()),
        ], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<PremisesWizardHost>());
    }

    private async Task<IRenderedComponent<CascadingValue<Task<AuthenticationState>>>> NewSpaceStepFiveAsync()
    {
        var cut = RenderNewSpaceHost();
        await PressAsync(cut, 1);
        await FillStepTwoAsync(cut);
        for (var i = 0; i < 3; i++)
            await PressAsync(cut, 1);
        await cut.InvokeAsync(() => cut.Find("input[name=premises-hour-price]").Input("300"));
        return cut;
    }

    [Fact]
    public async Task NewSpace_Create_SendsWhatTheStepsHold_ForTheSignedInAccount_AndReissuesTheCookie()
    {
        _spaceCreator.CreateAsync(default, default!, default).ReturnsForAnyArgs(
            new FlowOS.Web.Practitioner.PremisesSpaceResult(FlowOS.Web.Practitioner.PremisesSpaceOutcome.Created, null, Guid.NewGuid()));
        var cut = await NewSpaceStepFiveAsync();

        await PressAsync(cut, 1);

        var call = Assert.Single(_spaceCreator.ReceivedCalls());
        var args = call.GetArguments();
        Assert.Equal(_userId, args[0]);
        var request = Assert.IsType<FlowOS.Web.Practitioner.PremisesSpaceRequest>(args[1]);
        Assert.Equal("Prostir", request.Name);
        Assert.Equal("prostir", request.Slug);
        Assert.Null(request.City);
        Assert.Equal(30000, request.Terms.HourPriceKopecks);
        Assert.Null(request.Terms.HallId);
        Assert.EndsWith("/account/refresh-claims?returnUrl=%2Fme%2Ffeed", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public async Task NewSpace_ATakenAddress_ReturnsToStepTwo_AndSavesNothingMore()
    {
        _spaceCreator.CreateAsync(default, default!, default).ReturnsForAnyArgs(
            new FlowOS.Web.Practitioner.PremisesSpaceResult(FlowOS.Web.Practitioner.PremisesSpaceOutcome.Refused, "tenant.slug_taken"));
        var cut = await NewSpaceStepFiveAsync();

        await PressAsync(cut, 1);

        Assert.Equal("How to find you", cut.Find("h1").TextContent);
        Assert.DoesNotContain("refresh-claims", Services.GetRequiredService<NavigationManager>().Uri);
    }

    // Board NewSpaceError: a refusal leaves the wizard on step 5, the finish key reads «Try again», and nothing was saved.
    [Fact]
    public async Task NewSpace_AnyOtherRefusal_ShowsTheErrorLine_AndStaysOnStepFive()
    {
        _spaceCreator.CreateAsync(default, default!, default).ReturnsForAnyArgs(
            new FlowOS.Web.Practitioner.PremisesSpaceResult(FlowOS.Web.Practitioner.PremisesSpaceOutcome.Refused, "tenant.invalid"));
        var cut = await NewSpaceStepFiveAsync();

        await PressAsync(cut, 1);

        Assert.NotNull(cut.Find(".premises-create-error"));
        Assert.Equal("Rental terms", cut.Find("h1").TextContent);
        Assert.DoesNotContain("refresh-claims", Services.GetRequiredService<NavigationManager>().Uri);
    }

    // Board NewSpaceNoRent: the space exists, its terms were not saved — the venues list says so once.
    [Fact]
    public async Task NewSpace_TermsNotSaved_LeavesTheNoticeForTheVenuesList()
    {
        var hall = Guid.NewGuid();
        _spaceCreator.CreateAsync(default, default!, default).ReturnsForAnyArgs(
            new FlowOS.Web.Practitioner.PremisesSpaceResult(FlowOS.Web.Practitioner.PremisesSpaceOutcome.CreatedPartially, "space.part_not_saved", hall, TermsNotSaved: true));
        var cut = await NewSpaceStepFiveAsync();

        await PressAsync(cut, 1);

        Assert.Equal(new FlowOS.Web.Practitioner.PremisesHallWithoutRent(hall, "space.part_not_saved"), Session.HallWithoutRent);
        Assert.EndsWith("/account/refresh-claims?returnUrl=%2Fpractitioner%2Fvenues", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public async Task StepTwo_AFailedCheck_ShowsNoVerdict_AndDoesNotBreakTheStep()
    {
        var cut = RenderHost();
        await PressAsync(cut, 1);
        _premises.Fail = true;
        await OpenSlugFieldAsync(cut);

        await cut.InvokeAsync(() => cut.FindAll("input.lf-input")[1].Change("prostir"));

        Assert.Empty(cut.FindAll(".premises-slug-state"));
        Assert.Equal("How to find you", cut.Find("h1").TextContent);
    }

    private static string[] Pills(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        cut.FindAll(".premises-cond-pill").Select(e => e.TextContent.Trim()).ToArray();

    [Fact]
    public async Task StepThree_ShowsTheTopOfTheCatalogue_WithTheGeneratorAndWithoutTheShelter()
    {
        var cut = RenderHost();
        await GoToStepThreeAsync(cut);

        Assert.Equal("Conditions", cut.Find("h1").TextContent);
        Assert.Equal(["Generator", "Internet without power", "Step-free", "Accessible toilet", "Shower", "Changing room", "Mats"], Pills(cut));
    }

    [Fact]
    public async Task StepThree_ATapChoosesAPillWithATick_AndASecondTapClearsIt()
    {
        var cut = RenderHost();
        await GoToStepThreeAsync(cut);

        await cut.InvokeAsync(() => cut.FindAll(".premises-cond-pill")[2].Click());
        Assert.Equal("true", cut.FindAll(".premises-cond-pill")[2].GetAttribute("aria-pressed"));
        Assert.Equal("✓ Step-free", Pills(cut)[2]);

        await cut.InvokeAsync(() => cut.FindAll(".premises-cond-pill")[2].Click());
        Assert.Equal("false", cut.FindAll(".premises-cond-pill")[2].GetAttribute("aria-pressed"));
        Assert.Equal("Step-free", Pills(cut)[2]);
    }

    [Fact]
    public async Task StepThree_TheGenerator_AsksForHoursInASheet_AndShowsThemInThePill()
    {
        var cut = RenderHost();
        await GoToStepThreeAsync(cut);

        await cut.InvokeAsync(() => cut.FindAll(".premises-cond-pill")[0].Click());
        Assert.NotEmpty(cut.FindAll(".phs-sheet"));
        Assert.Equal("Generator", Pills(cut)[0]);

        await cut.InvokeAsync(() => cut.Find("input[name=premises-hours]").Input("6"));
        await cut.InvokeAsync(() => cut.FindAll(".phs-btn").Last().Click());

        Assert.Empty(cut.FindAll(".phs-sheet"));
        Assert.Equal("✓ Generator · up to 6 h", Pills(cut)[0]);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("25")]
    [InlineData("")]
    public async Task StepThree_TheHoursSheet_RefusesWhatIsOutsideOneToTwentyFour(string typed)
    {
        var cut = RenderHost();
        await GoToStepThreeAsync(cut);
        await cut.InvokeAsync(() => cut.FindAll(".premises-cond-pill")[0].Click());

        await cut.InvokeAsync(() => cut.Find("input[name=premises-hours]").Input(typed));

        Assert.False(cut.FindAll(".phs-btn").Last().HasAttribute("disabled"));
        Assert.Empty(cut.FindAll(".phs-sheet .lf-msg"));
        await cut.InvokeAsync(() => cut.FindAll(".phs-btn").Last().Click());

        Assert.Single(cut.FindAll(".phs-sheet .lf-msg"));
        Assert.Single(cut.FindAll(".phs-sheet"));
    }

    [Fact]
    public async Task StepThree_TheHoursSheet_CanRemoveAChosenGenerator()
    {
        var cut = RenderHost();
        await GoToStepThreeAsync(cut);
        await cut.InvokeAsync(() => cut.FindAll(".premises-cond-pill")[0].Click());
        await cut.InvokeAsync(() => cut.Find("input[name=premises-hours]").Input("4"));
        await cut.InvokeAsync(() => cut.FindAll(".phs-btn").Last().Click());

        await cut.InvokeAsync(() => cut.FindAll(".premises-cond-pill")[0].Click());
        await cut.InvokeAsync(() => cut.Find(".phs-btn--quiet").Click());

        Assert.Equal("Generator", Pills(cut)[0]);
        Assert.Empty(cut.FindAll(".phs-sheet"));
    }

    // ── #10379 (DEC-409; board AmenEditQueue): step 3 «Черга відключень» — only for a region whose schedule the platform reads ──

    private sealed class HeldSchedule(FlowOS.Modules.Integrations.Application.PowerSchedule.PowerRegionSchedule held)
        : FlowOS.Modules.Integrations.Application.PowerSchedule.IPowerScheduleSnapshots
    {
        public FlowOS.Modules.Integrations.Application.PowerSchedule.PowerRegionSchedule? Get(string regionId) => held.RegionId == regionId ? held : null;

        public void Set(FlowOS.Modules.Integrations.Application.PowerSchedule.PowerRegionSchedule schedule) => throw new NotSupportedException();
    }

    private void PowerScheduleFlag(bool on) =>
        _flags.IsEnabled(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.IntegrationsPowerSchedule).Returns(on);

    private static async Task TypeCityAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string city) =>
        await cut.InvokeAsync(() => cut.FindAll("input.lf-input")[1].Change(city));

    private static string? QueueRow(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        cut.FindAll(".premises-queue-row").SingleOrDefault() is { } row
            ? row.QuerySelector(".premises-queue-label")!.TextContent + " | " + row.QuerySelector(".premises-queue-value")!.TextContent.Replace("⌄", string.Empty).Trim()
            : null;

    private async Task<IRenderedComponent<CascadingValue<Task<AuthenticationState>>>> StepThreeOfANewSpaceInAsync(string city)
    {
        var cut = RenderNewSpaceHost();
        await PressAsync(cut, 1);
        await FillStepTwoAsync(cut);
        await TypeCityAsync(cut, city);
        await PressAsync(cut, 1);
        return cut;
    }

    [Fact]
    public async Task StepThree_PowerQueue_IsHiddenWhileTheFlagIsOff()
    {
        PowerScheduleFlag(false);
        var cut = await StepThreeOfANewSpaceInAsync("Київ");

        Assert.Null(QueueRow(cut));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Львів")]
    [InlineData("Київська область")]
    public async Task StepThree_PowerQueue_IsHiddenForACityTheSourceHasNoFileFor(string city)
    {
        PowerScheduleFlag(true);
        var cut = await StepThreeOfANewSpaceInAsync(city);

        Assert.Null(QueueRow(cut));
    }

    [Fact]
    public async Task StepThree_PowerQueue_ShowsAnEmptyRow_ForKyivWhenTheScheduleIsHeld()
    {
        PowerScheduleFlag(true);
        var cut = await StepThreeOfANewSpaceInAsync("Київ");

        Assert.Equal("Outage queue | not set", QueueRow(cut));
    }

    [Fact]
    public async Task StepThree_PowerQueue_TheSheetListsTheQueuesInOrder_AndOnePickFillsTheRow()
    {
        PowerScheduleFlag(true);
        var cut = await StepThreeOfANewSpaceInAsync("Київ");

        await cut.InvokeAsync(() => cut.Find(".premises-queue-row").Click());
        Assert.Equal(["Not set", "1.1", "3.1"], cut.FindAll(".pqs-row").Select(r => r.TextContent.Trim()).ToArray());

        await cut.InvokeAsync(() => cut.FindAll(".pqs-row")[2].Click());

        Assert.Empty(cut.FindAll(".pqs-sheet"));
        Assert.Equal("Outage queue | 3.1", QueueRow(cut));
    }

    [Fact]
    public async Task StepThree_PowerQueue_NotSetClearsAChosenQueue()
    {
        PowerScheduleFlag(true);
        var cut = await StepThreeOfANewSpaceInAsync("Київ");
        await cut.InvokeAsync(() => cut.Find(".premises-queue-row").Click());
        await cut.InvokeAsync(() => cut.FindAll(".pqs-row")[1].Click());

        await cut.InvokeAsync(() => cut.Find(".premises-queue-row").Click());
        await cut.InvokeAsync(() => cut.FindAll(".pqs-row")[0].Click());

        Assert.Equal("Outage queue | not set", QueueRow(cut));
    }

    private async Task<FlowOS.Web.Practitioner.PremisesSpaceRequest> CreateWithQueueAsync(string cityOnCreate, bool pickQueue)
    {
        PowerScheduleFlag(true);
        _spaceCreator.CreateAsync(default, default!, default).ReturnsForAnyArgs(
            new FlowOS.Web.Practitioner.PremisesSpaceResult(FlowOS.Web.Practitioner.PremisesSpaceOutcome.Created, null, Guid.NewGuid()));
        var cut = await StepThreeOfANewSpaceInAsync("Київ");
        if (pickQueue)
        {
            await cut.InvokeAsync(() => cut.Find(".premises-queue-row").Click());
            await cut.InvokeAsync(() => cut.FindAll(".pqs-row")[2].Click());
        }

        if (cityOnCreate != "Київ")
        {
            await PressAsync(cut, 0);
            await TypeCityAsync(cut, cityOnCreate);
            await PressAsync(cut, 1);
        }

        await PressAsync(cut, 1);
        await PressAsync(cut, 1);
        await cut.InvokeAsync(() => cut.Find("input[name=premises-hour-price]").Input("300"));
        await PressAsync(cut, 1);

        var call = Assert.Single(_spaceCreator.ReceivedCalls());
        return Assert.IsType<FlowOS.Web.Practitioner.PremisesSpaceRequest>(call.GetArguments()[1]);
    }

    [Fact]
    public async Task NewSpace_Create_CarriesTheChosenQueueByTheKeyTheSourcePublishes()
    {
        Assert.Equal("GPV3.1", (await CreateWithQueueAsync("Київ", pickQueue: true)).PowerOutageQueue);
    }

    [Fact]
    public async Task NewSpace_Create_WithNoQueueChosen_CarriesNone()
    {
        Assert.Null((await CreateWithQueueAsync("Київ", pickQueue: false)).PowerOutageQueue);
    }

    [Fact]
    public async Task NewSpace_Create_DropsAQueueOfAnotherCity_WhenTheCityWasChangedAfterChoosingIt()
    {
        Assert.Null((await CreateWithQueueAsync("Львів", pickQueue: true)).PowerOutageQueue);
    }

    // ── slice 4c (#8128): step 3 «Поруч» — the metro and the shelter, each in a sheet ──

    private static string[] NearbyRows(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        [.. cut.FindAll(".premises-near-row").Select(r => r.QuerySelector(".premises-near-label")!.TextContent + " | " + r.QuerySelector(".premises-near-value")!.TextContent)];

    private static async Task SetMetresAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, int row, string metres)
    {
        await cut.InvokeAsync(() => cut.FindAll(".premises-near-row")[row].Click());
        await cut.InvokeAsync(() => cut.Find("input[name=premises-nearby-metres]").Input(metres));
        await cut.InvokeAsync(() => cut.FindAll(".pns-btn").Last().Click());
    }

    [Fact]
    public async Task StepThree_Nearby_ShowsOneEmptyRow_TheMetro_UnderThePills()
    {
        var cut = RenderHost();
        await GoToStepThreeAsync(cut);

        Assert.Equal(["Metro | Not set"], NearbyRows(cut));   // the shelter is entered once, on step 4 (DEC-371)
    }

    [Fact]
    public async Task StepThree_Nearby_TheMetroTakesADistance_AndTheRowShowsIt()
    {
        var cut = RenderHost();
        await GoToStepThreeAsync(cut);

        await SetMetresAsync(cut, 0, "400");

        Assert.Empty(cut.FindAll(".pns-sheet"));
        Assert.Equal("Metro | 400 m", NearbyRows(cut)[0]);
    }

    [Fact]
    public async Task StepThree_Nearby_TheSheetAsksForADistanceOnly_NoPlaceWordAndNoShelterRow()
    {
        var cut = RenderHost();
        await GoToStepThreeAsync(cut);

        await cut.InvokeAsync(() => cut.FindAll(".premises-near-row")[0].Click());

        Assert.Empty(cut.FindAll(".pns-choice"));
        Assert.NotEmpty(cut.FindAll("input[name=premises-nearby-metres]"));
        Assert.Single(cut.FindAll(".premises-near-row"));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("20001")]
    [InlineData("")]
    [InlineData("-5")]
    [InlineData("+5")]
    [InlineData("1,000")]
    [InlineData("4 00")]
    public async Task StepThree_Nearby_TheSheetRefusesADistanceOutsideTheDomainsBound(string typed)
    {
        var cut = RenderHost();
        await GoToStepThreeAsync(cut);
        await cut.InvokeAsync(() => cut.FindAll(".premises-near-row")[0].Click());

        await cut.InvokeAsync(() => cut.Find("input[name=premises-nearby-metres]").Input(typed));

        Assert.False(cut.FindAll(".pns-btn").Last().HasAttribute("disabled"));
        await cut.InvokeAsync(() => cut.FindAll(".pns-btn").Last().Click());

        Assert.Single(cut.FindAll(".pns-sheet .lf-msg"));
        Assert.Single(cut.FindAll(".pns-sheet"));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("20000")]
    public async Task StepThree_Nearby_TheBoundsThemselvesAreAccepted(string typed)
    {
        var cut = RenderHost();
        await GoToStepThreeAsync(cut);

        await SetMetresAsync(cut, 0, typed);

        Assert.Equal(typed == "1" ? "Metro | 1 m" : "Metro | 20,000 m", NearbyRows(cut)[0]);
    }

    [Fact]
    public async Task StepThree_Nearby_ARowIsNotSetUntilDone_AndCanBeRemoved()
    {
        var cut = RenderHost();
        await GoToStepThreeAsync(cut);
        await cut.InvokeAsync(() => cut.FindAll(".premises-near-row")[0].Click());
        await cut.InvokeAsync(() => cut.Find("input[name=premises-nearby-metres]").Input("250"));
        await cut.InvokeAsync(() => cut.Find(".fsh-scrim").Click());
        Assert.Equal("Metro | Not set", NearbyRows(cut)[0]);

        await SetMetresAsync(cut, 0, "250");
        await cut.InvokeAsync(() => cut.FindAll(".premises-near-row")[0].Click());
        await cut.InvokeAsync(() => cut.Find(".pns-btn--quiet").Click());

        Assert.Equal("Metro | Not set", NearbyRows(cut)[0]);
    }

    [Fact]
    public async Task StepThree_Nearby_IsOptional_NextNeverWaitsForIt()
    {
        var cut = RenderHost();
        await GoToStepThreeAsync(cut);

        await PressAsync(cut, 1);

        Assert.Empty(cut.FindAll(".premises-near-row"));
    }

    // ── slice 5b-1 (#8136): «Додати зал» — the hall mode and the hall step ──

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderHallHost(string? returnUrl = null)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Host"),
            new Claim("tenant_id", _tenant.Value.ToString()),
        ], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<PremisesWizardHost>(c => c.Add(p => p.Mode, PremisesWizardMode.Hall).Add(p => p.ReturnUrl, returnUrl)));
    }

    private static async Task TypeHallAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string name, string capacity)
    {
        await cut.InvokeAsync(() => cut.Find("input[name=premises-hall-name]").Input(name));
        await cut.InvokeAsync(() => cut.Find("input[name=premises-hall-capacity]").Input(capacity));
    }

    [Fact]
    public void HallMode_HasTwoSteps_TheHallStepFirst_AndNoSpaceRows()
    {
        var cut = RenderHallHost();

        Assert.Equal(2, cut.FindAll(".wiz-seg").Count);
        Assert.NotEmpty(cut.FindAll("input[name=premises-hall-name]"));
        Assert.NotEmpty(cut.FindAll("input[name=premises-hall-capacity]"));
        Assert.Empty(cut.FindAll(".premises-near-row"));
        Assert.Empty(cut.FindAll("input[name=premises-slug]"));
    }

    [Fact]
    public void HallMode_ShowsTheSpacesKindAndMode_ReadOnly_ReadForTheViewersOwnTenant()
    {
        var cut = RenderHallHost();

        cut.WaitForAssertion(() =>
        {
            var lines = cut.FindAll(".premises-hall-profile dd").Select(d => d.TextContent).ToArray();
            Assert.Equal(["Classroom", "Both"], lines);
        });
        Assert.Contains(_tenant, _premises.AskedBy);
        Assert.Empty(cut.FindAll(".premises-hall-profile input, .premises-hall-profile button"));
    }

    [Fact]
    public void HallMode_ASpaceThatIsNotFound_ShowsNoProfile_NotADefaultOne()
    {
        _premises.ProfileMissing = true;

        var cut = RenderHallHost();

        Assert.Empty(cut.FindAll(".premises-hall-profile"));
        Assert.NotEmpty(cut.FindAll("input[name=premises-hall-name]"));
    }

    [Theory]
    [InlineData("", "10", false)]
    [InlineData("Hall A", "", false)]
    [InlineData("Hall A", "0", false)]
    [InlineData("Hall A", "501", false)]
    [InlineData("Hall A", "-3", false)]
    [InlineData("Hall A", "+5", false)]
    [InlineData("Hall A", "1,000", false)]
    [InlineData("Hall A", "1", true)]
    [InlineData("Hall A", "500", true)]
    public async Task HallMode_NextWaitsForANameAndACapacityOfOneToFiveHundred(string name, string capacity, bool expected)
    {
        var cut = RenderHallHost();
        await TypeHallAsync(cut, name, capacity);

        await PressAsync(cut, 1);

        Assert.Equal(expected, cut.FindAll(".wiz-seg")[1].GetAttribute("aria-current") == "step");
    }

    // A photo is cropped in a sheet and held in the host as bytes; the step shows the preview. Found by the architecture guard: the preview was handed the TEXT of the
    // field's name until the parameter was written with its @.
    [Fact]
    public void HallMode_APickedPhoto_ShowsItsPreview_AsAnImageNotAFieldName()
    {
        JSInterop.Setup<bool>("flowosCrop.begin", _ => true).SetResult(true);
        JSInterop.Setup<string>("flowosCrop.apply", _ => true).SetResult("Y3JvcHBlZA==");
        var cut = RenderHallHost();
        Assert.Empty(cut.FindAll(".premises-hall-photo-preview"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[type=file]")));
        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("the original picked bytes", "photo.jpg", contentType: "image/jpeg"));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fsh-sheet")));
        cut.Find(".fu-crop-acts .fu-trigger").Click();

        cut.WaitForAssertion(() => Assert.StartsWith("data:image/jpeg;base64,", cut.Find(".premises-hall-photo-preview").GetAttribute("src")));
    }

    // The stepper is a second way forward: a jump from a step whose rule is not met is refused like «Далі», a jump back is free.
    [Fact]
    public async Task HallMode_TheStepperRefusesAJumpForwardFromAnIncompleteHallStep_AndAllowsItOnceComplete()
    {
        var cut = RenderHallHost();

        await cut.InvokeAsync(() => cut.FindAll(".wiz-seg")[1].Click());
        Assert.Equal("step", cut.FindAll(".wiz-seg")[0].GetAttribute("aria-current"));

        await TypeHallAsync(cut, "Hall A", "12");
        await cut.InvokeAsync(() => cut.FindAll(".wiz-seg")[1].Click());
        Assert.Equal("step", cut.FindAll(".wiz-seg")[1].GetAttribute("aria-current"));

        await cut.InvokeAsync(() => cut.FindAll(".wiz-seg")[0].Click());
        Assert.Equal("step", cut.FindAll(".wiz-seg")[0].GetAttribute("aria-current"));
    }

    // ── slice 5b-2 (#8140): step 5 — the model line, the prices, the caption, the quota row ──

    private async Task GoToHallStepFiveAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        await TypeHallAsync(cut, "Hall A", "12");
        await PressAsync(cut, 1);
    }

    private static string QuotaRow(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        cut.FindAll(".premises-rent-quota").SingleOrDefault()?.TextContent.Replace("\u00A0", " ").Trim() ?? string.Empty;

    [Fact]
    public async Task StepFive_ShowsTheModelAsALine_TwoPriceFieldsAndTheCaption()
    {
        var cut = RenderHallHost();
        await GoToHallStepFiveAsync(cut);

        Assert.Contains("Hourly rental · no commission", cut.Find(".premises-rent-lines").TextContent);
        Assert.Empty(cut.FindAll(".premises-rent-lines input, .premises-rent-lines button"));   // a line, not a choice
        Assert.NotEmpty(cut.FindAll("input[name=premises-hour-price]"));
        Assert.NotEmpty(cut.FindAll("input[name=premises-evening-price]"));
        Assert.Contains("Evening · 18–22", cut.Markup);
        Assert.Contains("FlowOS takes no percentage", cut.Markup);
    }

    [Fact]
    public async Task StepFive_PricesAreHeldInTheHost_AndComeBackWithTheStep()
    {
        var cut = RenderHallHost();
        await GoToHallStepFiveAsync(cut);
        await cut.InvokeAsync(() => cut.Find("input[name=premises-hour-price]").Input("300"));
        await cut.InvokeAsync(() => cut.Find("input[name=premises-evening-price]").Input("400"));

        await PressAsync(cut, 0);
        await PressAsync(cut, 1);

        Assert.Equal("300", cut.Find("input[name=premises-hour-price]").GetAttribute("value"));
        Assert.Equal("400", cut.Find("input[name=premises-evening-price]").GetAttribute("value"));
    }

    [Theory]
    [InlineData("0", false)]
    [InlineData("-5", false)]
    [InlineData("+5", false)]
    [InlineData("1,000", false)]
    [InlineData("1000001", false)]
    [InlineData("", false)]
    [InlineData("1", true)]
    [InlineData("300", true)]
    [InlineData("1000000", true)]
    public void StepFive_APriceIsWholeHryvnias_OneToAMillion(string typed, bool expected) =>
        Assert.Equal(expected, PremisesStepFive.IsValidPrice(typed));

    [Theory]
    [InlineData("0", true)]
    [InlineData("1000001", true)]
    [InlineData("300.5", true)]
    [InlineData("-2", true)]
    [InlineData("300", false)]
    [InlineData("", false)]   // an empty field is not yet an error — it is not typed
    public async Task StepFive_AnInvalidPrice_SaysSoUnderItsField_ButNeverBeforeItIsTyped(string typed, bool expectedError)
    {
        var cut = RenderHallHost();
        await GoToHallStepFiveAsync(cut);

        await cut.InvokeAsync(() => cut.Find("input[name=premises-hour-price]").Input(typed));

        Assert.Equal(expectedError, cut.FindAll(".premises-rent-err").Count == 1);
    }

    [Fact]
    public async Task StepFive_AFailedQuotaRead_OfAnyKind_NeverTakesThePageDown()
    {
        _rentals.QuotaFailsWith = new TimeoutException("slow");
        var cut = RenderHallHost();
        await GoToHallStepFiveAsync(cut);

        Assert.Empty(cut.FindAll(".premises-rent-quota"));
        Assert.NotEmpty(cut.FindAll("input[name=premises-hour-price]"));
    }

    // ── slice 5b-3 (#8146): «Години для оренди» and the evening that follows them ──

    private static async Task ChoosePresetAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, int index) =>
        await cut.InvokeAsync(() => cut.FindAll(".phk .seg-item")[index].Click());

    [Fact]
    public async Task StepFive_OpensWithTheDailyPreset_AndTheDefaultEvening()
    {
        var cut = await NewSpaceStepFiveAsync();

        Assert.Equal("seg-item seg-on", cut.FindAll(".phk .seg-item")[0].GetAttribute("class")?.Replace("  ", " ").Trim());
        Assert.Contains("Evening · 18–22", cut.Markup);
        Assert.Empty(cut.FindAll(".phk-day"));
    }

    [Fact]
    public async Task StepFive_TheWeekdaysPreset_ClipsTheEveningToTheHoursItEndsAt()
    {
        var cut = await NewSpaceStepFiveAsync();

        await ChoosePresetAsync(cut, 1);

        Assert.Contains("Evening · 18–21", cut.Markup);
        Assert.NotEmpty(cut.FindAll("input[name=premises-evening-price]"));
    }

    [Fact]
    public async Task StepFive_AHallThatClosesBeforeTheEvening_HasNoEveningPriceAndSaysWhy()
    {
        var cut = await NewSpaceStepFiveAsync();
        await ChoosePresetAsync(cut, 2);

        foreach (var field in cut.FindComponents<FlowTimeField>().Where(f => f.Instance.Name?.StartsWith("phk-to-") == true).ToList())
            await cut.InvokeAsync(() => field.Instance.ValueChanged.InvokeAsync("17:00"));

        Assert.Empty(cut.FindAll("input[name=premises-evening-price]"));
        Assert.Contains("no evening price", cut.Markup);
        Assert.NotEmpty(cut.FindAll("input[name=premises-hour-price]"));   // the hour price is still asked
    }

    // The hours are only INCOMPLETE (no open day): that says nothing about the evening, so the price the person typed must not vanish behind a «no evening» claim.
    [Fact]
    public async Task StepFive_IncompleteHours_KeepTheEveningPrice_AndDoNotClaimThereIsNoEvening()
    {
        var cut = await NewSpaceStepFiveAsync();
        await cut.InvokeAsync(() => cut.Find("input[name=premises-evening-price]").Input("400"));
        await ChoosePresetAsync(cut, 2);

        for (var day = 0; day < 7; day++)
        {
            var index = day;
            await cut.InvokeAsync(() => cut.FindAll(".phk-open")[index].Click());
        }

        Assert.Empty(cut.FindAll(".phk-open--on"));
        Assert.Equal("400", cut.Find("input[name=premises-evening-price]").GetAttribute("value"));
        Assert.DoesNotContain("no evening price", cut.Markup);
    }

    [Fact]
    public async Task StepFive_TheChosenHours_AreHeldInTheHost_AndComeBackWithTheStep()
    {
        var cut = await NewSpaceStepFiveAsync();
        await ChoosePresetAsync(cut, 1);

        await PressAsync(cut, 0);
        await PressAsync(cut, 1);

        Assert.Equal("seg-item seg-on", cut.FindAll(".phk .seg-item")[1].GetAttribute("class")?.Replace("  ", " ").Trim());
        Assert.Contains("Evening · 18–21", cut.Markup);
    }

    [Fact]
    public async Task StepFive_InSpaceMode_AlsoAsksForTheHours()
    {
        var cut = RenderHost();
        await cut.InvokeAsync(() => cut.FindAll(".wiz-seg")[4].Click());
        await cut.InvokeAsync(() => cut.FindAll(".wiz-seg")[3].Click());
        await PressAsync(cut, 1);

        Assert.NotEmpty(cut.FindAll(".phk"));
    }

    [Fact]
    public async Task StepFive_InHallMode_TheQuotaRowCountsTheHallBeingCreated_ForTheViewersOwnTenant()
    {
        _rentals.Quota = new(1, 0);
        var cut = RenderHallHost();
        await GoToHallStepFiveAsync(cut);

        var row = QuotaRow(cut);
        Assert.Contains("Halls for rent", row);
        Assert.Contains("1 of 1", row);
        Assert.Contains("Pro — no limit", row);
        Assert.DoesNotContain("over the limit", row);
        Assert.Empty(cut.FindAll(".premises-rent-over"));
        Assert.Contains(_tenant, _rentals.QuotaAskedBy);
    }

    [Fact]
    public async Task StepFive_InHallMode_APastTheLimitRowSaysSo_AndExplains()
    {
        _rentals.Quota = new(1, 1);
        var cut = RenderHallHost();
        await GoToHallStepFiveAsync(cut);

        Assert.Contains("2 of 1", QuotaRow(cut));
        Assert.Contains("over the limit", QuotaRow(cut));
        Assert.Contains("create the hall without rental", cut.Find(".premises-rent-over").TextContent);
        Assert.NotEmpty(cut.FindAll(".premises-rent-quota--over"));
    }

    [Fact]
    public async Task StepFive_InHallMode_AProStudio_HasNoQuotaRow()
    {
        _rentals.Quota = new(null, 7);
        var cut = RenderHallHost();
        await GoToHallStepFiveAsync(cut);

        Assert.Empty(cut.FindAll(".premises-rent-quota"));
        Assert.NotEmpty(cut.FindAll("input[name=premises-hour-price]"));   // the step itself is there: the absence is the row, not the page
    }

    [Fact]
    public async Task StepFive_InHallMode_AFailedQuotaRead_ShowsNoRow_NotAMadeUpCount()
    {
        _rentals.QuotaFails = true;
        var cut = RenderHallHost();
        await GoToHallStepFiveAsync(cut);

        Assert.Empty(cut.FindAll(".premises-rent-quota"));
        Assert.NotEmpty(cut.FindAll("input[name=premises-hour-price]"));
    }

    private async Task GoToSpaceStepFiveAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        await cut.InvokeAsync(() => cut.FindAll(".wiz-seg")[4].Click());
        await cut.InvokeAsync(() => cut.FindAll(".wiz-seg")[3].Click());
        await PressAsync(cut, 1);
    }

    [Fact]
    public async Task StepFive_InSpaceMode_ShowsTheQuotaRowOfAStudioThatDoesNotExistYet_FromThePlansOwnLimit()
    {
        _rentals.Quota = new(1, 1);
        _rentals.NewSpaceQuota = new(1, 0);
        var cut = RenderHost();
        await GoToSpaceStepFiveAsync(cut);

        var row = QuotaRow(cut);
        Assert.Contains("Halls for rent", row);
        Assert.Contains("1 of 1", row);
        Assert.Contains("Pro — no limit", row);
        Assert.NotEmpty(cut.FindAll("input[name=premises-hour-price]"));
        Assert.Empty(_rentals.QuotaAskedBy);   // the signed-in studio's count would be the wrong one
    }

    [Fact]
    public async Task StepFive_InSpaceMode_AFailedQuotaRead_ShowsNoRow_NotAMadeUpCount()
    {
        _rentals.NewSpaceQuotaFails = true;
        var cut = RenderHost();
        await GoToSpaceStepFiveAsync(cut);

        Assert.Empty(cut.FindAll(".premises-rent-quota"));
        Assert.NotEmpty(cut.FindAll("input[name=premises-hour-price]"));
    }

    [Fact]
    public async Task HallMode_BackFromStepFive_ReturnsToTheHallWithItsValues()
    {
        var cut = RenderHallHost();
        await TypeHallAsync(cut, "Hall A", "12");
        await PressAsync(cut, 1);

        Assert.Empty(cut.FindAll("input[name=premises-hall-name]"));

        await PressAsync(cut, 0);

        Assert.Equal("Hall A", cut.Find("input[name=premises-hall-name]").GetAttribute("value"));
        Assert.Equal("12", cut.Find("input[name=premises-hall-capacity]").GetAttribute("value"));
    }

    private static async Task AddOwnAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string name)
    {
        await cut.InvokeAsync(() => cut.Find(".premises-cond-add").Click());
        await cut.InvokeAsync(() => cut.Find("input[name=premises-own-name]").Input(name));
        await cut.InvokeAsync(() => cut.Find(".pocs-btn").Click());
    }

    [Fact]
    public async Task StepThree_AddingAnOwnCondition_ShowsItDashed_AndRemovingItTakesItAway()
    {
        var cut = RenderHost();
        await GoToStepThreeAsync(cut);

        await AddOwnAsync(cut, "  Sauna  ");

        Assert.Empty(cut.FindAll(".pocs-sheet"));
        Assert.Equal("Sauna", cut.Find(".premises-cond-own-text").TextContent);

        await cut.InvokeAsync(() => cut.Find(".premises-cond-own-remove").Click());
        Assert.Empty(cut.FindAll(".premises-cond-own"));
    }

    [Fact]
    public async Task StepThree_AnOwnCondition_NeedsAFreshNameOfAtMostThirty()
    {
        var cut = RenderHost();
        await GoToStepThreeAsync(cut);
        await AddOwnAsync(cut, "Sauna");

        await cut.InvokeAsync(() => cut.Find(".premises-cond-add").Click());
        await cut.InvokeAsync(() => cut.Find("input[name=premises-own-name]").Input("sauna"));
        Assert.False(cut.Find(".pocs-btn").HasAttribute("disabled"));
        Assert.Contains("already in the list", cut.Find(".pocs-note").TextContent);
        await cut.InvokeAsync(() => cut.Find(".pocs-btn").Click());
        Assert.Single(cut.FindAll(".pocs-sheet"));
        Assert.Empty(cut.FindAll(".pocs-sheet .lf-msg"));

        await cut.InvokeAsync(() => cut.Find("input[name=premises-own-name]").Input("   "));
        await cut.InvokeAsync(() => cut.Find(".pocs-btn").Click());
        Assert.Single(cut.FindAll(".pocs-sheet .lf-msg"));
        Assert.Single(cut.FindAll(".pocs-sheet"));
        Assert.Equal("30", cut.Find("input[name=premises-own-name]").GetAttribute("maxlength"));
    }

    [Fact]
    public async Task StepThree_AnOwnName_ThatReadsLikeASystemOne_OffersItAndATapPicksTheSystemOne()
    {
        var cut = RenderHost();
        await GoToStepThreeAsync(cut);

        await cut.InvokeAsync(() => cut.Find(".premises-cond-add").Click());
        await cut.InvokeAsync(() => cut.Find("input[name=premises-own-name]").Input("Mats for shavasana"));
        Assert.Equal("Mats", cut.Find(".pocs-similar-pill").TextContent.Trim());

        await cut.InvokeAsync(() => cut.Find("input[name=premises-own-name]").Input("Sauna"));
        Assert.Empty(cut.FindAll(".pocs-similar"));

        await cut.InvokeAsync(() => cut.Find("input[name=premises-own-name]").Input("Mats for shavasana"));
        await cut.InvokeAsync(() => cut.Find(".pocs-similar-pill").Click());

        Assert.Empty(cut.FindAll(".pocs-sheet"));
        Assert.Empty(cut.FindAll(".premises-cond-own"));
        Assert.Equal("true", cut.FindAll(".premises-cond-pill").Single(e => e.TextContent.Contains("Mats")).GetAttribute("aria-pressed"));
    }

    [Fact]
    public async Task StepThree_ASimilarSystemOneOutsideTheTopEight_BecomesAChosenPill_AndATapTakesItOff()
    {
        var cut = RenderHost();
        await GoToStepThreeAsync(cut);
        Assert.DoesNotContain(Pills(cut), p => p.Contains("Towels"));

        await cut.InvokeAsync(() => cut.Find(".premises-cond-add").Click());
        await cut.InvokeAsync(() => cut.Find("input[name=premises-own-name]").Input("Towels for guests"));
        await cut.InvokeAsync(() => cut.Find(".pocs-similar-pill").Click());

        var pill = cut.FindAll(".premises-cond-pill").Single(e => e.TextContent.Contains("Towels"));
        Assert.Equal("true", pill.GetAttribute("aria-pressed"));

        await cut.InvokeAsync(() => pill.Click());
        Assert.DoesNotContain(Pills(cut), p => p.Contains("Towels"));
    }

    [Fact]
    public async Task StepThree_TheSimilarHint_NeverOffersAConditionWithADetailThatStepThreeCannotShow()
    {
        var cut = RenderHost();
        await GoToStepThreeAsync(cut);

        await cut.InvokeAsync(() => cut.Find(".premises-cond-add").Click());
        await cut.InvokeAsync(() => cut.Find("input[name=premises-own-name]").Input("Shelter"));

        Assert.Empty(cut.FindAll(".pocs-similar"));
    }

    [Fact]
    public async Task StepThree_TenOwnConditionsIsTheLimit_TheAddKeyGoesAway()
    {
        var cut = RenderHost();
        await GoToStepThreeAsync(cut);

        for (var i = 1; i <= 10; i++)
            await AddOwnAsync(cut, $"Own {i}");

        Assert.Equal(10, cut.FindAll(".premises-cond-own").Count);
        Assert.Empty(cut.FindAll(".premises-cond-add"));
    }

    [Fact]
    public async Task StepThree_KeepsTheChoice_WhenYouLeaveAndReturn()
    {
        var cut = RenderHost();
        await GoToStepThreeAsync(cut);
        await cut.InvokeAsync(() => cut.FindAll(".premises-cond-pill")[4].Click());
        await AddOwnAsync(cut, "Sauna");

        await PressAsync(cut, 1);
        await PressAsync(cut, 0);

        Assert.Equal("true", cut.FindAll(".premises-cond-pill")[4].GetAttribute("aria-pressed"));
        Assert.Equal("Sauna", cut.Find(".premises-cond-own-text").TextContent);
    }

    private async Task GoToStepFourAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        await GoToStepThreeAsync(cut);
        await PressAsync(cut, 1);
    }

    private Task TypeAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string name, string value) =>
        cut.InvokeAsync(() => cut.Find($"input[name={name}]").Change(value));

    private static string[] Rules(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        cut.FindAll(".premises-rule-title").Select(e => e.TextContent.Trim()).ToArray();

    [Fact]
    public async Task StepFour_WithNoShelterNamed_AsksOnlyForIt_AndLetsYouGoOn()
    {
        var cut = RenderHost();
        await GoToStepFourAsync(cut);

        Assert.Equal("During an alarm", cut.Find("h1").TextContent);
        Assert.Single(cut.FindAll("input.lf-input"));
        Assert.Empty(cut.FindAll(".premises-rule"));

        await PressAsync(cut, 1);
        Assert.Equal("Rental terms", cut.Find("h1").TextContent);
    }

    [Fact]
    public async Task StepFour_NamingAShelter_AsksForMinutes_TheRule_AndTheThreshold()
    {
        var cut = RenderHost();
        await GoToStepFourAsync(cut);

        await TypeAsync(cut, "premises-shelter-where", "Basement of the building");

        Assert.Equal(["Pause and shelter", "Continue on site", "Cancel"], Rules(cut));
        Assert.Equal("true", cut.FindAll(".premises-rule")[0].GetAttribute("aria-checked"));
        Assert.Equal("45", cut.Find("input[name=premises-shelter-transfer]").GetAttribute("value"));
        Assert.Contains("Students see the rule before they book", cut.Markup);
    }

    [Fact]
    public async Task StepFour_TheThresholdBelongsOnlyToTheRuleThatPauses()
    {
        var cut = RenderHost();
        await GoToStepFourAsync(cut);
        await TypeAsync(cut, "premises-shelter-where", "Basement");

        await cut.InvokeAsync(() => cut.FindAll(".premises-rule")[1].Click());
        Assert.Empty(cut.FindAll("input[name=premises-shelter-transfer]"));
        Assert.Equal("true", cut.FindAll(".premises-rule")[1].GetAttribute("aria-checked"));

        await cut.InvokeAsync(() => cut.FindAll(".premises-rule")[2].Click());
        Assert.Empty(cut.FindAll("input[name=premises-shelter-transfer]"));

        await cut.InvokeAsync(() => cut.FindAll(".premises-rule")[0].Click());
        Assert.Single(cut.FindAll("input[name=premises-shelter-transfer]"));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("-1", false)]
    [InlineData("31", false)]
    [InlineData("abc", false)]
    [InlineData("0", true)]
    [InlineData("30", true)]
    public async Task StepFour_ANamedShelter_NeedsMinutesFromZeroToThirty(string minutes, bool goesOn)
    {
        var cut = RenderHost();
        await GoToStepFourAsync(cut);
        await TypeAsync(cut, "premises-shelter-where", "Basement");
        await TypeAsync(cut, "premises-shelter-minutes", minutes);

        await PressAsync(cut, 1);

        Assert.Equal(goesOn ? "Rental terms" : "During an alarm", cut.Find("h1").TextContent);
    }

    [Theory]
    [InlineData("0", false)]
    [InlineData("241", false)]
    [InlineData("1", true)]
    [InlineData("240", true)]
    public async Task StepFour_ThePausingRule_NeedsAThresholdFromOneToTwoHundredForty(string threshold, bool goesOn)
    {
        var cut = RenderHost();
        await GoToStepFourAsync(cut);
        await TypeAsync(cut, "premises-shelter-where", "Basement");
        await TypeAsync(cut, "premises-shelter-minutes", "5");
        await TypeAsync(cut, "premises-shelter-transfer", threshold);

        await PressAsync(cut, 1);

        Assert.Equal(goesOn ? "Rental terms" : "During an alarm", cut.Find("h1").TextContent);
    }

    [Fact]
    public async Task StepFour_AThresholdOutOfRange_DoesNotBlockARuleThatDoesNotUseIt()
    {
        var cut = RenderHost();
        await GoToStepFourAsync(cut);
        await TypeAsync(cut, "premises-shelter-where", "Basement");
        await TypeAsync(cut, "premises-shelter-minutes", "5");
        await TypeAsync(cut, "premises-shelter-transfer", "999");
        await cut.InvokeAsync(() => cut.FindAll(".premises-rule")[1].Click());

        await PressAsync(cut, 1);

        Assert.Equal("Rental terms", cut.Find("h1").TextContent);
    }

    [Fact]
    public async Task StepFour_KeepsTheShelterAndTheRule_WhenYouLeaveAndReturn()
    {
        var cut = RenderHost();
        await GoToStepFourAsync(cut);
        await TypeAsync(cut, "premises-shelter-where", "Basement");
        await TypeAsync(cut, "premises-shelter-minutes", "3");
        await cut.InvokeAsync(() => cut.FindAll(".premises-rule")[2].Click());

        await PressAsync(cut, 1);
        await PressAsync(cut, 0);

        Assert.Equal("Basement", cut.Find("input[name=premises-shelter-where]").GetAttribute("value"));
        Assert.Equal("3", cut.Find("input[name=premises-shelter-minutes]").GetAttribute("value"));
        Assert.Equal("true", cut.FindAll(".premises-rule")[2].GetAttribute("aria-checked"));
    }

    // ── slice 5b-4 (#8160): the confirmation and the free cancellation (a space's step; a hall's are the studio row's, #8392) ──

    [Fact]
    public async Task StepFive_OpensWithManualConfirmation_TwentyFourFreeHours_AndNobodyNamed()
    {
        var cut = await NewSpaceStepFiveAsync();

        Assert.Equal("seg-item seg-on", cut.FindAll(".premises-confirm .seg-item")[1].GetAttribute("class")?.Replace("  ", " ").Trim());
        Assert.Equal("24", cut.Find("input[name=premises-free-cancel]").GetAttribute("value"));
        Assert.Contains("by arrangement", cut.Find(".op-sheet-value").TextContent);
        Assert.NotNull(cut.Find(".op-sheet-trigger--multi").GetAttribute("disabled"));   // nobody to pick: inert, never an invented list
    }

    [Fact]
    public async Task StepFive_Confirmation_IsChosenAndHeld_AndTheBoardDrawsNoExplanation()
    {
        var cut = await NewSpaceStepFiveAsync();
        Assert.Empty(cut.FindAll(".premises-confirm + .premises-step-hint"));   // NewSpace5 draws the segment alone

        await cut.InvokeAsync(() => cut.FindAll(".premises-confirm .seg-item")[0].Click());
        await PressAsync(cut, 0);
        await PressAsync(cut, 1);

        Assert.Equal("seg-item seg-on", cut.FindAll(".premises-confirm .seg-item")[0].GetAttribute("class")?.Replace("  ", " ").Trim());
    }

    [Theory]
    [InlineData("0", false)]
    [InlineData("24", false)]
    [InlineData("720", false)]
    [InlineData("721", true)]
    [InlineData("-1", true)]
    [InlineData("2.5", true)]
    public async Task StepFive_FreeCancel_ZeroToSevenTwenty_AnythingElseSaysSo(string typed, bool expectedError)
    {
        var cut = await NewSpaceStepFiveAsync();

        await cut.InvokeAsync(() => cut.Find("input[name=premises-free-cancel]").Input(typed));

        Assert.Equal(expectedError, cut.Markup.Contains("From 0 to 720 hours."));
    }

    // ── #8392 layer 8/8 (board NewSpaceQuota): the hall's step 5 keeps the prices; the rules are the studio row's ──

    private static FlowOS.Modules.Leasing.Application.Queries.RentalTermsDto StudioRules(string confirmation = "Manual", int minimum = 60, int eveningFromHour = 19) =>
        new(null, true, 30_000, 40_000, new TimeOnly(eveningFromHour, 0), 23 * 60, false, confirmation, 24, [], [], false, minimum, true);

    [Fact]
    public async Task HallStepFive_CarriesNoRules_OnlyThePricesAndTheWayToTheRules()
    {
        _rentals.StudioRow = StudioRules();
        var cut = RenderHallHost();
        await GoToHallStepFiveAsync(cut);

        Assert.Empty(cut.FindAll(".phk"));
        Assert.Empty(cut.FindAll(".premises-confirm"));
        Assert.Empty(cut.FindAll("input[name=premises-free-cancel]"));
        Assert.Empty(cut.FindAll(".op-sheet-trigger--multi"));
        Assert.NotEmpty(cut.FindAll("input[name=premises-hour-price]"));
        Assert.NotEmpty(cut.FindAll("input[name=premises-evening-price]"));
        Assert.Contains("manual · from 1 h", cut.Find("button[name=premises-rules]").TextContent);
        Assert.DoesNotContain("Space → Rental rules", cut.Markup);
    }

    [Fact]
    public async Task HallStepFive_NamesTheStudiosEvening_NotTheDefaultOne()
    {
        _rentals.StudioRow = StudioRules(eveningFromHour: 19);
        var cut = RenderHallHost();
        await GoToHallStepFiveAsync(cut);

        Assert.Contains("19–23", cut.Markup);
        Assert.DoesNotContain("18–22", cut.Markup);
    }

    [Fact]
    public async Task HallStepFive_WithNoStudioRow_HasNoRulesRow_AndTheDefaultEvening()
    {
        var cut = RenderHallHost();
        await GoToHallStepFiveAsync(cut);

        Assert.Empty(cut.FindAll("button[name=premises-rules]"));
        Assert.Contains("18–22", cut.Markup);
    }

    [Fact]
    public async Task HallStepFive_TheRulesRow_LeavesForTheSheet_AndTheTypedValuesComeBack()
    {
        _rentals.StudioRow = StudioRules();
        var cut = RenderHallHost();
        await GoToHallStepFiveAsync(cut);
        await cut.InvokeAsync(() => cut.Find("input[name=premises-hour-price]").Input("350"));

        await cut.InvokeAsync(() => cut.Find("button[name=premises-rules]").Click());

        Assert.EndsWith("/practitioner/venues?rules=1", Services.GetRequiredService<NavigationManager>().Uri);
        Assert.NotNull(Session.HallDraft);
        Assert.Equal("350", Session.HallDraft!.HourPrice);
        Assert.Equal("Hall A", Session.HallDraft.Name);

        var again = RenderHallHost();
        Assert.Equal("350", again.Find("input[name=premises-hour-price]").GetAttribute("value"));
    }

    // ── slice 5b-5 (#8274, DEC-376): «Створити» of the hall mode ──

    private static readonly FlowOS.Web.Practitioner.PremisesHallResult MadeHall = new(FlowOS.Web.Practitioner.PremisesHallOutcome.Created, Guid.NewGuid(), null);

    private async Task<IRenderedComponent<CascadingValue<Task<AuthenticationState>>>> HallStepFiveWithPriceAsync(string price = "300", string? returnUrl = null)
    {
        var cut = RenderHallHost(returnUrl);
        await GoToHallStepFiveAsync(cut);
        await cut.InvokeAsync(() => cut.Find("input[name=premises-hour-price]").Input(price));
        return cut;
    }

    [Fact]
    public async Task StepFive_TheDock_IsBackAndCreate_WithNoDraft()
    {
        var cut = await HallStepFiveWithPriceAsync();

        Assert.Equal(["Back", "Create"], KeyLabels());
        Assert.All(Dock.Current!.Keys!, k => Assert.True(k.Enabled));
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("abc")]
    public async Task StepFive_Create_IsNotOfferedForAnHourPriceTheDomainWouldSendBack(string price)
    {
        var cut = await HallStepFiveWithPriceAsync(price);

        Assert.False(Dock.Current!.Keys![1].Enabled);
        await PressAsync(cut, 1);
        await _hallCreator.DidNotReceiveWithAnyArgs().CreateAsync(default, default!, default, default, default!, default);
    }

    [Fact]
    public async Task StepFive_Create_SendsTheHallAndItsTermsInKopecks_AndLeavesForTheVenues()
    {
        _hallCreator.CreateAsync(default, default!, default, default, default!, default).ReturnsForAnyArgs(MadeHall);
        var cut = await HallStepFiveWithPriceAsync("300");
        await cut.InvokeAsync(() => cut.Find("input[name=premises-evening-price]").Input("400"));

        await PressAsync(cut, 1);

        var call = _hallCreator.ReceivedCalls().Single();
        var args = call.GetArguments();
        Assert.Equal(_tenant, args[0]);
        Assert.Equal("Hall A", args[1]);
        Assert.Equal(12, args[2]);
        var terms = Assert.IsType<FlowOS.Modules.Leasing.Application.Commands.RentalTermsForm>(args[4]);
        Assert.Equal((30_000L, 40_000L, true, "Manual", 24), (terms.HourPriceKopecks, terms.EveningPriceKopecks, terms.IsRentable, terms.Confirmation, terms.FreeCancelHours));
        Assert.Null(terms.HallId);
        Assert.EndsWith("/practitioner/venues", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public async Task StepFive_ARefusal_CreatesNothingAndStaysOnTheStep()
    {
        _hallCreator.CreateAsync(default, default!, default, default, default!, default).ReturnsForAnyArgs(
            new FlowOS.Web.Practitioner.PremisesHallResult(FlowOS.Web.Practitioner.PremisesHallOutcome.Refused, null, "rental_terms.price_negative"));
        var cut = await HallStepFiveWithPriceAsync();

        await PressAsync(cut, 1);

        Assert.DoesNotContain("/practitioner/venues", Services.GetRequiredService<NavigationManager>().Uri);
        Assert.NotEmpty(cut.FindAll("input[name=premises-hour-price]"));
        Assert.True(Dock.Current!.Keys![1].Enabled);
    }

    // Review finding: a quota taken since step 5 was read must turn the dock into «Без оренди» / «Активувати Pro», not refuse the same way forever.
    [Fact]
    public async Task StepFive_ARefusalForTheQuota_ReadsItAgain_AndTheDockTurnsOverTheLimit()
    {
        _rentals.Quota = new(1, 0);
        _hallCreator.CreateAsync(default, default!, default, default, default!, default).ReturnsForAnyArgs(
            new FlowOS.Web.Practitioner.PremisesHallResult(FlowOS.Web.Practitioner.PremisesHallOutcome.Refused, null, "platform.quota_exceeded.rentable_halls"));
        var cut = await HallStepFiveWithPriceAsync();
        Assert.Equal(["Back", "Create"], KeyLabels());

        _rentals.Quota = new(1, 1);
        await PressAsync(cut, 1);

        Assert.Equal(["Back", "No rent", "Activate Pro"], KeyLabels());
        Assert.Empty(cut.FindAll(".premises-create-error"));
    }

    // Review finding: «Без оренди» must never do nothing silently because of what was typed for a rent that is not being turned on.
    [Fact]
    public async Task OverTheLimit_NoRent_WorksWithABadEveningPrice()
    {
        _rentals.Quota = new(1, 1);
        _hallCreator.CreateAsync(default, default!, default, default, default!, default).ReturnsForAnyArgs(MadeHall);
        var cut = await HallStepFiveWithPriceAsync();
        await cut.InvokeAsync(() => cut.Find("input[name=premises-evening-price]").Input("abc"));

        await PressAsync(cut, 1);

        await _hallCreator.ReceivedWithAnyArgs(1).CreateAsync(default, default!, default, default, default!, default);
    }

    // #10828 layer 6h (owner 2026-11-19) — a form that sent the person here to add a hall (the create-class page's space gate, #2763) gets them back: the flat form that kept the return is gone.
    private const string FormReturn = "/practitioner/events/new";

    [Fact]
    public async Task Hall_Cancel_LeavesForTheFormThatSentThePerson()
    {
        var cut = RenderHallHost(FormReturn);

        await PressAsync(cut, 0);

        Assert.EndsWith(FormReturn, Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public async Task Hall_Create_LeavesForTheFormThatSentThePerson()
    {
        _hallCreator.CreateAsync(default, default!, default, default, default!, default).ReturnsForAnyArgs(MadeHall);
        var cut = await HallStepFiveWithPriceAsync("300", FormReturn);

        await PressAsync(cut, 1);

        await _hallCreator.ReceivedWithAnyArgs(1).CreateAsync(default, default!, default, default, default!, default);
        Assert.EndsWith(FormReturn, Services.GetRequiredService<NavigationManager>().Uri);
    }

    // A `returnUrl` is a query value anyone can write: only an address of this app is followed.
    [Theory]
    [InlineData("https://evil.example/x")]
    [InlineData("//evil.example/x")]
    [InlineData("/\\evil.example")]
    [InlineData("practitioner/events/new")]
    [InlineData("/\t/evil.example")]
    [InlineData("/\n/evil.example")]
    [InlineData("/a\\evil.example")]
    public async Task Hall_Cancel_IgnoresAReturnUrlThatIsNotAnAddressOfThisApp(string returnUrl)
    {
        var cut = RenderHallHost(returnUrl);

        await PressAsync(cut, 0);

        Assert.EndsWith("/practitioner/venues", Services.GetRequiredService<NavigationManager>().Uri);
    }

    // The detour to the tariff or to the rules leaves the page; the return address rides in the draft and comes back with it.
    [Fact]
    public async Task Hall_TheReturnUrl_SurvivesTheDetourInTheDraft()
    {
        _rentals.Quota = new(1, 1);
        var cut = await HallStepFiveWithPriceAsync("350", FormReturn);
        await PressAsync(cut, 2);
        Assert.Equal(FormReturn, Session.HallDraft!.ReturnUrl);

        var again = RenderHallHost();
        await PressAsync(again, 0); // the restored draft opens on step five: «Back» to step one, where the left key is «Cancel»
        await PressAsync(again, 0);

        Assert.EndsWith(FormReturn, Services.GetRequiredService<NavigationManager>().Uri);
    }

    // A draft belongs to the studio it was typed for.
    [Fact]
    public async Task AHallDraft_OfAnotherStudio_IsNotRestored()
    {
        _rentals.Quota = new(1, 1);
        var cut = await HallStepFiveWithPriceAsync("350");
        await PressAsync(cut, 2);
        Session.HallDraft = Session.HallDraft! with { Tenant = TenantId.New() };
        _rentals.Quota = new(1, 0);

        var again = RenderHallHost();

        Assert.Equal("step", again.FindAll(".wiz-seg")[0].GetAttribute("aria-current"));
        Assert.Null(Session.HallDraft);
    }

    [Fact]
    public async Task StepFive_AHallThatWasMade_IsNotMadeTwice()
    {
        _hallCreator.CreateAsync(default, default!, default, default, default!, default).ReturnsForAnyArgs(
            new FlowOS.Web.Practitioner.PremisesHallResult(FlowOS.Web.Practitioner.PremisesHallOutcome.CreatedWithoutRent, Guid.NewGuid(), "platform.quota_exceeded.rentable_halls"));
        var cut = await HallStepFiveWithPriceAsync();

        await PressAsync(cut, 1);
        await PressAsync(cut, 1);

        await _hallCreator.ReceivedWithAnyArgs(1).CreateAsync(default, default!, default, default, default!, default);
    }

    private FlowOS.Web.Practitioner.PremisesWizardSession Session => Services.GetRequiredService<FlowOS.Web.Practitioner.PremisesWizardSession>();

    // Board NewSpaceError: nothing was saved — the message sits under the rows and the key reads «Спробувати ще».
    [Fact]
    public async Task StepFive_ARefusal_ShowsTheErrorAndTheRetryKey()
    {
        _hallCreator.CreateAsync(default, default!, default, default, default!, default).ReturnsForAnyArgs(
            new FlowOS.Web.Practitioner.PremisesHallResult(FlowOS.Web.Practitioner.PremisesHallOutcome.Refused, null, "rental_terms.price_negative"));
        var cut = await HallStepFiveWithPriceAsync();
        Assert.Empty(cut.FindAll(".premises-create-error"));

        await PressAsync(cut, 1);

        var alert = cut.Find(".premises-create-error");
        Assert.Equal("alert", alert.GetAttribute("role"));
        Assert.Contains("Could not create the hall. Nothing was saved", alert.TextContent);
        Assert.Equal(["Back", "Try again"], KeyLabels());
    }

    [Fact]
    public async Task StepFive_AnUnexpectedFailure_IsTheSameErrorNotACrash()
    {
        _hallCreator.CreateAsync(default, default!, default, default, default!, default).ReturnsForAnyArgs<Task<FlowOS.Web.Practitioner.PremisesHallResult>>(_ => throw new TimeoutException("slow"));
        var cut = await HallStepFiveWithPriceAsync();

        await PressAsync(cut, 1);

        Assert.NotEmpty(cut.FindAll(".premises-create-error"));
        Assert.Equal(["Back", "Try again"], KeyLabels());
    }

    [Fact]
    public async Task StepFive_TryingAgain_ClearsTheErrorWhenItWorks()
    {
        _hallCreator.CreateAsync(default, default!, default, default, default!, default).ReturnsForAnyArgs(
            new FlowOS.Web.Practitioner.PremisesHallResult(FlowOS.Web.Practitioner.PremisesHallOutcome.Refused, null, "x"),
            MadeHall);
        var cut = await HallStepFiveWithPriceAsync();

        await PressAsync(cut, 1);
        await PressAsync(cut, 1);

        Assert.Empty(cut.FindAll(".premises-create-error"));
        Assert.EndsWith("/practitioner/venues", Services.GetRequiredService<NavigationManager>().Uri);
    }

    // Board NewSpaceNoRent: the venues list is told once.
    [Fact]
    public async Task StepFive_AHallWithoutRent_LeavesTheNoticeForTheVenuesList()
    {
        var hall = Guid.NewGuid();
        _hallCreator.CreateAsync(default, default!, default, default, default!, default).ReturnsForAnyArgs(
            new FlowOS.Web.Practitioner.PremisesHallResult(FlowOS.Web.Practitioner.PremisesHallOutcome.CreatedWithoutRent, hall, "platform.quota_exceeded.rentable_halls"));
        var cut = await HallStepFiveWithPriceAsync();

        await PressAsync(cut, 1);

        Assert.Equal(new FlowOS.Web.Practitioner.PremisesHallWithoutRent(hall, "platform.quota_exceeded.rentable_halls"), Session.HallWithoutRent);
        Assert.EndsWith("/practitioner/venues", Services.GetRequiredService<NavigationManager>().Uri);
    }

    // Owner 2026-10-22: «Активувати Pro» → the tariff → back: the fields are where they were, on step 5.
    [Fact]
    public async Task OverTheLimit_ActivatePro_KeepsWhatWasTyped_AndTheWizardOpensAgainOnStepFive()
    {
        _rentals.Quota = new(1, 1);
        var cut = await HallStepFiveWithPriceAsync("350");
        await cut.InvokeAsync(() => cut.Find("input[name=premises-evening-price]").Input("450"));
        await PressAsync(cut, 2);
        Assert.NotNull(Session.HallDraft);

        _rentals.Quota = new(1, 0);
        var again = RenderHallHost();

        again.WaitForAssertion(() =>
        {
            Assert.Equal("350", again.Find("input[name=premises-hour-price]").GetAttribute("value"));
            Assert.Equal("450", again.Find("input[name=premises-evening-price]").GetAttribute("value"));
            Assert.Equal("step", again.FindAll(".wiz-seg")[1].GetAttribute("aria-current"));
        });
        Assert.Equal(["Back", "Create"], KeyLabels());
        Assert.Null(Session.HallDraft);
    }

    [Fact]
    public async Task AHallStepOpenedAfterActivatePro_KeepsTheNameAndTheCapacity()
    {
        _rentals.Quota = new(1, 1);
        var cut = await HallStepFiveWithPriceAsync();
        await PressAsync(cut, 2);
        _rentals.Quota = new(1, 0);
        var again = RenderHallHost();

        await PressAsync(again, 0);

        Assert.Equal("Hall A", again.Find("input[name=premises-hall-name]").GetAttribute("value"));
        Assert.Equal("12", again.Find("input[name=premises-hall-capacity]").GetAttribute("value"));
    }

    // NewSpaceQuota: the note names the hall that is for rent now and the one being created, from the data.
    [Fact]
    public async Task OverTheLimit_TheNote_NamesTheRentedHallAndTheNewOne()
    {
        var rented = Guid.NewGuid();
        _rentals.Quota = new(1, 1);
        _rentals.RentableHalls = [rented];
        _halls.GetHallsAsync(_tenant.Value, Arg.Any<CancellationToken>()).Returns([new FlowOS.Web.Practitioner.HallView(rented, "Світло", 12, null, null)]);
        var cut = await HallStepFiveWithPriceAsync();

        var note = cut.Find(".premises-rent-over").TextContent;

        Assert.Equal("Without Pro one hall can be rented out — right now it is «Світло». Activate Pro or create «Hall A» without rent: your own timetable works anyway.", note);
    }

    [Fact]
    public async Task OverTheLimit_TheNote_FallsBackToTheGeneralTextWhenTheNameCannotBeRead()
    {
        _rentals.Quota = new(1, 1);
        _rentals.RentableHalls = [Guid.NewGuid()];
        _halls.GetHallsAsync(_tenant.Value, Arg.Any<CancellationToken>()).Returns(Task.FromException<IReadOnlyList<FlowOS.Web.Practitioner.HallView>>(new TimeoutException()));
        var cut = await HallStepFiveWithPriceAsync();

        Assert.DoesNotContain("«Hall A»", cut.Find(".premises-rent-over").TextContent);
    }

    [Fact]
    public async Task OverTheLimit_TheDock_IsNoRentAndActivatePro_InPlaceOfCreate()
    {
        _rentals.Quota = new(1, 1);
        var cut = await HallStepFiveWithPriceAsync();

        Assert.Equal(["Back", "No rent", "Activate Pro"], KeyLabels());
    }

    [Fact]
    public async Task OverTheLimit_NoRent_MakesTheHallWithATermsRowThatIsNotForRent()
    {
        _rentals.Quota = new(1, 1);
        _hallCreator.CreateAsync(default, default!, default, default, default!, default).ReturnsForAnyArgs(MadeHall);
        var cut = await HallStepFiveWithPriceAsync();

        await PressAsync(cut, 1);

        var terms = Assert.IsType<FlowOS.Modules.Leasing.Application.Commands.RentalTermsForm>(_hallCreator.ReceivedCalls().Single().GetArguments()[4]);
        Assert.False(terms.IsRentable);
        Assert.EndsWith("/practitioner/venues", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public async Task OverTheLimit_NoRent_NeedsNoPrices()
    {
        _rentals.Quota = new(1, 1);
        _hallCreator.CreateAsync(default, default!, default, default, default!, default).ReturnsForAnyArgs(MadeHall);
        var cut = RenderHallHost();
        await GoToHallStepFiveAsync(cut);

        await PressAsync(cut, 1);

        var terms = Assert.IsType<FlowOS.Modules.Leasing.Application.Commands.RentalTermsForm>(_hallCreator.ReceivedCalls().Single().GetArguments()[4]);
        Assert.False(terms.IsRentable);
        Assert.Equal(0, terms.HourPriceKopecks);
    }

    [Fact]
    public async Task OverTheLimit_ActivatePro_GoesToTheTariff_AndMakesNothing()
    {
        _rentals.Quota = new(1, 1);
        var cut = await HallStepFiveWithPriceAsync();

        await PressAsync(cut, 2);

        await _hallCreator.DidNotReceiveWithAnyArgs().CreateAsync(default, default!, default, default, default!, default);
        Assert.EndsWith("/settings", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public async Task AtTheLimitExactly_TheDock_IsStillCreate()
    {
        _rentals.Quota = new(2, 1);
        var cut = await HallStepFiveWithPriceAsync();

        Assert.Equal(["Back", "Create"], KeyLabels());
    }

    internal sealed class FakeRentalTermsClient : FlowOS.Web.Leasing.IRentalTermsClient
    {
        public FlowOS.Modules.Leasing.Application.Queries.RentableHallQuotaDto Quota { get; set; } = new(1, 0);
        public bool QuotaFails { get; set; }
        public Exception? QuotaFailsWith { get; set; }
        public List<TenantId> QuotaAskedBy { get; } = [];
        public FlowOS.Modules.Leasing.Application.Queries.RentableHallQuotaDto NewSpaceQuota { get; set; } = new(1, 0);
        public bool NewSpaceQuotaFails { get; set; }

        public FlowOS.Modules.Leasing.Application.Queries.RentalTermsDto? StudioRow { get; set; }

        public Task<FlowOS.Modules.Leasing.Application.Queries.RentalTermsDto?> GetAsync(TenantId landlordTenantId, Guid? hallId, CancellationToken cancellationToken) =>
            Task.FromResult(hallId is null ? StudioRow : null);

        public Task<FlowOS.Modules.Leasing.Application.Queries.RentableHallQuotaDto> GetQuotaAsync(TenantId landlordTenantId, CancellationToken cancellationToken)
        {
            QuotaAskedBy.Add(landlordTenantId);
            if (QuotaFailsWith is not null)
                throw QuotaFailsWith;

            return QuotaFails ? throw new InvalidOperationException("quota.unreadable") : Task.FromResult(Quota);
        }

        public Task<FlowOS.Modules.Leasing.Application.Queries.RentableHallQuotaDto> GetNewSpaceQuotaAsync(CancellationToken cancellationToken) =>
            NewSpaceQuotaFails ? throw new InvalidOperationException("quota.unreadable") : Task.FromResult(NewSpaceQuota);

        public Task<FlowOS.Modules.Leasing.Application.Queries.RentalTermsDto> SaveAsync(TenantId landlordTenantId, FlowOS.Modules.Leasing.Application.Commands.RentalTermsForm input, CancellationToken cancellationToken) =>
            throw new NotSupportedException("«Створити» is slice 5b-5");

        public IReadOnlyList<Guid> RentableHalls { get; set; } = [];

        public Task<IReadOnlyList<Guid>> GetRentableHallIdsAsync(TenantId landlordTenantId, CancellationToken cancellationToken) => Task.FromResult(RentableHalls);

        public Task CheckForNewHallAsync(TenantId landlordTenantId, FlowOS.Modules.Leasing.Application.Commands.RentalTermsForm input, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    internal sealed class FakePremisesClient : IPremisesClient
    {
        public FlowOS.Modules.Platform.Application.Tenants.PremisesProfileDto Profile { get; set; } = new(FlowOS.Modules.Platform.Domain.Tenants.PremisesKind.Classroom, FlowOS.Modules.Platform.Domain.Tenants.OperatingMode.Both);
        public bool ProfileMissing { get; set; }

        public Task<FlowOS.Modules.Platform.Application.Tenants.PremisesProfileDto> GetProfileAsync(TenantId tenantId, CancellationToken cancellationToken)
        {
            AskedBy.Add(tenantId);
            return ProfileMissing ? throw new InvalidOperationException("tenant.not_found") : Task.FromResult(Profile);
        }

        public bool Fail { get; set; }
        public HashSet<string> Taken { get; } = [];
        public List<string> Asked { get; } = [];
        public List<TenantId> AskedBy { get; } = [];

        public Task<bool> IsSlugAvailableAsync(TenantId tenantId, string slug, CancellationToken cancellationToken)
        {
            if (Fail)
                throw new InvalidOperationException("db is down");

            Asked.Add(slug);
            AskedBy.Add(tenantId);
            return Task.FromResult(!Taken.Contains(slug));
        }
    }

    // ── #10444 (D19-S3; boards AmenEditUnderName, AmenEditUnderNameSheet): step 3 «Під назвою на сторінці» ──

    private static string[] UnderNameRows(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        cut.FindAll(".premises-queue-row").Where(r => r.QuerySelector(".premises-undername-limit") is not null)
            .Select(r => r.QuerySelector(".premises-queue-label")!.TextContent + " | " + (r.QuerySelector(".premises-queue-hint")?.TextContent ?? string.Empty)).ToArray();

    [Fact]
    public async Task StepThree_UnderName_IsHiddenUntilARowIsMarked_AndShowsOnceOneIs()
    {
        var cut = RenderHost();
        await GoToStepThreeAsync(cut);

        Assert.Empty(UnderNameRows(cut));

        await cut.InvokeAsync(() => cut.FindAll(".premises-cond-pill")[2].Click());

        Assert.Equal(["Under the name on the page | "], UnderNameRows(cut));
    }

    [Fact]
    public async Task StepThree_UnderName_TheSheetTakesTwo_NumbersThemInOrder_AndMutesTheRestWithTheReason()
    {
        var cut = RenderHost();
        await GoToStepThreeAsync(cut);
        foreach (var pill in new[] { 2, 3, 4 })
            await cut.InvokeAsync(() => cut.FindAll(".premises-cond-pill")[pill].Click());

        await cut.InvokeAsync(() => cut.FindAll(".premises-queue-row").Single(r => r.QuerySelector(".premises-undername-limit") is not null).Click());
        var options = () => cut.FindAll(".pun-row").Skip(1).ToList();
        Assert.Equal(3, options().Count);

        await cut.InvokeAsync(() => options()[2].Click());
        await cut.InvokeAsync(() => options()[0].Click());
        Assert.Equal("1", options()[2].QuerySelector(".pun-mark")!.TextContent);
        Assert.Equal("2", options()[0].QuerySelector(".pun-mark")!.TextContent);

        var third = options()[1];
        Assert.Equal("true", third.GetAttribute("aria-disabled"));
        Assert.Contains("two are already chosen", third.TextContent);
        await cut.InvokeAsync(() => third.Click());
        Assert.Equal("false", options()[1].GetAttribute("aria-selected"));

        await cut.InvokeAsync(() => options()[2].Click());
        Assert.Null(options()[1].GetAttribute("aria-disabled"));
    }

    [Fact]
    public async Task StepThree_UnderName_NothingToShowClearsTheChoice_AndTheRowReadsAsTheChosenRows()
    {
        var cut = RenderHost();
        await GoToStepThreeAsync(cut);
        await cut.InvokeAsync(() => cut.FindAll(".premises-cond-pill")[2].Click());
        var row = () => cut.FindAll(".premises-queue-row").Single(r => r.QuerySelector(".premises-undername-limit") is not null);

        await cut.InvokeAsync(() => row().Click());
        await cut.InvokeAsync(() => cut.FindAll(".pun-row")[1].Click());
        Assert.NotEqual(string.Empty, row().QuerySelector(".premises-queue-hint")?.TextContent ?? string.Empty);

        await cut.InvokeAsync(() => cut.FindAll(".pun-row")[0].Click());
        Assert.Null(row().QuerySelector(".premises-queue-hint"));
    }

    private async Task<FlowOS.Web.Practitioner.PremisesSpaceRequest> CreateWithUnderNameAsync(bool unmarkAfterChoosing)
    {
        _spaceCreator.CreateAsync(default, default!, default).ReturnsForAnyArgs(
            new FlowOS.Web.Practitioner.PremisesSpaceResult(FlowOS.Web.Practitioner.PremisesSpaceOutcome.Created, null, Guid.NewGuid()));
        var cut = await StepThreeOfANewSpaceInAsync("Київ");
        await cut.InvokeAsync(() => cut.FindAll(".premises-cond-pill")[2].Click());
        await cut.InvokeAsync(() => cut.FindAll(".premises-queue-row").Single(r => r.QuerySelector(".premises-undername-limit") is not null).Click());
        await cut.InvokeAsync(() => cut.FindAll(".pun-row")[1].Click());
        if (unmarkAfterChoosing)
        {
            await cut.InvokeAsync(() => cut.FindAll(".pun-row")[0].Click());
            await cut.InvokeAsync(() => cut.FindAll(".pun-row")[1].Click());
            await cut.InvokeAsync(() => cut.Find(".premises-cond-pill--on").Click());
        }

        await PressAsync(cut, 1);
        await PressAsync(cut, 1);
        await cut.InvokeAsync(() => cut.Find("input[name=premises-hour-price]").Input("300"));
        await PressAsync(cut, 1);

        var call = Assert.Single(_spaceCreator.ReceivedCalls());
        return Assert.IsType<FlowOS.Web.Practitioner.PremisesSpaceRequest>(call.GetArguments()[1]);
    }

    [Fact]
    public async Task NewSpace_Create_CarriesTheLineUnderTheName_TheKeysOfTheRowsChosen()
    {
        var request = await CreateWithUnderNameAsync(unmarkAfterChoosing: false);

        var key = Assert.Single(request.UnderNameKeys!);
        Assert.Contains(request.Amenities, a => a.Key == key);
    }

    [Fact]
    public async Task NewSpace_Create_DropsAKeyWhoseRowWasUnmarkedAfterChoosingIt()
    {
        var request = await CreateWithUnderNameAsync(unmarkAfterChoosing: true);

        Assert.Empty(request.UnderNameKeys ?? []);
        Assert.Empty(request.Amenities);
    }
}
