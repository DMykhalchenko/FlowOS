// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #7074 — VenuesPage read ?edit= once at mount, swallowed a failed load as an empty list, and left ?edit= in the URL
// after the sheet closed; #7112 added the dirty-form guard and the sequenced load. Each case below was red before the fix.
public sealed class VenuesPageTests : FlowOSTestContext
{
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly IHostCalendarClient _client = Substitute.For<IHostCalendarClient>();
    private readonly RecordingLoggerProvider _log = new();
    private readonly PremisesWizardHostTests.FakeRentalTermsClient _rentals = new();
    private readonly FakeHallRentClient _rent = new();

    public VenuesPageTests()
    {
        Services.AddSingleton(_client);
        Services.AddSingleton<ILoggerProvider>(_log);
        Services.AddScoped<FlowOS.Web.Practitioner.PremisesWizardSession>();
        Services.AddSingleton<FlowOS.Web.Leasing.IRentalTermsClient>(_rentals);
        Services.AddSingleton<FlowOS.Web.Leasing.IHallRentClient>(_rent);
    }

    private static HallView Hall(string name) => new(Guid.NewGuid(), name, 20, null, null);

    private IRenderedComponent<VenuesPage> RenderPage(bool withTenant = true)
    {
        var claims = new List<Claim> { new(ClaimTypes.Name, "Host") };
        if (withTenant) claims.Add(new Claim(FlowClaimTypes.TenantIdSnakeCase, _tenant.ToString()));
        var authState = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(claims, "test"))));

        return Render<VenuesPage>(p => p.AddCascadingValue(authState));
    }

    // #10622 (D52-N17), boards Venues / DeskVenues: the page came out of Settings, so its way back raises «Меню», not Settings.
    [Fact]
    public void TheWayBack_RaisesTheMenu_NotSettings()
    {
        _client.GetHallsAsync(_tenant, Arg.Any<CancellationToken>()).Returns([Hall("Annex")]);

        var back = RenderPage().Find("[data-testid=menu-back]");

        Assert.EndsWith("?menu=1", back.GetAttribute("href"));
        Assert.DoesNotContain("settings", back.GetAttribute("href"));
    }

    // #8849 / D52-C8 (boards VenuesCreated, DeskVenuesCreated) — the hall form returns here naming the hall it made: that card is drawn highlighted, and one toast offers it.
    [Fact]
    public void AHallJustCreated_IsHighlighted_AndOfferedByOneToastThatOpensItsEdit()
    {
        var made = Hall("Studio");
        _client.GetHallsAsync(_tenant, Arg.Any<CancellationToken>()).Returns([Hall("Annex"), made]);
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(nav.GetUriWithQueryParameter("created", made.Id));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ven-card--created")));
        Assert.Contains("Studio", cut.Find(".ven-card--created").TextContent);
        var notices = Services.GetRequiredService<ShellNotices>();
        Assert.NotNull(notices.Toast);
        Assert.NotNull(notices.Toast!.ActionLabel);

        cut.InvokeAsync(() => notices.Toast!.Undo!());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ven-card--active")));
    }

    [Fact]
    public void NoCreatedHall_MeansNoHighlight_AndNoToast()
    {
        _client.GetHallsAsync(_tenant, Arg.Any<CancellationToken>()).Returns([Hall("Annex")]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ven-card")));
        Assert.Empty(cut.FindAll(".ven-card--created"));
        Assert.Null(Services.GetRequiredService<ShellNotices>().Toast);
    }

    // Board NewSpaceNoRent (#8274): the wizard made a hall and its terms were not saved — the list says so once.
    [Fact]
    public void AHallMadeWithoutRent_IsSaidOnce_WithTheReasonAndThePathToPro()
    {
        _client.GetHallsAsync(_tenant, Arg.Any<CancellationToken>()).Returns([Hall("Annex")]);
        Services.GetRequiredService<FlowOS.Web.Practitioner.PremisesWizardSession>().HallWithoutRent =
            new FlowOS.Web.Practitioner.PremisesHallWithoutRent(Guid.NewGuid(), "platform.quota_exceeded.rentable_halls");

        var cut = RenderPage();

        var banner = cut.Find(".ven-norent");
        Assert.Equal("status", banner.GetAttribute("role"));
        Assert.Contains("Hall created.", banner.TextContent);
        Assert.Contains("without Pro one hall can be rented out", banner.TextContent);
        Assert.Single(cut.FindAll(".ven-norent-pro"));

        Assert.Empty(RenderPage().FindAll(".ven-norent"));
    }

    // #8287 — the board's second action, «Правила оренди ›», opens the sheet; with no row of rules it is not drawn at all.
    [Fact]
    public void TheNoRentBanner_LeadsToTheRules_WhenTheStudioHasARowOfThem_AndNowhereWhenItHasNone()
    {
        _client.GetHallsAsync(_tenant, Arg.Any<CancellationToken>()).Returns([Hall("Annex")]);
        var wizard = Services.GetRequiredService<FlowOS.Web.Practitioner.PremisesWizardSession>();
        wizard.HallWithoutRent = new FlowOS.Web.Practitioner.PremisesHallWithoutRent(Guid.NewGuid(), "platform.quota_exceeded.rentable_halls");

        var without = RenderPage();
        Assert.Single(without.FindAll(".ven-norent-pro"));   // the banner is there: the absence below is the link, not the banner
        Assert.Empty(without.FindAll(".ven-norent-rules"));

        _rentals.StudioRow = new FlowOS.Modules.Leasing.Application.Queries.RentalTermsDto(
            null, true, 30_000, 40_000, new TimeOnly(18, 0), 22 * 60, false, "Manual", 24, [], [], false, 60, true);
        wizard.HallWithoutRent = new FlowOS.Web.Practitioner.PremisesHallWithoutRent(Guid.NewGuid(), "platform.quota_exceeded.rentable_halls");

        var with = RenderPage();
        with.WaitForAssertion(() => Assert.Single(with.FindAll(".ven-norent-rules")));
        Assert.Contains("Rental rules", with.Find(".ven-norent-rules").TextContent);
        Assert.Empty(with.FindAll(".hrs-sheet"));

        with.Find(".ven-norent-rules").Click();

        with.WaitForAssertion(() => Assert.NotEmpty(with.FindAll(".hrs-sheet")));
    }

    [Fact]
    public void AHallMadeWithoutRentForAnotherReason_SaysOnlyThatItWasMade()
    {
        _client.GetHallsAsync(_tenant, Arg.Any<CancellationToken>()).Returns([Hall("Annex")]);
        Services.GetRequiredService<FlowOS.Web.Practitioner.PremisesWizardSession>().HallWithoutRent =
            new FlowOS.Web.Practitioner.PremisesHallWithoutRent(Guid.NewGuid(), null);

        var cut = RenderPage();

        Assert.Contains("Hall created.", cut.Find(".ven-norent").TextContent);
        Assert.Empty(cut.FindAll(".ven-norent-pro"));
    }

    [Fact]
    public void EditParameterChangingOnAMountedPage_OpensThatHallsSheet()
    {
        var hall = Hall("Terrace");
        _client.GetHallsAsync(_tenant, Arg.Any<CancellationToken>()).Returns([Hall("Annex"), hall]);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ven-card").Count));
        Assert.Empty(cut.FindAll(".ven-sheet"));

        var nav = Services.GetRequiredService<NavigationManager>();
        cut.InvokeAsync(() => nav.NavigateTo(nav.GetUriWithQueryParameter("edit", hall.Id)));

        cut.WaitForAssertion(() => Assert.Contains("Terrace", cut.Find("input.ven-input").GetAttribute("value")));
    }

    [Fact]
    public void EditParameterChangingToAnotherHall_WhileTheFormIsDirty_KeepsTheTypedValues()
    {
        var first = Hall("Terrace");
        var second = Hall("Annex");
        _client.GetHallsAsync(_tenant, Arg.Any<CancellationToken>()).Returns([first, second]);
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(nav.GetUriWithQueryParameter("edit", first.Id));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal("Terrace", cut.Find("input.ven-input").GetAttribute("value")));
        cut.Find("input.ven-input").Input("Terrace (typed)");

        cut.InvokeAsync(() => nav.NavigateTo(nav.GetUriWithQueryParameter("edit", second.Id)));

        cut.WaitForAssertion(() => Assert.Contains($"edit={first.Id}", nav.Uri));
        Assert.Equal("Terrace (typed)", cut.Find("input.ven-input").GetAttribute("value"));
    }

    [Fact]
    public void EditParameterChangingToAnotherHall_WhileTheFormIsClean_SwitchesTheSheet()
    {
        var first = Hall("Terrace");
        var second = Hall("Annex");
        _client.GetHallsAsync(_tenant, Arg.Any<CancellationToken>()).Returns([first, second]);
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(nav.GetUriWithQueryParameter("edit", first.Id));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal("Terrace", cut.Find("input.ven-input").GetAttribute("value")));

        cut.InvokeAsync(() => nav.NavigateTo(nav.GetUriWithQueryParameter("edit", second.Id)));

        cut.WaitForAssertion(() => Assert.Equal("Annex", cut.Find("input.ven-input").GetAttribute("value")));
    }

    [Fact]
    public void OverlappingReloads_NeverDuplicateOrInterleaveTheList()
    {
        var halls = new IReadOnlyList<HallView>[] { [Hall("Annex"), Hall("Terrace")] };
        var first = new TaskCompletionSource<IReadOnlyList<HallView>>();
        var second = new TaskCompletionSource<IReadOnlyList<HallView>>();
        _client.GetHallsAsync(_tenant, Arg.Any<CancellationToken>())
            .Returns(Task.FromException<IReadOnlyList<HallView>>(new InvalidOperationException("boom")), first.Task, second.Task);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fer")));
        var reload = typeof(VenuesPage).GetMethod("ReloadAsync", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;

        cut.InvokeAsync(() => { _ = (Task)reload.Invoke(cut.Instance, null)!; _ = (Task)reload.Invoke(cut.Instance, null)!; });
        second.SetResult(halls[0]);
        first.SetResult(halls[0]);

        // Called straight through reflection there is no event dispatch to re-render the page afterwards, as a click
        // would have; Render() stands in for it.
        cut.WaitForAssertion(() =>
        {
            cut.Render();
            Assert.NotEmpty(cut.FindAll(".ven-card"));
        });
        Assert.Equal(2, cut.FindAll(".ven-card").Count);
    }

    // #13168 — a refusal is a sentence on the screen, never its code.
    [Theory]
    [InlineData("schedule.hall_not_found", "Room not found. Refresh the page.")]
    [InlineData("schedule.no_text_for_this_code", "Something went wrong. Please try again.")]
    [InlineData("schedule.slot_not_found", "Schedule slot not found.")]
    public async Task ARefusedSave_SaysASentence_NeverTheCode(string code, string said)
    {
        var hall = Hall("Terrace");
        _client.GetHallsAsync(_tenant, Arg.Any<CancellationToken>()).Returns([hall]);
        _client.UpdateHallAsync(_tenant, hall.Id, Arg.Any<string>(), Arg.Any<int>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException(code));
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(nav.GetUriWithQueryParameter("edit", hall.Id));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ven-sheet")));
        cut.Find("input.ven-input").Input("Terrace two");

        await cut.InvokeAsync(() => Private(cut, "SubmitFormAsync"));

        // Called through reflection, so Render() stands in for the event dispatch a tap would have done.
        cut.Render();
        Assert.Equal(said, cut.Find(".ven-notice").TextContent.Trim());
        Assert.DoesNotContain(code, cut.Markup);
    }

    [Fact]
    public async Task ARefusedDelete_SaysASentence_AndLogsTheCode()
    {
        var hall = Hall("Terrace");
        _client.GetHallsAsync(_tenant, Arg.Any<CancellationToken>()).Returns([hall]);
        _client.DeleteHallAsync(_tenant, hall.Id, Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("schedule.no_text_for_this_code"));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ven-card")));
        cut.Find("button[aria-label='Delete Terrace']").Click();
        var confirm = Services.GetRequiredService<ShellDockState>().Current!.Keys!.Single(k => k.Kind == DockKeyKind.Danger);

        await cut.InvokeAsync(() => confirm.OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal("Something went wrong. Please try again.", cut.Find("[role=alert]").TextContent.Trim()));
        Assert.DoesNotContain("schedule.", cut.Markup);
        Assert.Contains(_log.Records, r => r.Message.Contains("schedule.no_text_for_this_code", StringComparison.Ordinal));
    }

    private static Task Private(IRenderedComponent<VenuesPage> cut, string method) =>
        (Task)typeof(VenuesPage).GetMethod(method, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(cut.Instance, null)!;

    [Fact]
    public void ClosingTheSheet_DropsEditFromTheUrl()
    {
        var hall = Hall("Terrace");
        _client.GetHallsAsync(_tenant, Arg.Any<CancellationToken>()).Returns([hall]);
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(nav.GetUriWithQueryParameter("edit", hall.Id));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ven-sheet")));
        Assert.Contains("edit=", nav.Uri);

        cut.Find(".fsh-scrim").Click();

        Assert.Empty(cut.FindAll(".ven-sheet"));
        Assert.DoesNotContain("edit=", nav.Uri);
    }

    [Fact]
    public void LoadFailure_ShowsRetry_LogsIt_AndDoesNotPretendTheListIsEmpty()
    {
        _client.GetHallsAsync(_tenant, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("boom"));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fer")));
        Assert.Empty(cut.FindAll(".ven-empty"));
        Assert.Contains(_log.Records, r => r.Exception?.Message == "boom");
    }

    [Fact]
    public void Retry_AfterAFailure_LoadsTheHalls()
    {
        _client.GetHallsAsync(_tenant, Arg.Any<CancellationToken>())
            .Returns(Task.FromException<IReadOnlyList<HallView>>(new InvalidOperationException("boom")),
                     Task.FromResult<IReadOnlyList<HallView>>([Hall("Annex")]));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fer")));

        cut.Find(".fer-retry").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ven-card")));
        Assert.Empty(cut.FindAll(".fer"));
    }

    [Fact]
    public void UndeterminedTenant_IsAnError_NotAnEmptyList()
    {
        var cut = RenderPage(withTenant: false);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fer")));
        Assert.Empty(cut.FindAll(".ven-empty"));
        _client.DidNotReceiveWithAnyArgs().GetHallsAsync(default, default);
    }

    // Boards Venues / VenuesEmpty (#8392 2/3): the title block carries «Додати» while there are halls, as a round head key (D52-K4, #9655), not a pill; with none, the one key sits in the middle and the title block stands alone.
    [Fact]
    public void WithHalls_TheTitleBlockCarriesTheAddKey_AndEveryRowItsTwoKeys()
    {
        _client.GetHallsAsync(_tenant, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<HallView>>([Hall("Light"), Hall("Court")]));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ven-card").Count));
        Assert.Single(cut.FindAll(".ven-hero .fha-cell--create"));
        Assert.Empty(cut.FindAll(".ven-hero .ven-add"));
        Assert.Empty(cut.FindAll(".ven-empty"));
        Assert.All(cut.FindAll(".ven-card"), card => Assert.Equal(2, card.QuerySelectorAll(".ven-card-btn").Length));
    }

    [Fact]
    public void WithNoHalls_TheAddKeyIsInTheMiddle_AndNotBesideTheTitle()
    {
        _client.GetHallsAsync(_tenant, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<HallView>>([]));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ven-empty")));
        Assert.Empty(cut.FindAll(".ven-hero .ven-add"));
        Assert.Single(cut.FindAll(".ven-empty .ven-add"));
    }

    [Theory]
    [InlineData(1, "1 seat")]
    [InlineData(14, "14 seats")]
    public void ARow_SaysTheSeats_NotThePeopleUnit(int capacity, string expected)
    {
        _client.GetHallsAsync(_tenant, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<HallView>>([new HallView(Guid.NewGuid(), "Light", capacity, null, null)]));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(expected, cut.Find(".ven-card-cap").TextContent));
    }

    // #9173 — prod NRE at VenuesPage.razor:248: the delete sheet's content is drawn by FlowSheetHost, which can render the
    // fragment it holds after the page has cleared the hall. The fragment must carry the hall it was opened for.
    [Fact]
    public async Task TheDeleteSheetsContent_StillRenders_AfterThePageClearedTheHall()
    {
        var host = Services.GetRequiredService<SheetHostState>();
        host.Attach();
        _client.GetHallsAsync(_tenant, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<HallView>>([Hall("Light")]));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ven-card")));

        cut.FindAll(".ven-card-btn")[1].Click();
        var sheet = Assert.Single(host.Entries);
        await cut.InvokeAsync(sheet.OnClose);

        var content = Render(sheet.Content);

        Assert.Contains("Light", content.Find(".fcs-question").TextContent);
    }

    // #10944 (boards VenuesEdit, VenuesDelete) — the action of a hall sheet is the one round key of the sheet's dock, never a button in its body.
    [Fact]
    public async Task TheDeleteSheet_HasNoBodyButton_AndItsOneKeyIsTheDocksDelete()
    {
        var host = Services.GetRequiredService<SheetHostState>();
        host.Attach();
        _client.GetHallsAsync(_tenant, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<HallView>>([Hall("Light")]));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ven-card")));

        cut.FindAll(".ven-card-btn")[1].Click();
        var sheet = Assert.Single(host.Entries);
        var content = Render(sheet.Content);

        // A confirmation is a FlowConfirmStep: it owns the dock and its one key is the key «Видалити».
        Assert.Single(content.FindAll("[data-confirm-step]"));
        var dock = Services.GetRequiredService<ShellDockState>();
        var key = Assert.Single(dock.Current!.Keys!);
        Assert.True(key.Enabled);

        await content.InvokeAsync(() => key.OnClick.InvokeAsync());

        await _client.Received(1).DeleteHallAsync(_tenant, Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheEditSheet_HasNoBodyButton_AndItsOneKeyIsTheDocksSave_DisabledWithoutAName()
    {
        var hall = Hall("Terrace");
        _client.GetHallsAsync(_tenant, Arg.Any<CancellationToken>()).Returns([Hall("Annex"), hall]);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ven-card").Count));
        var nav = Services.GetRequiredService<NavigationManager>();
        await cut.InvokeAsync(() => nav.NavigateTo(nav.GetUriWithQueryParameter("edit", hall.Id)));
        cut.WaitForAssertion(() => Assert.Equal("Terrace", cut.Find("input.ven-input").GetAttribute("value")));
        var dock = Services.GetRequiredService<ShellDockState>();

        Assert.Empty(cut.FindAll(".ven-dk-btn"));
        Assert.True(Assert.Single(dock.Current!.Keys!).Enabled);

        cut.Find("input.ven-input").Input(string.Empty);

        cut.WaitForAssertion(() => Assert.False(Assert.Single(dock.Current!.Keys!).Enabled));
    }

    private async Task<(IRenderedComponent<VenuesPage> Cut, HallView Hall)> OpenEditSheetAsync()
    {
        var hall = Hall("Terrace");
        _client.GetHallsAsync(_tenant, Arg.Any<CancellationToken>()).Returns([Hall("Annex"), hall]);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ven-card").Count));
        var nav = Services.GetRequiredService<NavigationManager>();
        await cut.InvokeAsync(() => nav.NavigateTo(nav.GetUriWithQueryParameter("edit", hall.Id)));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[name=ven-rent-switch]")));
        return (cut, hall);
    }

    // #13162 (boards VenuesEditRent*): rent is turned on in the sheet that edits the hall; the hour price is needed before the dock's save is lit.
    [Fact]
    public async Task TurningRentOn_ShowsThePrices_NeedsAnHourPrice_AndSavesKopecks_WithEmptyEveningMeaningTheHourPrice()
    {
        var (cut, hall) = await OpenEditSheetAsync();
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.Empty(cut.FindAll("[name=ven-rent-hour]"));

        cut.Find("[name=ven-rent-switch]").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[name=ven-rent-hour]")));
        Assert.False(Assert.Single(dock.Current!.Keys!).Enabled);
        cut.Find("[name=ven-rent-hour]").Input("300");
        cut.WaitForAssertion(() => Assert.True(Assert.Single(dock.Current!.Keys!).Enabled));
        await cut.InvokeAsync(() => Assert.Single(dock.Current!.Keys!).OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Single(_rent.Saves));
        Assert.Equal((hall.Id, true, 30_000L, 30_000L), _rent.Saves[0]);
    }

    [Fact]
    public async Task ASpaceInOwnSchedule_SaysBeforeSaving_ThatTheModeBecomesBoth()
    {
        _rent.State = _rent.State with { Mode = FlowOS.Modules.Platform.Domain.Tenants.OperatingMode.OwnSchedule };
        var (cut, _) = await OpenEditSheetAsync();
        Assert.DoesNotContain("«Обидва»", cut.Markup);
        Assert.DoesNotContain("Both", cut.Find(".ven-sheet").TextContent);

        cut.Find("[name=ven-rent-switch]").Click();

        cut.WaitForAssertion(() => Assert.Contains("Both", cut.Find(".ven-sheet").TextContent));
    }

    [Fact]
    public async Task WhenAnotherHallHoldsTheOnlyPlace_TheSwitchIsDisabled_AndTheWayToProIsOffered()
    {
        var other = Guid.NewGuid();
        _rent.State = _rent.State with { Limit = 1, RentableHallIds = [other] };
        var (cut, _) = await OpenEditSheetAsync();

        Assert.True(cut.Find("[name=ven-rent-switch]").HasAttribute("disabled"));
        Assert.NotEmpty(cut.FindAll("[name=ven-rent-pro]"));
        Assert.Empty(cut.FindAll("[name=ven-rent-hour]"));
    }

    [Fact]
    public async Task SavingAnUntouchedRent_CallsNoRentSave()
    {
        var (cut, _) = await OpenEditSheetAsync();
        var dock = Services.GetRequiredService<ShellDockState>();

        await cut.InvokeAsync(() => Assert.Single(dock.Current!.Keys!).OnClick.InvokeAsync());

        await _client.Received(1).UpdateHallAsync(_tenant, Arg.Any<Guid>(), "Terrace", Arg.Any<int>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
        Assert.Empty(_rent.Saves);
    }

    private sealed class RecordingLoggerProvider : ILoggerProvider
    {
        public List<(LogLevel Level, string Message, Exception? Exception)> Records { get; } = [];

        public ILogger CreateLogger(string categoryName) => new Recorder(Records);

        public void Dispose() { }

        private sealed class Recorder(List<(LogLevel, string, Exception?)> records) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                records.Add((logLevel, formatter(state, exception), exception));
        }
    }
}
