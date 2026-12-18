using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Geo;
using FlowOS.Web.Leasing;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #7361 slice 2 — docs/ui/pages/me/find-hall/spec.md → Required states. The query itself is pinned by
// FindFreeHallsHandlerTests / FoundHallPrivacyTests; these tests are about what the page does with an answer.
public sealed class FindHallPageTests : FlowOSTestContext
{
    private const string Photon =
        """{"features":[{"geometry":{"type":"Point","coordinates":[30.52,50.46]},"properties":{"name":"Поділ","city":"Київ"}}]}""";

    private const string Catalogue = """
        { "version": "v1",
          "disciplines": [ { "name": "Vinyasa", "element": "Wood" } ],
          "groups": [ { "key": "safety", "kind": "Amenity", "nameUk": "Світло й безпека", "nameEn": "Light and safety" } ],
          "entries": [ { "key": "power.generator", "kind": "Amenity", "group": "safety", "nameUk": "Генератор", "nameEn": "Generator" } ] }
        """;

    private readonly FakeFindHallClient _client = new();
    private readonly FakeRentHallClient _rent = new();
    private readonly FakeSeekCardClient _card = new();

    public FindHallPageTests()
    {
        Services.AddSingleton(TimeProvider.System);
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.LeasingFindHall));
        Services.AddSingleton<IFindHallClient>(_client);
        Services.AddSingleton<IRentHallClient>(_rent);
        Services.AddSingleton<IHallSeekMatchCardClient>(_card);
        Services.AddSingleton<FlowOS.BuildingBlocks.Domain.Catalogue.ICatalogueReader>(
            FlowOS.Modules.Platform.Infrastructure.Catalogue.JsonCatalogueReader.FromJson(Catalogue));
        Services.AddSingleton(new PhotonGeoSuggestionProvider(
            new HttpClient(new CannedHandler(Photon)),
            new GeoSuggestionCache(),
            new ConfigurationBuilder().Build(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<PhotonGeoSuggestionProvider>.Instance));
    }

    [Fact]
    public void FlagOff_PageIsDark_RendersNothingAndSendsTheReaderTo404()
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OffReleaseFlagGate());

        var cut = RenderPage();

        Assert.Empty(cut.FindAll(".fh-shell"));
        Assert.EndsWith("/error/404", Services.GetRequiredService<NavigationManager>().Uri);
        Assert.Equal(0, _client.Calls);
    }

    [Fact]
    public void NoAreaYet_SaysToChooseOne_AndDoesNotSearch()
    {
        var cut = RenderPage();

        Assert.Single(cut.FindAll(".fh-note"));
        Assert.Empty(cut.FindAll(".fh-item"));
        Assert.Equal(0, _client.Calls);
    }

    [Fact]
    public async Task PickingAPlace_SearchesAndListsTheHalls_WithDistancePriceAndConditions()
    {
        _client.Result = [Hall("Камерний зал", "Простір Дихання", 0.6, 60000, free: false, amenityKeys: ["power.generator"])];
        var cut = RenderPage();

        await PickPlaceAsync(cut);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fh-item")));
        var row = cut.Find(".fh-item");
        Assert.Contains("Камерний зал", row.TextContent);
        Assert.Contains("Простір Дихання", row.TextContent);
        Assert.Contains("600", row.TextContent);
        Assert.Contains("600", cut.Find(".fh-price").TextContent);
        Assert.Contains(N("Генератор", "Generator"), cut.Find(".fh-item-meta").TextContent);
        Assert.Equal(1, _client.Calls);
        Assert.True(_client.Last!.OwnStudios is null or { Count: 0 });
    }

    [Fact]
    public async Task TheList_OpensWithTheFreeHourAndTheSort_AndTheCountStandsOnTheWhereRow()
    {
        _client.Result = [Hall("Зал", "Студія", 0.6, 60000, free: false), Hall("Зал 2", "Студія 2", 1.2, 45000, free: false)];
        var cut = RenderPage();

        await PickPlaceAsync(cut);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fh-item").Count));
        var summary = cut.Find(".fh-summary");
        Assert.Contains(N("Вільні о", "Free at"), summary.TextContent);
        Assert.Contains(N("за відстанню", "By distance"), summary.Children[1].TextContent);
        Assert.DoesNotContain(N("залів", "halls"), summary.TextContent);
        Assert.Contains(N("2 зали", "2 halls"), cut.Find("[name='fh-open-where'] .fh-sum-count").TextContent);
    }

    [Fact]
    public void TheWhenRow_NamesTheDayWithoutTheDotOfTheMonthAbbreviation()
    {
        var cut = RenderPage();

        var value = cut.Find("[name='fh-open-when'] .fh-sum-v").TextContent;

        Assert.DoesNotContain('.', value);
        Assert.Contains('·', value);
    }

    [Fact]
    public async Task AHallTheStudioLetsThisTeacherInFree_ShowsTheWordNotAPrice()
    {
        _client.Result = [Hall("Зал", "Студія", 1.2, 45000, free: true)];
        var cut = RenderPage();

        await PickPlaceAsync(cut);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fh-price--free")));
        Assert.DoesNotContain("450", cut.Find(".fh-item").TextContent);
    }

    [Fact]
    public async Task AHostSearching_PassesTheirOwnStudio_SoItIsNotOfferedBack()
    {
        var tenant = Guid.NewGuid();
        _client.Result = [];
        var cut = RenderPage(hostOfTenantId: tenant);

        await PickPlaceAsync(cut);

        cut.WaitForAssertion(() => Assert.Equal(1, _client.Calls));
        Assert.Contains(_client.Last!.OwnStudios!, t => t.Value == tenant);
    }

    [Fact]
    public async Task NothingFound_SaysSo_WithoutAButton()
    {
        _client.Result = [];
        var cut = RenderPage();

        await PickPlaceAsync(cut);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fh-note")));
        Assert.Empty(cut.FindAll(".fh-item"));
        Assert.Empty(cut.FindAll(".fh-note button"));
    }

    [Fact]
    public async Task TheSearchFailing_ShowsThePlateWithRetry_AndNeverTheExceptionText()
    {
        _client.Throws = new IOException("db is down");
        var cut = RenderPage();

        await PickPlaceAsync(cut);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fh-plate")));
        Assert.DoesNotContain("db is down", cut.Markup);
        Assert.Single(cut.FindAll(".fh-retry"));

        _client.Throws = null;
        _client.Result = [];
        await cut.InvokeAsync(() => cut.Find(".fh-retry").Click());
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".fh-plate")));
    }

    [Fact]
    public async Task APersonWithoutAPractitionerProfile_GetsTheGate_NotAnEmptyPage()
    {
        _client.Throws = new InvalidOperationException("hall_search.practitioner_required");
        var cut = RenderPage();

        await PickPlaceAsync(cut);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fh-note a[href='/practitioner/profile']")));
        Assert.DoesNotContain("hall_search.", cut.Markup);
    }

    [Fact]
    public async Task ADateOutsideTheWindow_ShowsTheTypedCopyUnderTheRow()
    {
        _client.Throws = new InvalidOperationException("hall_search.date_out_of_range");
        var cut = RenderPage();

        await PickPlaceAsync(cut);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fh-field-error")));
        Assert.DoesNotContain("hall_search.", cut.Markup);
    }

    [Fact]
    public void TheQuery_IsThreeSummaryRows_AndNoFieldIsOnThePageUntilASheetIsOpened()
    {
        var cut = RenderPage();

        Assert.Equal(3, cut.FindAll(".fh-sum").Count);
        Assert.Contains(N("Район або адреса", "District or address"), cut.Find("[name='fh-open-where']").TextContent);
        Assert.Empty(cut.FindAll("#fh-where"));
        Assert.Empty(cut.FindAll(".fh-seg"));
        Assert.Empty(cut.FindAll(".fh-sheet"));
    }

    [Fact]
    public async Task EachRow_OpensItsOwnSheet_WithTheControlsOfThatRowOnly()
    {
        var cut = RenderPage();

        await OpenSheetAsync(cut, "duration");
        Assert.Single(cut.FindAll(".fh-sheet"));
        Assert.Equal(6, cut.FindAll("[aria-labelledby='fh-hours-label'] .fh-seg-opt").Count);
        Assert.Empty(cut.FindAll("#fh-where"));

        await OpenSheetAsync(cut, "where");
        Assert.Single(cut.FindAll("#fh-where"));
        Assert.Equal(5, cut.FindAll("[aria-labelledby='fh-radius-label'] .fh-seg-opt").Count);
        Assert.Empty(cut.FindAll("[aria-labelledby='fh-hours-label']"));

        await OpenSheetAsync(cut, "when");
        Assert.Empty(cut.FindAll("#fh-where"));
        Assert.Contains(N("Дата", "Date"), cut.Find(".fh-sheet").TextContent);
    }

    [Fact]
    public async Task APickedPlaceAndRadius_AreSummarisedOnTheWhereRow()
    {
        _client.Result = [];
        var cut = RenderPage();
        await PickPlaceAsync(cut);

        var row = cut.Find("[name='fh-open-where']").TextContent;
        Assert.Contains("Поділ", row);
        Assert.Contains(N("до 2 км", "up to 2 km"), row);
    }

    [Fact]
    public async Task ChangingTheDuration_SearchesAgainWithIt()
    {
        _client.Result = [];
        var cut = RenderPage();
        await PickPlaceAsync(cut);
        cut.WaitForAssertion(() => Assert.Equal(1, _client.Calls));

        await OpenSheetAsync(cut, "duration");
        await cut.InvokeAsync(() => cut.FindAll(".fh-seg")[0].QuerySelectorAll("button")[2].Click());

        cut.WaitForAssertion(() => Assert.Equal(2, _client.Calls));
        Assert.Equal(180, _client.Last!.DurationMinutes);
    }

    [Fact]
    public async Task ARowWithoutAnyPhoto_HasNoPreviewBlock()
    {
        _client.Result = [Hall("Зал", "Студія", 1, 30000, free: false)];
        var cut = RenderPage();

        await PickPlaceAsync(cut);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fh-item")));
        Assert.Empty(cut.FindAll(".fh-thumb"));
    }

    [Fact]
    public async Task WhileTheSearchIsRunning_TheListIsASkeletonOfTheFinalRowCount()
    {
        _client.Gate = new TaskCompletionSource();
        var cut = RenderPage();

        await PickPlaceAsync(cut);

        cut.WaitForAssertion(() => Assert.Equal(4, cut.FindAll(".fh-list[aria-busy='true'] .fh-item--skeleton").Count));
        Assert.Empty(cut.FindAll(".fh-summary"));
        _client.Gate.SetResult();
    }

    // Review of #8002: typing over the place drops the point, and a search still running for the old one must not land its list after that.
    [Fact]
    public async Task TypingOverThePlace_WhileASearchRuns_DropsItsAnswer_AndShowsTheNoAreaLine()
    {
        _client.Result = [Hall("Зал", "Студія", 1, 30000, free: false)];
        _client.Gate = new TaskCompletionSource();
        var cut = RenderPage();
        await PickPlaceAsync(cut);
        cut.WaitForAssertion(() => Assert.Equal(1, _client.Calls));

        await OpenSheetAsync(cut, "where");
        await cut.InvokeAsync(() => cut.Find("#fh-where").Input("П"));
        _client.Gate.SetResult();
        await Task.Delay(200);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fh-note")));
        Assert.Empty(cut.FindAll(".fh-item"));
    }

    [Fact]
    public async Task TypingOverAPlaceThatHadAnswers_ClearsTheListAtOnce_NotWhenASuggestionIsPicked()
    {
        _client.Result = [Hall("Зал", "Студія", 1, 30000, free: false)];
        var cut = RenderPage();
        await PickPlaceAsync(cut);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fh-item")));

        await OpenSheetAsync(cut, "where");
        await cut.InvokeAsync(() => cut.Find("#fh-where").Input("Поділ, Ки"));

        Assert.Empty(cut.FindAll(".fh-item"));
        Assert.Single(cut.FindAll(".fh-note"));
    }

    [Fact]
    public async Task ADateOutsideTheWindow_ClearsTheListOfTheEarlierValidSearch()
    {
        _client.Result = [Hall("Зал", "Студія", 1, 30000, free: false)];
        var cut = RenderPage();
        await PickPlaceAsync(cut);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fh-item")));

        _client.Throws = new InvalidOperationException("hall_search.date_out_of_range");
        await OpenSheetAsync(cut, "where");
        await cut.InvokeAsync(() => cut.FindAll("[aria-labelledby='fh-radius-label'] .fh-seg-opt")[2].Click());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fh-field-error")));
        Assert.Empty(cut.FindAll(".fh-item"));
        Assert.Empty(cut.FindAll(".fh-note"));
    }

    [Fact]
    public async Task ShowMore_AsksForAnotherPage_AndChangingAParameterStartsFromTheFirstPageAgain()
    {
        _client.Result = [.. Enumerable.Range(0, 31).Select(i => Hall($"Зал {i}", "Студія", 1, 30000, free: false))];
        var cut = RenderPage();
        await PickPlaceAsync(cut);
        cut.WaitForAssertion(() => Assert.Equal(30, cut.FindAll(".fh-item").Count));
        Assert.Equal(31, _client.Last!.Take);

        await cut.InvokeAsync(() => cut.Find(".fh-more").Click());
        cut.WaitForAssertion(() => Assert.Equal(2, _client.Calls));
        Assert.Equal(61, _client.Last!.Take);

        await OpenSheetAsync(cut, "duration");
        await cut.InvokeAsync(() => cut.FindAll("[aria-labelledby='fh-hours-label'] .fh-seg-opt")[1].Click());
        cut.WaitForAssertion(() => Assert.Equal(3, _client.Calls));
        Assert.Equal(31, _client.Last!.Take);
    }

    // ── slice 3: the rental sheet ──

    [Fact]
    public async Task TappingARow_OpensTheSheet_WithTheTimeLine_TheDomainsSum_AndTheConfirmationMode()
    {
        _client.Result = [Hall("Камерний зал", "Простір Дихання", 0.6, 60000, free: false, confirmation: ConfirmationMode.Auto)];
        _rent.PriceKopecks = 90000;
        var cut = RenderPage();
        await PickPlaceAsync(cut);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fh-item-btn")));
        Assert.Empty(cut.FindAll(".bh-sheet"));

        await cut.InvokeAsync(() => cut.Find(".fh-item-btn").Click());

        cut.WaitForAssertion(() => Assert.Contains("900", cut.FindAll(".shs-value")[0].TextContent));
        Assert.Equal("18:00 – 19:00", cut.Find(".shs-range").TextContent.Trim());
        Assert.Contains("Камерний зал", cut.Find(".shs-title").TextContent);
        Assert.Equal(FreeStart, _rent.Quoted.Last().StartUtc);
        Assert.Equal(N("автоматично", "automatic"), cut.FindAll(".shs-value")[1].TextContent.Trim());
    }

    [Fact]
    public async Task AFreeHall_ShowsTheWord_AndAsksNoQuote()
    {
        _client.Result = [Hall("Зал", "Студія", 1, 30000, free: true)];
        var cut = RenderPage();
        await PickPlaceAsync(cut);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fh-item-btn")));

        await cut.InvokeAsync(() => cut.Find(".fh-item-btn").Click());

        Assert.Equal(N("безкоштовно", "free"), cut.FindAll(".shs-value")[0].TextContent.Trim());
        Assert.Empty(_rent.Quoted);
    }

    [Fact]
    public async Task Booking_AsksForTheFirstFreeStartAndTheChosenDuration_AsTheSignedInPerson_AndSearchesAgain()
    {
        var actor = Guid.NewGuid();
        _client.Result = [Hall("Зал", "Студія", 1, 30000, free: false)];
        var cut = RenderPage(actorId: actor);
        await PickPlaceAsync(cut);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fh-item-btn")));
        await cut.InvokeAsync(() => cut.Find(".fh-item-btn").Click());
        var callsBefore = _client.Calls;

        await PressDockKeyAsync(cut);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".bh-done")));
        var asked = Assert.Single(_rent.Requested);
        Assert.Equal(actor, asked.Requester.Value);
        Assert.Equal(FreeStart, asked.Window.StartUtc);
        Assert.Equal(60, asked.Window.DurationMinutes);
        cut.WaitForAssertion(() => Assert.True(_client.Calls > callsBefore));
        Assert.Equal(N("Закрити", "Close"), Dock.AllKeys().Single().Label);
    }

    // Board BookHall: the segment is 1 · 1,5 · 2 h, and an hour and a half is asked for as 90 minutes — the window ends half an hour into the next hour.
    [Fact]
    public async Task TheBookingSegmentIsOneOneAndAHalfTwo_AndAnHourAndAHalfIsRequestedAsNinetyMinutes()
    {
        _client.Result = [Hall("Зал", "Студія", 1, 30000, free: false)];
        var cut = RenderPage();
        await PickPlaceAsync(cut);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fh-item-btn")));
        await cut.InvokeAsync(() => cut.Find(".fh-item-btn").Click());

        var options = cut.FindAll("[aria-labelledby='bh-hours-label'] .bh-seg-opt");
        Assert.Equal(3, options.Count);
        Assert.Matches("^1[,.]5", options[1].TextContent.Trim());

        await cut.InvokeAsync(() => options[1].Click());
        cut.WaitForAssertion(() => Assert.Equal(90, _client.Last!.DurationMinutes));
        cut.WaitForAssertion(() => Assert.Matches("1[,.]5", cut.Find("[name='fh-open-duration'] .fh-sum-v").TextContent));
        await PressDockKeyAsync(cut);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".bh-done")));
        var asked = Assert.Single(_rent.Requested);
        Assert.Equal(90, asked.Window.DurationMinutes);
        Assert.Equal(TimeSpan.FromMinutes(90), asked.Window.EndUtc - asked.Window.StartUtc);
    }

    [Fact]
    public async Task ARefusedRequest_ShowsTheTypedCopy_NeverTheCode_AndStaysOpen()
    {
        _client.Result = [Hall("Зал", "Студія", 1, 30000, free: false)];
        _rent.RequestThrows = new InvalidOperationException("hall_rental.window_taken");
        var cut = RenderPage();
        await PickPlaceAsync(cut);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fh-item-btn")));
        await cut.InvokeAsync(() => cut.Find(".fh-item-btn").Click());

        await PressDockKeyAsync(cut);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".bh-message")));
        Assert.DoesNotContain("hall_rental.", cut.Markup);
        Assert.Empty(cut.FindAll(".bh-done"));
        Assert.Equal(N("Забронювати", "Book"), Dock.AllKeys().Single().Label);
    }

    [Fact]
    public async Task ChangingTheDurationInTheSheet_SearchesAgain_AndWhenTheStartIsNoLongerFree_TurnsBookingOff()
    {
        var id = Guid.NewGuid();
        _client.Result = [Hall("Зал", "Студія", 1, 30000, free: false, hallId: id)];
        var cut = RenderPage();
        await PickPlaceAsync(cut);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fh-item-btn")));
        await cut.InvokeAsync(() => cut.Find(".fh-item-btn").Click());

        _client.Result = [];
        await cut.InvokeAsync(() => cut.FindAll("[aria-labelledby='bh-hours-label'] .bh-seg-opt")[1].Click());

        cut.WaitForAssertion(() => Assert.Equal(90, _client.Last!.DurationMinutes));
        cut.WaitForAssertion(() => Assert.False(Dock.AllKeys().Single().Enabled));
        Assert.Single(cut.FindAll(".bh-message"));
        // BookHallTaken (D52-X63t (4)): the key says «Вікно вже зайняте» instead of «Забронювати», and the line names the date.
        Assert.Equal(N("Вікно вже зайняте", "Window already taken"), Dock.AllKeys().Single().Label);
        Assert.Contains(N("вже зайняте", "is already taken"), cut.Find(".bh-message").TextContent);
        Assert.DoesNotContain("{0}", cut.Find(".bh-message").TextContent);
    }

    [Fact]
    public async Task TheSheetsOneKeyIsBook_InTheAppDock_AndThereIsNoBackKey_TheSheetClosesByItsScrim()
    {
        _client.Result = [Hall("Зал", "Студія", 1, 30000, free: false)];
        var cut = RenderPage();
        await PickPlaceAsync(cut);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fh-item-btn")));
        await cut.InvokeAsync(() => cut.Find(".fh-item-btn").Click());

        var key = Dock.AllKeys().Single();
        Assert.Equal(N("Забронювати", "Book"), key.Label);
        Assert.Equal(DockKeyKind.Primary, key.Kind);
        Assert.Empty(cut.FindAll(".bh-btn"));
        Assert.Empty(cut.FindAll(".bh-label"));

        await cut.InvokeAsync(() => cut.FindAll(".fsh-scrim").Last().Click());

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".bh-sheet")), TimeSpan.FromSeconds(2));
        Assert.Empty(_rent.Requested);
    }

    // Review of #8007: the search that follows a booking no longer lists the hour it took, and the sheet must not say «зайнято» beside «заброньовано».
    [Fact]
    public async Task AfterAConfirmedBooking_TheSheetSaysBooked_AndNeverAlsoThatTheHourIsTaken()
    {
        _client.Result = [Hall("Зал", "Студія", 1, 30000, free: false, confirmation: ConfirmationMode.Auto)];
        _rent.Confirmed = true;
        var cut = RenderPage();
        await PickPlaceAsync(cut);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fh-item-btn")));
        await cut.InvokeAsync(() => cut.Find(".fh-item-btn").Click());

        _client.Result = [];
        await PressDockKeyAsync(cut);

        cut.WaitForAssertion(() => Assert.Equal(N("Зал заброньовано.", "Hall booked."), cut.Find(".bh-done").TextContent.Trim()));
        cut.WaitForAssertion(() => Assert.Equal(2, _client.Calls));
        Assert.Empty(cut.FindAll(".bh-message"));
    }

    // #13161, D18-T6 (board BookHallDone): a confirmed booking offers to cancel it beside «Close»; the key turns the sheet into the step.
    [Fact]
    public async Task AfterAConfirmedBooking_TheSheetOffersToCancelIt_WhichOpensTheStep()
    {
        var start = new DateTimeOffset(2099, 1, 10, 18, 0, 0, TimeSpan.Zero);
        Services.AddSingleton<ITeacherRentalCancelClient>(
            new BookedRental(new TeacherRentalCancellation(Guid.NewGuid(), start, start.AddHours(1), start.AddDays(-1), true, 0, [], true, null)));
        _client.Result = [Hall("Зал", "Студія", 1, 30000, free: false, confirmation: ConfirmationMode.Manual)];
        _rent.Confirmed = true;
        var cut = RenderPage();
        await PickPlaceAsync(cut);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fh-item-btn")));
        await cut.InvokeAsync(() => cut.Find(".fh-item-btn").Click());

        await PressDockKeyAsync(cut);
        cut.WaitForAssertion(() => Assert.Equal(2, Dock.AllKeys().Count()));
        await cut.InvokeAsync(() => Dock.AllKeys().First(k => k.Kind == DockKeyKind.Destructive).OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-confirm-step]")));
        Assert.Empty(cut.FindAll(".bh-sheet"));
    }

    private sealed class BookedRental(TeacherRentalCancellation rental) : ITeacherRentalCancelClient
    {
        public Task<TeacherRentalCancellation?> GetForLeaseAsync(PlatformActorId actor, Guid leaseId, CancellationToken cancellationToken) =>
            Task.FromResult<TeacherRentalCancellation?>(rental);

        public Task<TeacherRentalCancellation?> GetForRequestAsync(PlatformActorId actor, Guid requestId, CancellationToken cancellationToken) =>
            Task.FromResult<TeacherRentalCancellation?>(rental);

        public Task<bool> CancelAsync(
            PlatformActorId actor, Guid requestId, RentalCancellationClassChoice choice, string? meetingLink, CancellationToken cancellationToken) =>
            Task.FromResult(true);
    }

    // D52-X45 (#11646, boards BookHall / BookHallManual): the create-class switch is offered only for a hall confirmed automatically. A hall confirmed by hand draws no switch, so no choice is made that the
    // request cannot keep — and it opens no wizard even when the request comes back confirmed (the rules of the hall changed between the search and the request).
    [Theory]
    [InlineData(ConfirmationMode.Auto, true)]
    [InlineData(ConfirmationMode.Manual, false)]
    public async Task TheCreateClassSwitch_IsOfferedOnlyForAHallConfirmedAutomatically(ConfirmationMode confirmation, bool offered)
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OnlyReleaseFlagGate(
            FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.LeasingFindHall));
        _client.Result = [Hall("Зал", "Студія", 1, 30000, free: false, confirmation: confirmation)];
        _rent.Confirmed = true;
        var cut = RenderPage();
        await PickPlaceAsync(cut);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fh-item-btn")));
        await cut.InvokeAsync(() => cut.Find(".fh-item-btn").Click());
        cut.WaitForElement(".bh-sheet");

        Assert.Equal(offered ? 1 : 0, cut.FindAll(".bh-switch-row").Count);

        await PressDockKeyAsync(cut);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".bh-done")));
        Assert.Equal(offered, Services.GetRequiredService<NavigationManager>().Uri.Contains("/admin/schedule/new"));
    }

    // #10585 — the wizard opens only for a rental that exists. A request waiting for the host's confirmation has no lease yet.
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task TheWizardOpensAfterABooking_OnlyWhenTheRentalIsConfirmed(bool confirmed, bool opensWizard)
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OnlyReleaseFlagGate(
            FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.LeasingFindHall));
        _client.Result = [Hall("Зал", "Студія", 1, 30000, free: false, confirmation: ConfirmationMode.Auto)];
        _rent.Confirmed = confirmed;
        var cut = RenderPage();
        await PickPlaceAsync(cut);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fh-item-btn")));
        await cut.InvokeAsync(() => cut.Find(".fh-item-btn").Click());

        await PressDockKeyAsync(cut);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".bh-done")));
        Assert.Equal(opensWizard, Services.GetRequiredService<NavigationManager>().Uri.Contains("/admin/schedule/new"));
    }

    // D52-X63x (4), #12375: «Переглянути» on the «зал підійшов» row opens this page on that hall's sheet, on the day and for the length the request asks — not on the plain search.
    [Fact]
    public void ASeekLink_OpensTheSheetOfTheHallTheTeacherWasToldAbout()
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OnlyReleaseFlagGate(
            FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.LeasingFindHall,
            FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.LeasingSeekHall));
        var teacher = Guid.NewGuid();
        var notice = Guid.NewGuid();
        _card.Card = new HallSeekMatchCard(Hall("Камерний зал", "Студія", 0, 30000, free: false), FreeStart, 90);
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/practitioner/find-hall?seek={notice}");

        _card.Gate = new TaskCompletionSource();
        var cut = RenderPage(actorId: teacher);
        _card.Gate.SetResult();

        cut.WaitForElement(".bh-sheet");
        Assert.Contains("Камерний зал", cut.Find(".bh-sheet").TextContent, StringComparison.Ordinal);
        Assert.Equal((new PlatformActorId(teacher), notice, (int?)null), _card.Asked.Single());
        Assert.Empty(cut.FindAll(".fh-item"));
    }

    [Fact]
    public void ASeekLinkWhoseHallIsNoLongerFree_ShowsThePlainSearch_NotADeadSheet()
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OnlyReleaseFlagGate(
            FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.LeasingFindHall,
            FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.LeasingSeekHall));
        _card.Card = null;
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/practitioner/find-hall?seek={Guid.NewGuid()}");

        var cut = RenderPage();

        Assert.Single(cut.FindAll(".fh-note"));
        Assert.Empty(cut.FindAll(".bh-sheet"));
        Assert.Single(_card.Asked);
    }

    [Fact]
    public void ASeekLink_IsIgnoredWhileTheSeekFlagIsOff()
    {
        _card.Card = new HallSeekMatchCard(Hall("Камерний зал", "Студія", 0, 30000, free: false), FreeStart, 90);
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/practitioner/find-hall?seek={Guid.NewGuid()}");

        var cut = RenderPage();

        Assert.Empty(cut.FindAll(".bh-sheet"));
        Assert.Empty(_card.Asked);
    }

    [Fact]
    public async Task ChangingTheLengthOnASeekSheet_AsksTheCardAgainForThatLength_NotTheSearch()
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OnlyReleaseFlagGate(
            FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.LeasingFindHall,
            FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.LeasingSeekHall));
        _card.Card = new HallSeekMatchCard(Hall("Камерний зал", "Студія", 0, 30000, free: false), FreeStart, 90);
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/practitioner/find-hall?seek={Guid.NewGuid()}");
        _card.Gate = new TaskCompletionSource();
        var cut = RenderPage();
        _card.Gate.SetResult();
        cut.WaitForElement(".bh-sheet");

        await cut.InvokeAsync(() => cut.FindAll("[aria-labelledby='bh-hours-label'] .bh-seg-opt")[0].Click());

        cut.WaitForAssertion(() => Assert.Equal([null, 60], _card.Asked.Select(a => a.Minutes).ToArray()));
        Assert.Equal(0, _client.Calls);
    }

    [Fact]
    public async Task ALateQuote_NeverOverwritesTheSumOfTheDurationNowOnScreen()
    {
        _client.Result = [Hall("Зал", "Студія", 1, 30000, free: false)];
        var late = new TaskCompletionSource();
        _rent.HeldQuotes.Enqueue((late, 11100));
        _rent.PriceKopecks = 22200;
        var cut = RenderPage();
        await PickPlaceAsync(cut);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fh-item-btn")));
        await cut.InvokeAsync(() => cut.Find(".fh-item-btn").Click());
        cut.WaitForAssertion(() => Assert.Single(_rent.Quoted));

        _client.Result = [Hall("Зал", "Студія", 1, 30000, free: false)];
        await cut.InvokeAsync(() => cut.FindAll("[aria-labelledby='bh-hours-label'] .bh-seg-opt")[1].Click());
        cut.WaitForAssertion(() => Assert.Contains("222", cut.FindAll(".shs-value")[0].TextContent));

        late.SetResult();
        await Task.Delay(150);

        Assert.Contains("222", cut.FindAll(".shs-value")[0].TextContent);
        Assert.DoesNotContain("111", cut.FindAll(".shs-value")[0].TextContent);
    }

    // The page names an amenity by the viewer's culture; the test host's culture is not what the assertion is about.
    private ShellDockState Dock => Services.GetRequiredService<ShellDockState>();

    // The booking sheet's key is the main key of the app dock (board BookHall); the page has no FlowDock mounted, so a test presses the key it offered.
    private async Task PressDockKeyAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
        => await cut.InvokeAsync(() => Dock.AllKeys().Single().OnClick.InvokeAsync());

    private static string N(string uk, string en) =>
        System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "uk" ? uk : en;

    // The three summary rows each open their own sheet (#8305, boards FindHallWhen / FindHallDuration / FindHallWhere).
    private static Task OpenSheetAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string which)
        => cut.InvokeAsync(() => cut.Find($"[name='fh-open-{which}']").Click());

    private static async Task PickPlaceAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        await OpenSheetAsync(cut, "where");
        await cut.InvokeAsync(() => cut.Find("#fh-where").Input("Поділ"));
        cut.WaitForElement(".fh-opt", TimeSpan.FromSeconds(5));
        await cut.InvokeAsync(() => cut.Find(".fh-opt").Click());
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(Guid? hostOfTenantId = null, Guid? actorId = null)
    {
        List<Claim> claims = [new Claim(FlowClaimTypes.PlatformActorId, (actorId ?? Guid.NewGuid()).ToString())];
        if (hostOfTenantId is { } tenant)
        {
            claims.Add(new Claim(ClaimTypes.Role, FlowOSRoles.Host));
            claims.Add(new Claim(FlowClaimTypes.TenantIdSnakeCase, tenant.ToString()));
        }

        var state = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(claims, "test"))));
        return Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(x => x.Value, state)
            .AddChildContent<FindHallPage>());
    }

    // 15:00Z on 19 Oct 2026 is 18:00 in Kyiv (summer time ends on the 25th), the studio zone the test host reads.
    private static readonly DateTimeOffset FreeStart = new(2026, 10, 19, 15, 0, 0, TimeSpan.Zero);

    private static FoundHall Hall(
        string hall, string space, double km, long kopecks, bool free, string[]? amenityKeys = null,
        ConfirmationMode confirmation = ConfirmationMode.Manual, Guid? hallId = null) =>
        new(Guid.NewGuid(), hallId ?? Guid.NewGuid(), hall, space, "slug", null, null, null, km, kopecks, kopecks, new TimeOnly(18, 0),
            confirmation, free, amenityKeys ?? [], [FreeStart]);

    private sealed class FakeSeekCardClient : IHallSeekMatchCardClient
    {
        public HallSeekMatchCard? Card { get; set; }
        public List<(PlatformActorId Teacher, Guid Notice, int? Minutes)> Asked { get; } = [];

        /// <summary>The first answer waits for this, as it does on the live page (a read across studios): the render guard judges the first markup, which then holds no sheet.</summary>
        public TaskCompletionSource? Gate { get; set; }

        public async Task<HallSeekMatchCard?> OpenAsync(PlatformActorId teacher, IReadOnlyCollection<TenantId> ownStudios, Guid noticeId, int? minutes, CancellationToken cancellationToken)
        {
            Asked.Add((teacher, noticeId, minutes));
            if (Gate is { } gate)
                await gate.Task;

            return Card is { } card && minutes is { } m ? card with { Minutes = m } : Card;
        }
    }

    private sealed class FakeFindHallClient : IFindHallClient
    {
        public IReadOnlyList<FoundHall> Result { get; set; } = [];
        public Exception? Throws { get; set; }
        public FindFreeHallsQuery? Last { get; private set; }
        public int Calls { get; private set; }

        /// <summary>When set, a search does not answer until this completes — so a test can type over the place while one is in flight.</summary>
        public TaskCompletionSource? Gate { get; set; }

        public async Task<IReadOnlyList<FoundHall>> FindAsync(FindFreeHallsQuery query, CancellationToken cancellationToken)
        {
            Calls++;
            Last = query;
            if (Gate is { } gate)
                await gate.Task;
            return Throws is { } ex ? throw ex : Result;
        }
    }

    private sealed class FakeRentHallClient : IRentHallClient
    {
        public long PriceKopecks { get; set; } = 60000;
        public bool Confirmed { get; set; }
        public Exception? RequestThrows { get; set; }

        /// <summary>Quotes that do not answer until their gate opens, in the order asked — so a test can make an EARLIER quote arrive LATE.</summary>
        public Queue<(TaskCompletionSource Gate, long Price)> HeldQuotes { get; } = new();
        public List<HallWindow> Quoted { get; } = [];
        public List<(PlatformActorId Requester, HallWindow Window)> Requested { get; } = [];

        public async Task<HallQuote> QuoteAsync(HallWindow window, CancellationToken cancellationToken)
        {
            Quoted.Add(window);
            if (HeldQuotes.TryDequeue(out var held))
            {
                await held.Gate.Task;
                return new HallQuote(held.Price, window.EndUtc);
            }

            return new HallQuote(PriceKopecks, window.EndUtc);
        }

        public Task<HallRentalOutcome> RequestAsync(PlatformActorId requester, IReadOnlyCollection<TenantId> ownStudios, HallWindow window, CancellationToken cancellationToken)
        {
            if (RequestThrows is { } ex)
                return Task.FromException<HallRentalOutcome>(ex);
            Requested.Add((requester, window));
            return Task.FromResult(new HallRentalOutcome(Guid.NewGuid(), Confirmed));
        }
    }

    private sealed class CannedHandler(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(json) });
    }
}
