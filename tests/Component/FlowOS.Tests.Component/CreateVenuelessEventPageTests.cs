// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Geo;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Relationships;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #6479 — the venue-less (TenantId: null) sibling of CreateSlotPage's own admin/schedule/new form.
// Component (bUnit) coverage per the Feature's own test plan: minimal required fields only, no
// Hall/tenant picker rendered, discipline defaults from the practitioner's own profile.
public sealed class CreateVenuelessEventPageTests : FlowOSTestContext
{
    private readonly FakeScheduleAdminClient _scheduleClient = new();
    private readonly FakePractitionerClient _practitionerClient = new();
    private readonly FakeStudentClient _studentClient = new();
    private readonly FakeVenuelessBookingClient _bookingClient = new();
    private readonly FakeSessionInterestClient _interestClient = new();
    private readonly FakeQuotaClient _quotaClient = new();
    private readonly Guid _actorId = Guid.NewGuid();

    public CreateVenuelessEventPageTests()
    {
        Services.AddSingleton<IScheduleAdminClient>(_scheduleClient);
        Services.AddSingleton<IPractitionerClient>(_practitionerClient);
        Services.AddSingleton<IStudentClient>(_studentClient);
        Services.AddSingleton<IVenuelessBookingClient>(_bookingClient);
        Services.AddSingleton<ISessionInterestClient>(_interestClient);
        Services.AddSingleton<IOnlineWeekQuotaClient>(_quotaClient);

        // #6566 — the page's map picker injects the Photon provider for reverse-geocoding a picked point.
        // A handler that answers 503 keeps every render off the network: ReverseAsync maps a non-success
        // to null, which is the "no address found" path the page already handles.
        Services.AddSingleton(new PhotonGeoSuggestionProvider(
            new HttpClient(new UnavailableHandler()),
            new GeoSuggestionCache(),
            new ConfigurationBuilder().Build(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<PhotonGeoSuggestionProvider>.Instance));
    }

    // Pro by default (no limit); a test that is about the weekly online limit sets Answer.
    private sealed class FakeQuotaClient : IOnlineWeekQuotaClient
    {
        public OnlineWeekQuota Answer { get; set; } = new(null, true, default);

        public List<(TenantId? Tenant, PlatformActorId? Actor)> Asked { get; } = [];

        public Task<OnlineWeekQuota> GetAsync(
            TenantId? tenantId, PlatformActorId? actorId, IReadOnlyCollection<DateTimeOffset> startsUtc, OnlineWeekSeries? series, CancellationToken cancellationToken)
        {
            Asked.Add((tenantId, actorId));
            return Task.FromResult(Answer);
        }
    }

    private sealed class UnavailableHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable));
    }

    [Fact]
    public void Renders_No_Hall_Or_Tenant_Picker()
    {
        var cut = RenderPage();

        Assert.NotEmpty(cut.FindAll("h1.flow-create-title")); // the page did render real fields —
        Assert.Empty(cut.FindAll("[name=event-hall]"));      // this isn't vacuously true
        Assert.Empty(cut.FindAll("[name=slot-hall]"));
        Assert.Empty(cut.FindAll("[name=slot-instructor]"));
    }

    [Fact]
    public void Renders_The_Minimal_Required_Fields()
    {
        var cut = RenderPage();

        Assert.NotEmpty(cut.FindAll("h1.flow-create-title"));
        Assert.NotEmpty(cut.FindAll("[name=event-location]"));
        Assert.NotEmpty(cut.FindAll("#event-start"));
        Assert.NotEmpty(cut.FindAll(".etf-duration .opt-chip"));
        // TS-001/#5848 — OptionPicker's own inline-chip mode carries no `name` attribute at all (chips,
        // not a native select), so Дисципліна's presence is asserted on its own markup instead.
        Assert.NotEmpty(cut.FindAll(".op-field"));
        Assert.Contains("Discipline", cut.Markup);
    }

    // #5871's own fallback pattern, applied to "follows the creator": exactly one declared discipline
    // pre-selects it rather than leaving the practitioner to pick from the full taxonomy again.
    [Fact]
    public void ExactlyOneOwnDiscipline_PreSelectsIt()
    {
        _practitionerClient.OwnProfile = MakeProfile([("Ashtanga Mysore", "Fire")]);

        var cut = RenderPage();

        // OptionPicker's own TS-001 rule: exactly one option renders as PickerMode.Static (a fact, not
        // a radiogroup) — "pre-selected" here means the static value IS that one discipline.
        cut.WaitForAssertion(() =>
            Assert.Contains("Ashtanga Mysore", cut.Find(".op-static-value").TextContent));
    }

    [Fact]
    public void Save_Calls_CreateVenuelessSlot_With_TheSignedInActorAsOwner_AndNoTenant()
    {
        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".op-static-value")));
        SetTitle(cut, "Ранкова практика в парку");
        cut.Find("[name=event-location]").Change("Парк Шевченка, головний вхід");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_scheduleClient.CreateVenuelessCalled);
            Assert.Equal(_actorId, _scheduleClient.LastCreatedByActorId!.Value.Value);
            Assert.Equal("Ранкова практика в парку", _scheduleClient.LastTitle);
            Assert.Equal("Парк Шевченка, головний вхід", _scheduleClient.LastLocation);
            Assert.Equal("Hatha", _scheduleClient.LastDiscipline);
            Assert.Null(_scheduleClient.LastGeoLocation);
            Assert.Equal(10, _scheduleClient.LastCapacity);
        });
    }

    private static FlowSegmented FormatSegment(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
        => cut.FindComponents<FlowSegmented>().First(c => c.Instance.Items.Contains("Online")).Instance;

    private static void ChooseFormat(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, int index)
        => cut.InvokeAsync(() => FormatSegment(cut).ActiveIndexChanged.InvokeAsync(index)).GetAwaiter().GetResult();

    // #6978 / DEC-163 — online without a studio: the link replaces the address, and neither an address nor a pin is sent.
    [Fact]
    public void Online_SwapsTheAddressForTheLink_AndSavesWithNoAddressOrPin()
    {
        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".op-static-value")));
        SetTitle(cut, "Практика онлайн");
        cut.Find("[name=event-location]").Change("Парк Шевченка");

        ChooseFormat(cut, 1);

        Assert.Contains("cve-ac-hidden", cut.Find(".cve-ac").ClassList);
        cut.Find("[name=event-meeting-link]").Change("https://meet.example.com/room");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(ClassFormat.Online, _scheduleClient.LastFormat);
            Assert.Equal("https://meet.example.com/room", _scheduleClient.LastMeetingLink);
            Assert.Null(_scheduleClient.LastLocation);
            Assert.Null(_scheduleClient.LastGeoLocation);
        });
    }

    [Fact]
    public void Online_WithNoLink_SaysSo_AndCreatesNothing()
    {
        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".op-static-value")));
        SetTitle(cut, "Практика онлайн");
        ChooseFormat(cut, 1);

        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Contains("Add the room link", cut.Find("[role=status]").TextContent));
        Assert.False(_scheduleClient.CreateVenuelessCalled);
    }

    // Back to «Офлайн» the typed address is still there and is what is sent: nothing was thrown away.
    [Fact]
    public void SwitchingBackToInPerson_KeepsTheTypedAddress_AndSendsNoLink()
    {
        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".op-static-value")));
        SetTitle(cut, "Практика");
        cut.Find("[name=event-location]").Change("Парк Шевченка");
        ChooseFormat(cut, 1);
        cut.Find("[name=event-meeting-link]").Change("https://meet.example.com/room");

        ChooseFormat(cut, 0);
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(ClassFormat.InPerson, _scheduleClient.LastFormat);
            Assert.Null(_scheduleClient.LastMeetingLink);
            Assert.Equal("Парк Шевченка", _scheduleClient.LastLocation);
        });
    }

    // The Pro gate is the handler's: a refusal keeps the form open and offers the way to Pro, /pricing (no studio).
    [Fact]
    public void Online_WithoutPro_ShowsTheRefusal_AndALinkToPricing()
    {
        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
        _scheduleClient.CreateFailure = new InvalidOperationException(FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Platform.QuotaExceededOnlineClasses);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".op-static-value")));
        SetTitle(cut, "Практика онлайн");
        ChooseFormat(cut, 1);
        cut.Find("[name=event-meeting-link]").Change("https://meet.example.com/room");

        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Equal("/practitioner/settings/billing/plans", cut.Find("[role=status] a.flow-btn-link").GetAttribute("href")));
    }

    // #6957 / DEC-165 — the teacher's default format and room link pre-fill a CREATE. A pre-fill, not a rule:
    // the values are ordinary form state, and a failed read leaves the form exactly as it was.
    private void TeacherDefaults(FlowOS.Web.Scheduling.ClassDefaults defaults)
    {
        var client = NSubstitute.Substitute.For<FlowOS.Web.Scheduling.IClassDefaultsClient>();
        client.GetForTeacherAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(defaults);
        Services.AddSingleton(client);
    }

    [Fact]
    public void TeacherDefaultOnline_OpensOnlineWithTheSavedLink_AndCreatesWithIt()
    {
        TeacherDefaults(new FlowOS.Web.Scheduling.ClassDefaults(ClassFormat.Online, "https://meet.example.com/my-room"));
        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".op-static-value")));

        Assert.Equal("https://meet.example.com/my-room", cut.Find("[name=event-meeting-link]").GetAttribute("value"));
        SetTitle(cut, "Практика онлайн");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(ClassFormat.Online, _scheduleClient.LastFormat);
            Assert.Equal("https://meet.example.com/my-room", _scheduleClient.LastMeetingLink);
        });
    }

    // A saved room under an in-person default is offered, never applied silently.
    [Fact]
    public void SavedLinkUnderAnInPersonDefault_StaysInPerson_AndIsWaitingWhenOnlineIsChosen()
    {
        TeacherDefaults(new FlowOS.Web.Scheduling.ClassDefaults(null, "https://meet.example.com/my-room"));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[name=event-location]")));

        Assert.Empty(cut.FindAll("[name=event-meeting-link]"));
        ChooseFormat(cut, 1);

        Assert.Equal("https://meet.example.com/my-room", cut.Find("[name=event-meeting-link]").GetAttribute("value"));
    }

    [Fact]
    public void AFailedDefaultsRead_LeavesTheFormAsItWas()
    {
        var client = NSubstitute.Substitute.For<FlowOS.Web.Scheduling.IClassDefaultsClient>();
        client.GetForTeacherAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns<Task<FlowOS.Web.Scheduling.ClassDefaults>>(_ => throw new InvalidOperationException("boom"));
        Services.AddSingleton(client);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[name=event-location]")));
        Assert.Empty(cut.FindAll("[name=event-meeting-link]"));
    }

    // DEC-171 — a one-seat session may be online: it keeps its single seat, sends the link and no address.
    [Fact]
    public async Task ChoosingOnline_ThenIndividual_SavesOnline_WithTheLinkAndNoAddress()
    {
        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".op-static-value")));
        SetTitle(cut, "Сесія");
        ChooseFormat(cut, 1);
        cut.Find("[name=event-meeting-link]").Change("https://meet.example.com/room");

        var typePicker = cut.FindComponents<OptionPicker<string>>().First(c => c.Instance.Name == "event-type");
        await cut.InvokeAsync(() => typePicker.Instance.ValueChanged.InvokeAsync("individual"));
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(ScheduleEventType.Individual, _scheduleClient.LastEventType);
            Assert.Equal(ClassFormat.Online, _scheduleClient.LastFormat);
            Assert.Equal("https://meet.example.com/room", _scheduleClient.LastMeetingLink);
            Assert.Null(_scheduleClient.LastLocation);
        });
    }

    [Fact]
    public void AnIndividualSession_OffersTheFormatChoice()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("/practitioner/events/new?type=individual");

        var cut = RenderPage();

        Assert.Contains(cut.FindComponents<FlowSegmented>(), c => c.Instance.Items.Contains("Online"));
    }

    // #6577 — /practitioner/schedule is the studio-collaboration calendar and is empty for a studio-less
    // teacher, so a saved event must land where it is listed.
    [Fact]
    public void Save_NavigatesToTheOwnCalendar_NotTheStudioSchedule()
    {
        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".op-static-value")));
        SetTitle(cut, "Ранкова практика в парку");
        cut.Find("[name=event-location]").Change("Парк Шевченка, головний вхід");
        cut.Find("form").Submit();

        // #8849 / D52-C8 — it lands on the calendar at the class's date, with the class named so it is highlighted.
        cut.WaitForAssertion(() =>
        {
            var landed = new Uri(Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().Uri);
            Assert.Equal("/calendar", landed.AbsolutePath);
            Assert.Contains("date=", landed.Query);
            Assert.Contains("created=", landed.Query);
        });
    }

    [Fact]
    public void Save_WithNoDiscipline_ShowsMessage_AndDoesNotCallCreate()
    {
        var cut = RenderPage();

        cut.Find("[name=event-location]").Change("Парк Шевченка");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.False(_scheduleClient.CreateVenuelessCalled);
            Assert.NotEmpty(cut.FindAll("[role=status]"));
        });
    }

    [Fact]
    public void Save_WithNoDiscipline_RendersTheMessageInTheDefinedErrorStyle()
    {
        var cut = RenderPage();

        cut.Find("[name=event-location]").Change("Парк Шевченка");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            var message = cut.Find("[role=status]");
            Assert.Contains("flow-inline-message-error", message.ClassName);
            Assert.DoesNotContain("flow-msg-", message.ClassName);
        });
    }

    // #6650 — Тривалість drives Кінець (Start + duration), the studio form's block: moving Початок keeps the
    // same duration, and the «до HH:MM» hint follows it.
    [Fact]
    public void DurationChip_DrivesTheEnd_AndStartMovingKeepsTheDuration()
    {
        var cut = RenderPage();

        TimeFieldTestHelper.PickTime(cut, "event-start", "09", "00");
        ClickDurationChip(cut, "90");
        Assert.Contains("until 10:30", cut.Markup);

        TimeFieldTestHelper.PickHour(cut, "event-start", "14");
        Assert.Contains("until 15:30", cut.Markup);
    }

    // The raw Кінець picker is not part of the form until asked for («змінити вручну»).
    [Fact]
    public void RawEndPicker_IsHiddenUntilTheManualOverrideIsChosen()
    {
        var cut = RenderPage();

        var triggersBefore = cut.FindAll("button.dtf-trigger").Count;
        cut.FindAll("button").First(b => b.TextContent.Contains("change manually", StringComparison.OrdinalIgnoreCase)).Click();
        Assert.Equal(triggersBefore + 1, cut.FindAll("button.dtf-trigger").Count);
    }

    // #6650 — the map picker is a trailing icon ON the address line, not a row beneath it.
    [Fact]
    public void MapPickerTrigger_SitsOnTheAddressLine()
    {
        var cut = RenderPage();

        var line = cut.Find("[name=event-location]").ParentElement!;
        Assert.NotNull(line.QuerySelector(".lf-trailing .amp-trigger--icon"));
        Assert.Single(cut.FindAll(".amp-trigger"));
    }

    // #6650 — the header is the event's name, composed from Дисципліна; the separate «Назва» field is gone.
    [Fact]
    public void HeaderIsTheName_ComposedFromTheDiscipline_WithNoSeparateNameField()
    {
        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal("Hatha", TitleValue(cut)));
        Assert.Empty(cut.FindAll("[name=event-title]"));
        Assert.Equal("New event", cut.Find(".flow-create-sub").TextContent.Trim());
    }

    // TS-001 §3 N1 — Тривалість is an `.opt-inline`/`.opt-chip` row; "90 хв" reads "90 min" under the English
    // resx this suite runs against.
    private static void ClickDurationChip(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string minutes)
        => cut.FindAll(".etf-duration .opt-chip").First(c => c.TextContent.Contains($"{minutes} min")).Click();

    private static string TitleValue(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
        => cut.Find("h1.flow-create-title").TextContent.Trim();

    // The name is set through the header's own pencil, the interaction that replaced the «Назва» field (#5606).
    private static void SetTitle(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string value)
    {
        cut.Find("button.flow-create-title-edit").Click();
        cut.Find("input.flow-create-title-input").Input(value);
        cut.Find("input.flow-create-title-input").KeyDown("Enter");
    }

    // #6506 — the address field grows a suggestion menu (StudioSettingsBody's own street-address
    // mechanism, geo-suggest.js/places-autocomplete.js) and a map picker (AddressMapPicker). Same
    // provider-neutral seam StudioSettingsPageTests already exercises for that mechanism; Photon (the
    // keyless default) is enough to cover the behaviour, which does not depend on which provider answers.
    [Fact]
    public async Task SelectingASuggestion_SetsLocationText_AndCapturesCoordinates()
    {
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Geo:SuggestionProvider"] = "photon" })
            .Build());
        JSInterop.Mode = JSRuntimeMode.Loose;
        var module = JSInterop.SetupModule("./js/geo-suggest.js");
        module.Setup<CreateVenuelessEventPage.ResolvedPlace?>("resolve", _ => true)
            .SetResult(new CreateVenuelessEventPage.ResolvedPlace("вул. Тестова, 1", "Київ", 50.45, 30.52));

        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
        var cut = RenderPage();
        var page = cut.FindComponent<CreateVenuelessEventPage>();

        await page.InvokeAsync(() => page.Instance.OnSuggestions([
            new CreateVenuelessEventPage.PlaceSuggestion("photon-0", "вул. Тестова, 1", "Київ, Україна")
        ]));
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll(".cve-opt")));
        page.Find(".cve-opt").Click();

        SetTitle(cut, "Ранкова практика");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_scheduleClient.CreateVenuelessCalled);
            Assert.Equal("вул. Тестова, 1, Київ", _scheduleClient.LastLocation);
            Assert.Equal(new GeoCoordinates(50.45, 30.52), _scheduleClient.LastGeoLocation);
        });
    }

    [Fact]
    public async Task TypingAddressByHand_AfterASuggestionPick_ClearsCapturedCoordinates()
    {
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Geo:SuggestionProvider"] = "photon" })
            .Build());
        JSInterop.Mode = JSRuntimeMode.Loose;
        var module = JSInterop.SetupModule("./js/geo-suggest.js");
        module.Setup<CreateVenuelessEventPage.ResolvedPlace?>("resolve", _ => true)
            .SetResult(new CreateVenuelessEventPage.ResolvedPlace("вул. Тестова, 1", "Київ", 50.45, 30.52));

        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
        var cut = RenderPage();
        var page = cut.FindComponent<CreateVenuelessEventPage>();

        await page.InvokeAsync(() => page.Instance.OnSuggestions([
            new CreateVenuelessEventPage.PlaceSuggestion("photon-0", "вул. Тестова, 1", "Київ, Україна")
        ]));
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll(".cve-opt")));
        page.Find(".cve-opt").Click();

        SetTitle(cut, "Ранкова практика");
        // Editing the text by hand afterwards must drop the coordinate the suggestion captured — it no
        // longer describes the place that pin was taken for (same rule as StudioSettingsBody's own row).
        cut.Find("[name=event-location]").Change("Інша адреса вручну");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_scheduleClient.CreateVenuelessCalled);
            Assert.Equal("Інша адреса вручну", _scheduleClient.LastLocation);
            Assert.Null(_scheduleClient.LastGeoLocation);
        });
    }

    [Fact]
    public async Task MapPicker_ConfirmedPosition_FlowsToSaveAsGeoLocation()
    {
        // AutocompleteEnabled defaults true for Photon even with no config at all (its base-URL fallback
        // is never blank — see the property), so OnAfterRenderAsync always attempts the geo-suggest.js
        // import; under bUnit's default Strict JSInterop mode an unconfigured import throws every render.
        // The map picker itself needs none of this — it is set up only so that unrelated import does not
        // spin retrying in the background of a test about a different mechanism.
        JSInterop.Mode = JSRuntimeMode.Loose;
        JSInterop.SetupModule("./js/geo-suggest.js");

        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
        var cut = RenderPage();
        var picker = cut.FindComponent<AddressMapPicker>();

        SetTitle(cut, "Пленер");
        // Типing the address FIRST, then picking on the map — the reverse order would clear the just-typed
        // text's own coordinate-less state right back to null (OnLocationField's own rule, asserted by the
        // sibling TypingAddressByHand test).
        cut.Find("[name=event-location]").Change("Парк");
        await cut.InvokeAsync(() => picker.Instance.ValueChanged.InvokeAsync(new GeoCoordinates(48.5, 22.3)));
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_scheduleClient.CreateVenuelessCalled);
            Assert.Equal(new GeoCoordinates(48.5, 22.3), _scheduleClient.LastGeoLocation);
            // The map pick refines the COORDINATE only — it never rewrites the typed Адреса text.
            Assert.Equal("Парк", _scheduleClient.LastLocation);
        });
    }

    private static PractitionerProfileDto MakeProfile(IReadOnlyList<(string Name, string Category)> disciplines) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Test Practitioner",
            "test-practitioner",
            "Active",
            [.. disciplines.Select(d => new DisciplineDto(d.Name, d.Category, "Fire"))],
            [],
            null,
            null,
            DateTimeOffset.UtcNow);

    // #6551 — the calendar's «Додати подію» hands a studio-less teacher this form with ?date=; the page keeps
    // its default time of day and moves to the picked day, as /admin/schedule/new does.
    [Fact]
    public void CalendarDate_MovesTheDate_KeepingTheTimeOfDay()
    {
        var day = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(9));
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>()
            .NavigateTo($"/practitioner/events/new?date={day:yyyy-MM-dd}");

        var cut = RenderPage();

        var shown = cut.Find(".dtf-value").TextContent;
        Assert.Contains(day.Day.ToString(), shown);
        // The time of day is kept: End is still Start + the default hour.
        Assert.Contains("until", cut.Find(".etf-duration-hint").TextContent);
    }

    // ── #6766 — «Індивідуальне»: one seat, an optional named student, a prefill from the URL.
    private void SaveWithTitleAndPlace(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".op-static-value")));
        SetTitle(cut, "Індивідуальна практика");
        cut.Find("[name=event-location]").Change("Парк Шевченка, головний вхід");
        cut.Find("form").Submit();
    }

    [Fact]
    public void ChoosingIndividual_LocksCapacityAtOne_AndSavesAnOpenOneSeatSession()
    {
        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
        var cut = RenderPage();

        cut.FindAll(".op-field .opt-chip").First(c => c.TextContent.Contains("Individual")).Click();

        var capacity = cut.Find("[name=event-capacity]");
        Assert.True(capacity.HasAttribute("disabled"));
        Assert.Equal("1", capacity.GetAttribute("value"));

        SaveWithTitleAndPlace(cut);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(ScheduleEventType.Individual, _scheduleClient.LastEventType);
            Assert.Equal(1, _scheduleClient.LastCapacity);
            Assert.False(_scheduleClient.LastByInvitation);
            Assert.Null(_bookingClient.LastActorId);
        });
    }

    [Fact]
    public void SwitchingBackToClass_RestoresTheTypedCapacity()
    {
        var cut = RenderPage();
        cut.Find("[name=event-capacity]").Change("14");

        cut.FindAll(".op-field .opt-chip").First(c => c.TextContent.Contains("Individual")).Click();
        cut.FindAll(".op-field .opt-chip").First(c => c.TextContent.Contains("Class")).Click();

        var capacity = cut.Find("[name=event-capacity]");
        Assert.False(capacity.HasAttribute("disabled"));
        Assert.Equal("14", capacity.GetAttribute("value"));
    }

    [Fact]
    public void StudentPrefill_ShowsTheNamedStudent_AndTheRequestedTime_AsPrefilled()
    {
        var student = Guid.NewGuid();
        _studentClient.Profile = new StudentProfileDto(Guid.NewGuid(), student, "Олена Коваль", "Active", [], false, null, DateTimeOffset.UtcNow);
        var day = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(9));
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"/practitioner/events/new?type=individual&student={student}&date={day:yyyy-MM-dd}&time=18:30");

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Олена Коваль", cut.Find("[name=event-student]").GetAttribute("value"));
            Assert.Contains("Олена Коваль", cut.Find(".ctxbadge").TextContent);
        });
        Assert.Equal(day.Day.ToString(), cut.Find(".dtf-value").TextContent.Split(' ', StringSplitOptions.RemoveEmptyEntries).First(t => char.IsDigit(t[0])));
        Assert.Equal("18:30", cut.Find("#event-start").TextContent.Trim());
    }

    [Fact]
    public void SavingWithANamedStudent_CreatesAByInvitationSlot_AndBooksThatStudent()
    {
        var student = Guid.NewGuid();
        _studentClient.Profile = new StudentProfileDto(Guid.NewGuid(), student, "Олена Коваль", "Active", [], false, null, DateTimeOffset.UtcNow);
        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"/practitioner/events/new?student={student}");

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[name=event-student]")));
        SaveWithTitleAndPlace(cut);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(ScheduleEventType.Individual, _scheduleClient.LastEventType);
            Assert.True(_scheduleClient.LastByInvitation);
            Assert.Equal(1, _scheduleClient.LastCapacity);
            Assert.Equal(student, _bookingClient.LastActorId!.Value.Value);
            Assert.Equal(_scheduleClient.LastSlotId, _bookingClient.LastSlotId);
        });
    }

    [Fact]
    public void AStudentWithNoProfile_NamedByTheTeachersOwnRequest_IsStillBooked()
    {
        var student = Guid.NewGuid();
        var request = Guid.NewGuid();
        _interestClient.RequestStudents[(_actorId, request)] = new PlatformActorId(student);
        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"/practitioner/events/new?type=individual&student={student}&interest={request}");

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[name=event-student]")));
        SaveWithTitleAndPlace(cut);

        cut.WaitForAssertion(() =>
        {
            Assert.True(_scheduleClient.LastByInvitation);
            Assert.Equal(student, _bookingClient.LastActorId!.Value.Value);
            Assert.Equal(_scheduleClient.LastSlotId, _bookingClient.LastSlotId);
            Assert.Equal(request, _interestClient.LinkedRequestId);
        });
    }

    [Fact]
    public void AStudentWithNoProfile_WhoseIdIsNotTheRequestsStudent_IsNotBooked()
    {
        var request = Guid.NewGuid();
        _interestClient.RequestStudents[(_actorId, request)] = new PlatformActorId(Guid.NewGuid());
        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"/practitioner/events/new?type=individual&student={Guid.NewGuid()}&interest={request}");

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[name=event-capacity]")));
        SaveWithTitleAndPlace(cut);

        cut.WaitForAssertion(() => Assert.NotEqual(Guid.Empty, _scheduleClient.LastSlotId));
        Assert.Empty(cut.FindAll("[name=event-student]"));
        Assert.Null(_bookingClient.LastActorId);
    }

    [Fact]
    public void AStudentWithNoProfile_AndARequestOfAnotherTeacher_IsNotBooked()
    {
        var student = Guid.NewGuid();
        var request = Guid.NewGuid();
        _interestClient.RequestStudents[(Guid.NewGuid(), request)] = new PlatformActorId(student);
        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"/practitioner/events/new?type=individual&student={student}&interest={request}");

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[name=event-capacity]")));
        SaveWithTitleAndPlace(cut);

        cut.WaitForAssertion(() => Assert.NotEqual(Guid.Empty, _scheduleClient.LastSlotId));
        Assert.Null(_bookingClient.LastActorId);
    }

    [Fact]
    public void WhenTheStudentCannotBeBooked_TheFormStaysAndSaysSo()
    {
        var student = Guid.NewGuid();
        _studentClient.Profile = new StudentProfileDto(Guid.NewGuid(), student, "Олена Коваль", "Active", [], false, null, DateTimeOffset.UtcNow);
        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
        _bookingClient.Failure = new InvalidOperationException("booking.class_is_full");
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"/practitioner/events/new?student={student}");

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[name=event-student]")));
        SaveWithTitleAndPlace(cut);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("could not be booked", cut.Find("[role=status]").TextContent);
            Assert.DoesNotContain("/calendar", Services.GetRequiredService<NavigationManager>().Uri);
        });
    }

    // #6769 — a session saved from an acknowledged request is recorded on that request, once the student is booked.
    [Fact]
    public void SavingFromAnAcknowledgedRequest_LinksTheSavedSlotToIt()
    {
        var student = Guid.NewGuid();
        var request = Guid.NewGuid();
        _studentClient.Profile = new StudentProfileDto(Guid.NewGuid(), student, "Олена Коваль", "Active", [], false, null, DateTimeOffset.UtcNow);
        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"/practitioner/events/new?type=individual&student={student}&interest={request}");

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[name=event-student]")));
        SaveWithTitleAndPlace(cut);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(request, _interestClient.LinkedRequestId);
            Assert.Equal(_scheduleClient.LastSlotId, _interestClient.LinkedSessionId);
            Assert.Equal(_actorId, _interestClient.LinkedBy!.Value.Value);
        });
    }

    // A group request opens «Заняття» with no named student, and the slot is linked all the same.
    [Fact]
    public void SavingAGroupClassFromARequest_LinksItToo()
    {
        var request = Guid.NewGuid();
        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"/practitioner/events/new?type=class&interest={request}");

        var cut = RenderPage();
        SaveWithTitleAndPlace(cut);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(ScheduleEventType.Class, _scheduleClient.LastEventType);
            Assert.Equal(request, _interestClient.LinkedRequestId);
        });
    }

    // #12375 (gap 1.5, D52-X63) — the discipline the request asks for is already chosen in the form.
    [Theory]
    [InlineData("Hatha", "Hatha")]
    [InlineData("hatha", "Hatha")]
    public void ARequestsDiscipline_IsChosenInTheForm(string inUrl, string expected)
    {
        _practitionerClient.OwnProfile = MakeProfile([("Ashtanga Mysore", "Fire"), ("Hatha", "Water")]);
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"/practitioner/events/new?type=class&discipline={inUrl}&interest={Guid.NewGuid()}");

        var cut = RenderPage();
        // Two declared disciplines draw a picker, not the static value SaveWithTitleAndPlace waits for.
        SetTitle(cut, "Практика");
        cut.Find("[name=event-location]").Change("Парк Шевченка, головний вхід");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Equal(expected, _scheduleClient.LastDiscipline));
    }

    // A discipline the teacher does not declare is left alone: their only declared one stays chosen.
    [Fact]
    public void ADisciplineTheTeacherDoesNotDeclare_IsNotChosen()
    {
        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"/practitioner/events/new?type=class&discipline=Ashtanga%20Mysore&interest={Guid.NewGuid()}");

        var cut = RenderPage();
        SaveWithTitleAndPlace(cut);

        cut.WaitForAssertion(() => Assert.Equal("Hatha", _scheduleClient.LastDiscipline));
    }

    // The control: no `interest` in the URL, nothing is linked — an ordinary save is unchanged.
    [Fact]
    public void SavingWithNoRequest_LinksNothing()
    {
        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
        var cut = RenderPage();

        SaveWithTitleAndPlace(cut);

        cut.WaitForAssertion(() => Assert.NotEqual(Guid.Empty, _scheduleClient.LastSlotId));
        Assert.Null(_interestClient.LinkedRequestId);
    }

    // A link the domain refuses never rolls the slot back: the form stays and says why.
    [Fact]
    public void WhenTheLinkIsRefused_TheFormStaysAndSaysSo()
    {
        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
        _interestClient.Failure = new InvalidOperationException("relationships.interest_request_not_found");
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"/practitioner/events/new?type=class&interest={Guid.NewGuid()}");

        var cut = RenderPage();
        SaveWithTitleAndPlace(cut);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("could not be linked", cut.Find("[role=status]").TextContent);
            Assert.DoesNotContain("/calendar", Services.GetRequiredService<NavigationManager>().Uri);
        });
    }

    // The form stays open when the link fails, so a second Save is expected: it must finish the SAME slot,
    // not create another one.
    [Fact]
    public void RetryingAfterARefusedLink_FinishesTheSameSlot_NeverCreatingASecond()
    {
        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
        _interestClient.Failure = new InvalidOperationException("relationships.interest_request_not_found");
        var request = Guid.NewGuid();
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"/practitioner/events/new?type=class&interest={request}");
        var cut = RenderPage();
        SaveWithTitleAndPlace(cut);
        cut.WaitForAssertion(() => Assert.Contains("could not be linked", cut.Find("[role=status]").TextContent));
        var firstSlot = _scheduleClient.LastSlotId;
        var creates = _scheduleClient.CreateCalls;

        _interestClient.Failure = null;
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Equal(firstSlot, _interestClient.LinkedSessionId));
        Assert.Equal(creates, _scheduleClient.CreateCalls);
    }

    [Fact]
    public void AnActorWithNoStudentProfile_IsNotNamed_AndTheSessionStaysOpen()
    {
        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"/practitioner/events/new?type=individual&student={Guid.NewGuid()}");

        var cut = RenderPage();
        SaveWithTitleAndPlace(cut);

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll("[name=event-student]"));
            Assert.False(_scheduleClient.LastByInvitation);
            Assert.Null(_bookingClient.LastActorId);
        });
    }

    // ── #6608 — «Дублювати»: /practitioner/events/new?from=<SlotId> opens this form filled from a class the
    // practitioner owns. The address AND its pin come along (a one-off class is usually repeated in the same
    // place); the date does not; and nothing exists until Save.
    [Fact]
    public void CloneFrom_FillsTheForm_CarriesAddressAndPin_LeavesTheDateBlank_AndCreatesNothing()
    {
        var id = Guid.NewGuid();
        var start = new DateTimeOffset(2020, 1, 6, 16, 30, 0, TimeSpan.Zero);
        _scheduleClient.SlotForEdit = new SlotEditDto(id, "Ранкова йога в парку", start, start.AddMinutes(90), 14, null, "Hatha", 15000,
            "BookingOpen", "Бережіть килимок", Location: "Шевченка 1, Київ", GeoLocation: GeoCoordinates.Create(50.45, 30.52));
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>()
            .NavigateTo($"/practitioner/events/new?from={id}");

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal("Ранкова йога в парку", TitleValue(cut)));
        Assert.Equal("Шевченка 1, Київ", cut.Find("[name=event-location]").GetAttribute("value"));
        Assert.Contains("copy · Ранкова йога в парку", cut.Find(".ctxbadge").TextContent);
        Assert.Equal("Select a date", cut.Find(".dtf-value").TextContent.Trim());
        Assert.Equal(id, _scheduleClient.LastEditSourceId);
        Assert.False(_scheduleClient.CreateVenuelessCalled);

        // With no date chosen the save is refused: nothing is created, however complete the rest of the form is.
        cut.Find("form").Submit();
        Assert.False(_scheduleClient.CreateVenuelessCalled);

        // Choosing a start derives the end from the ORIGINAL's length (90 min here), not the form's one-hour default…
        PickAnyDate(cut);
        TimeFieldTestHelper.PickTime(cut, "event-start", "18", "00");
        Assert.Contains("until 19:30", cut.Markup);

        // …and saving the clone then creates a NEW slot with the carried pin — the copy exists only now.
        cut.Find("form").Submit();
        cut.WaitForAssertion(() => Assert.True(_scheduleClient.CreateVenuelessCalled));
        Assert.Equal(GeoCoordinates.Create(50.45, 30.52), _scheduleClient.LastGeoLocation);
        Assert.Equal("Шевченка 1, Київ", _scheduleClient.LastLocation);
        Assert.Equal(14, _scheduleClient.LastCapacity);
        Assert.Equal(15000, _scheduleClient.LastPriceKopecks);
    }

    // #11698 — the stored place of a class in a rented hall is the hall's name, held by the rental: a copy made on this form must not claim it as a typed address.
    [Fact]
    public void CloneFrom_AClassInARentedHall_CarriesNoPlace_AndEverythingElse()
    {
        var id = Guid.NewGuid();
        var hall = Guid.NewGuid();
        var start = new DateTimeOffset(2020, 1, 6, 16, 30, 0, TimeSpan.Zero);
        _scheduleClient.SlotForEdit = new SlotEditDto(id, "Ранкова йога в залі", start, start.AddMinutes(60), 12, hall, "Hatha", 15000,
            "Cancelled", Location: "Камерний зал", GeoLocation: GeoCoordinates.Create(50.45, 30.52), RentedStudioId: Guid.NewGuid(), RentedHallId: hall);
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>()
            .NavigateTo($"/practitioner/events/new?from={id}");

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal("Ранкова йога в залі", TitleValue(cut)));
        Assert.Equal("12", cut.Find("[name=event-capacity]").GetAttribute("value"));
        Assert.True(string.IsNullOrEmpty(cut.Find("[name=event-location]").GetAttribute("value")));
    }

    // A source discipline the picker cannot offer (the practitioner no longer declares it) must not be carried
    // into the model unseen: the field opens unselected and the save is refused until they choose one.
    [Fact]
    public void CloneFrom_ADisciplineOutsideTheOptions_IsNotCarried_AndTheSaveIsRefused()
    {
        var id = Guid.NewGuid();
        var start = new DateTimeOffset(2020, 1, 6, 16, 30, 0, TimeSpan.Zero);
        _scheduleClient.SlotForEdit = new SlotEditDto(id, "Ранкова йога", start, start.AddHours(1), 14, null, "Retired discipline", null,
            "BookingOpen", Location: "Шевченка 1, Київ");
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>()
            .NavigateTo($"/practitioner/events/new?from={id}");

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal("Ранкова йога", TitleValue(cut)));
        PickAnyDate(cut);
        cut.Find("form").Submit();

        Assert.False(_scheduleClient.CreateVenuelessCalled);
    }

    // The read collapses "doesn't exist" and "isn't yours" into null, so a clone link can never surface
    // another practitioner's class: the form simply stays the ordinary empty one.
    [Fact]
    public void CloneFrom_AnUnknownOrForeignSlot_LeavesTheOrdinaryEmptyForm()
    {
        _scheduleClient.SlotForEdit = null;
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>()
            .NavigateTo($"/practitioner/events/new?from={Guid.NewGuid()}");

        var cut = RenderPage();

        Assert.NotEmpty(cut.FindAll("h1.flow-create-title"));
        Assert.Equal(string.Empty, TitleValue(cut));
        Assert.Empty(cut.FindAll(".ctxbadge"));
    }

    // Дата is a calendar popup with no native input: open it and press the last selectable day of the month
    // shown. Which day is irrelevant to what these tests assert — that one was chosen at all.
    private static void PickAnyDate(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        cut.Find("button.dtf-trigger").Click();
        cut.FindAll("button.dtf-day:not([disabled]):not(.dtf-day--other)").Last().Click();
    }

    // #12409 — online is open without Pro: the server allows one a week (DEC-222), so the form never locks the segment. The indicator «Ліміт» says what is left.
    [Fact]
    public void WithoutPro_AFreeWeek_LeavesOnlineOpen_ShowsTheLimit_AndSaves()
    {
        _quotaClient.Answer = new OnlineWeekQuota(1, true, new DateOnly(2099, 1, 5));
        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".op-static-value")));
        Assert.Empty(cut.FindAll(".seg-locked"));
        Assert.Empty(cut.FindAll(".wzq-btn")); // an offline class is not limited, so nothing is asked of the eye

        SetTitle(cut, "Практика онлайн");
        ChooseFormat(cut, 1);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".wzq-btn")));
        cut.Find("[name=event-meeting-link]").Change("https://meet.example.com/room");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.True(_scheduleClient.CreateVenuelessCalled));
        // The limit is the person's own: a venue-less class has no studio.
        Assert.All(_quotaClient.Asked, asked => Assert.Equal((null, _actorId), (asked.Tenant, asked.Actor!.Value.Value)));
    }

    // D17-Q4 — a taken week turns the save key into «Активувати Pro», which leads to the practitioner's own plans.
    [Fact]
    public async Task WithoutPro_ATakenWeek_TurnsTheSaveKeyIntoActivatePro()
    {
        _quotaClient.Answer = new OnlineWeekQuota(1, false, new DateOnly(2099, 1, 5), 1);
        var cut = RenderPage();
        var panel = cut.FindComponent<FlowCreatePanel>();
        var save = panel.Instance.SaveLabel;

        ChooseFormat(cut, 1);

        cut.WaitForAssertion(() => Assert.NotEqual(save, panel.Instance.SaveLabel));
        Assert.Contains("Pro", panel.Instance.SaveLabel);
        await cut.InvokeAsync(() => panel.Instance.OnSave.InvokeAsync());
        Assert.EndsWith("/practitioner/settings/billing/plans", Services.GetRequiredService<NavigationManager>().Uri);
        Assert.False(_scheduleClient.CreateVenuelessCalled);

        ChooseFormat(cut, 0);
        cut.WaitForAssertion(() => Assert.Equal(save, panel.Instance.SaveLabel));
    }

    // #12419 — the trip to the plans keeps what was typed: the same address, opened again in the same circuit, is filled as it was left. Once.
    [Fact]
    public async Task ActivatePro_KeepsWhatWasTyped_ForTheSameAddressOnce()
    {
        _quotaClient.Answer = new OnlineWeekQuota(1, false, new DateOnly(2099, 1, 5), 1);
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/practitioner/events/new");
        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".op-static-value")));
        var empty = TitleValue(cut);
        SetTitle(cut, "Вечірня практика");
        cut.Find("[name=event-price]").Change("350");
        cut.Find("[name=event-capacity]").Change("7");
        cut.Find("[name=event-description]").Change("Принесіть килимок");
        ChooseFormat(cut, 1);
        cut.Find("[name=event-meeting-link]").Change("https://meet.example.com/room");

        await cut.InvokeAsync(() => cut.FindComponent<FlowCreatePanel>().Instance.OnSave.InvokeAsync());
        Assert.EndsWith("/practitioner/settings/billing/plans", nav.Uri);
        nav.NavigateTo("/practitioner/events/new");
        var back = RenderPage();

        back.WaitForAssertion(() => Assert.Equal("Вечірня практика", TitleValue(back)));
        Assert.Equal("350", back.Find("[name=event-price]").GetAttribute("value"));
        Assert.Equal("7", back.Find("[name=event-capacity]").GetAttribute("value"));
        Assert.Contains("Принесіть килимок", back.Find("[name=event-description]").OuterHtml);
        Assert.Equal("https://meet.example.com/room", back.Find("[name=event-meeting-link]").GetAttribute("value"));
        Assert.Contains("Pro", back.FindComponent<FlowCreatePanel>().Instance.SaveLabel);
        Assert.Equal(empty, TitleValue(RenderPage()));
    }

    // #12419 — another opening (a different tapped time, another student) starts clean.
    [Fact]
    public async Task ActivatePro_DoesNotCarryTheTextIntoAnotherOpening()
    {
        _quotaClient.Answer = new OnlineWeekQuota(1, false, new DateOnly(2099, 1, 5), 1);
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/practitioner/events/new");
        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".op-static-value")));
        SetTitle(cut, "Вечірня практика");
        ChooseFormat(cut, 1);
        await cut.InvokeAsync(() => cut.FindComponent<FlowCreatePanel>().Instance.OnSave.InvokeAsync());

        nav.NavigateTo("/practitioner/events/new?type=individual");

        Assert.NotEqual("Вечірня практика", TitleValue(RenderPage()));
    }

    // #7208 — Save reports EVERY missing required field at once, not one per attempt; the key stays live (#3650).
    [Fact]
    public void SavingAnEmptyForm_ReportsEveryMissingField_Together()
    {
        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water"), ("Yin", "Earth")]);
        var cut = RenderPage();

        cut.Find("form").Submit();

        var status = cut.Find("p[role=status]").TextContent;
        Assert.Contains("Give the event a title.", status);
        Assert.Contains("Add an address", status);
        Assert.Contains("Choose a discipline", status);
        Assert.False(_scheduleClient.CreateVenuelessCalled);
    }

    // #7170 — the shared group order: Формат now heads «Де та з ким», after the timing block.
    [Fact]
    public void FormatSegment_SitsAfterTheTimingBlock()
    {
        var cut = RenderPage();

        var markup = cut.Markup;
        Assert.True(markup.IndexOf("etf", StringComparison.Ordinal) < markup.IndexOf("seg-filled", StringComparison.Ordinal));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Practitioner"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Teacher),
            new Claim(FlowClaimTypes.PlatformActorId, _actorId.ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreateVenuelessEventPage>());
    }

    private sealed class FakeSessionInterestClient : ISessionInterestClient
    {
        public Guid? LinkedRequestId { get; private set; }
        public Guid? LinkedSessionId { get; private set; }
        public PlatformActorId? LinkedBy { get; private set; }
        public Exception? Failure { get; set; }
        public Dictionary<(Guid Practitioner, Guid Request), PlatformActorId> RequestStudents { get; } = [];

        public Task<PlatformActorId?> FindStudentOfOwnRequestAsync(PlatformActorId practitionerId, SessionInterestRequestId requestId, CancellationToken cancellationToken)
            => Task.FromResult(RequestStudents.TryGetValue((practitionerId.Value, requestId.Value), out var student) ? (PlatformActorId?)student : null);

        public Task LinkSessionAsync(PlatformActorId practitionerId, SessionInterestRequestId requestId, Guid sessionId, CancellationToken cancellationToken)
        {
            if (Failure is not null)
                throw Failure;

            LinkedBy = practitionerId;
            LinkedRequestId = requestId.Value;
            LinkedSessionId = sessionId;
            return Task.CompletedTask;
        }

        public Task<SessionInterestRequestId> RequestAsync(
            PlatformActorId studentId, PlatformActorId practitionerId, DateTimeOffset windowStartsAt, SessionFormat format, string? note,
            TenantId? studioHint, string? discipline, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<SessionInterestInboxRow>> GetInboxAsync(PlatformActorId practitionerId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<SessionInterestInboxRow>> GetOwnAsync(PlatformActorId studentId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task WithdrawAsync(PlatformActorId studentId, SessionInterestRequestId requestId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task AcknowledgeAsync(PlatformActorId practitionerId, SessionInterestRequestId requestId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task DeclineAsync(PlatformActorId practitionerId, SessionInterestRequestId requestId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class FakeVenuelessBookingClient : IVenuelessBookingClient
    {
        public PlatformActorId? LastActorId { get; private set; }
        public Guid LastSlotId { get; private set; }
        public int CreateCalls { get; private set; }
        public Exception? Failure { get; set; }

        public Task<VenuelessBookingDto> BookAsync(Guid slotId, PlatformActorId actorId, FlowOS.BuildingBlocks.Domain.Attribution.AttributionInfo? attribution, CancellationToken cancellationToken, FlowOS.Modules.Booking.Domain.ValueObjects.ConsentRecord? consent = null)
        {
            if (Failure is not null)
                throw Failure;

            LastActorId = actorId;
            LastSlotId = slotId;
            return Task.FromResult(new VenuelessBookingDto(Guid.NewGuid(), actorId.Value, slotId, "Confirmed", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        }
    }

    private sealed class FakeStudentClient : IStudentClient
    {
        public StudentProfileDto? Profile { get; set; }

        public Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(Profile is { } p && p.ActorId == actorId.Value ? p : null);
        public Task<StudentProfileDto> SetDisciplinePreferencesAsync(PlatformActorId actorId, string displayName, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<StudentProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class FakePractitionerClient : IPractitionerClient
    {
        public PractitionerProfileDto? OwnProfile { get; set; }

        public IReadOnlyList<DisciplineTaxonomyEntry> GetDisciplineTaxonomy() =>
        [
            new DisciplineTaxonomyEntry("Ashtanga Mysore", "Fire"),
            new DisciplineTaxonomyEntry("Hatha", "Water"),
        ];

        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(OwnProfile);

        public Task<PractitionerProfileDto> CreateProfileAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> ActivateProfileAsync(PractitionerProfileId profileId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetDisciplinesAsync(PractitionerProfileId profileId, IReadOnlyList<(string Name, string Category)> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> AddDisciplineAsync(PractitionerProfileId profileId, string name, string category, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> RemoveDisciplineAsync(PractitionerProfileId profileId, string name, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PublicPractitionerProfileDto?> GetPublicProfileBySlugAsync(string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task SetSlugAsync(PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<bool> IsSlugAvailableAsync(PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetPracticeSinceAsync(PlatformActorId actorId, int? year, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetSocialLinksAsync(PlatformActorId actorId, IReadOnlyDictionary<SocialNetwork, string?> links, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetBioAsync(PlatformActorId id, string? bio, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> ReorderGalleryAsync(PlatformActorId actorId, IReadOnlyList<string> itemRefs, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class FakeScheduleAdminClient : IScheduleAdminClient
    {
        public bool CreateVenuelessCalled { get; private set; }
        public PlatformActorId? LastCreatedByActorId { get; private set; }
        public string? LastTitle { get; private set; }
        public string? LastLocation { get; private set; }
        public GeoCoordinates? LastGeoLocation { get; private set; }
        public string? LastDiscipline { get; private set; }
        public int LastCapacity { get; private set; }
        public long? LastPriceKopecks { get; private set; }
        public string? LastDescription { get; private set; }
        public ScheduleEventType LastEventType { get; private set; }
        public bool LastByInvitation { get; private set; }
        public ClassFormat LastFormat { get; private set; }
        public string? LastMeetingLink { get; private set; }
        public Exception? CreateFailure { get; set; }
        public Guid LastSlotId { get; private set; }
        public int CreateCalls { get; private set; }

        public Task<IReadOnlyList<ScheduleSlotDto>> CreateVenuelessSeriesAsync(PlatformActorId createdByActorId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, FlowOS.Modules.Scheduling.Domain.ValueObjects.RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, string discipline, string? location, FlowOS.BuildingBlocks.Domain.Geo.GeoCoordinates? geoLocation, long? priceKopecks, string? description, CancellationToken ct, FlowOS.BuildingBlocks.Domain.Online.ClassFormat format = FlowOS.BuildingBlocks.Domain.Online.ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, IReadOnlyList<DateTimeOffset>? explicitStartsUtc = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, bool confidential = false) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> CreateVenuelessSlotAsync(PlatformActorId createdByActorId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, string discipline, string? location, GeoCoordinates? geoLocation, long? priceKopecks, string? description, CancellationToken cancellationToken, ScheduleEventType eventType = ScheduleEventType.Class, bool byInvitation = false, FlowOS.BuildingBlocks.Domain.Online.ClassFormat format = FlowOS.BuildingBlocks.Domain.Online.ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, bool confidential = false)
        {
            CreateVenuelessCalled = true;
            CreateCalls++;
            if (CreateFailure is not null)
                throw CreateFailure;
            LastFormat = format;
            LastMeetingLink = meetingLink;
            LastCreatedByActorId = createdByActorId;
            LastTitle = title;
            LastLocation = location;
            LastGeoLocation = geoLocation;
            LastDiscipline = discipline;
            LastCapacity = capacity;
            LastPriceKopecks = priceKopecks;
            LastDescription = description;
            LastEventType = eventType;
            LastByInvitation = byInvitation;
            LastSlotId = Guid.NewGuid();
            return Task.FromResult(new ScheduleSlotDto(LastSlotId, title, startUtc, endUtc, capacity, "BookingOpen"));
        }

        public Task<PagedResult<ScheduleSlotDto>> GetSlotsAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<HallDto>> GetHallsAsync(TenantId tenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<Guid> CreateSlotDraftAsync(TenantId? tenantId, string title, PlatformActorId? createdByActorId, DateTimeOffset? startUtc, DateTimeOffset? endUtc, int? capacity, string? discipline, Guid? hallId, Guid? instructorId, long? priceKopecks, string? description, ClassFormat format, string? meetingLink, CancellationToken cancellationToken, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, bool confidential = false, FlowOS.Modules.Scheduling.Domain.ValueObjects.PlannedLeasedHall? rentedHall = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> CreateSlotSeriesDraftAsync(TenantId? tenantId, string title, PlatformActorId? createdByActorId, DateTimeOffset startUtc, DateTimeOffset endUtc, RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, int? capacity, string? discipline, Guid? hallId, Guid? instructorId, long? priceKopecks, string? description, ClassFormat format, string? meetingLink, CancellationToken cancellationToken, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, IReadOnlyList<DateTimeOffset>? explicitStartsUtc = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, bool confidential = false) => throw new NotSupportedException();

        public Task<ScheduleSlotDto> CreateSlotAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, ScheduleEventType eventType = ScheduleEventType.Class, bool openForBooking = true, PlatformActorId? createdByActorId = null, bool byInvitation = false, ClassFormat format = ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, bool confidential = false)
            => throw new NotSupportedException();
        public Task<SlotEditDto?> GetSlotForEditAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public SlotEditDto? SlotForEdit { get; set; }
        public Guid? LastEditSourceId { get; private set; }

        public Task<SlotEditDto?> GetVenuelessSlotForEditAsync(PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken)
        {
            LastEditSourceId = slotId;
            return Task.FromResult(SlotForEdit);
        }
        public Task<ScheduleSlotDto> UpdateSlotAsync(TenantId tenantId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, ScheduleEventType? eventType = null, FlowOS.Modules.Scheduling.Application.Commands.MinBookingsEdit? minBookings = null, bool? confidential = null)
            => throw new NotSupportedException();
        public Task<SeriesEditResult> UpdateSlotSeriesAsync(TenantId tenantId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string? discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, FlowOS.Modules.Scheduling.Application.Commands.MinBookingsEdit? minBookings = null, bool? confidential = null) => throw new NotSupportedException();

        public Task<ScheduleSlotDto> UpdateVenuelessSlotAsync(PlatformActorId actorId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, string discipline, long? priceKopecks, string? description, CancellationToken cancellationToken, bool? confidential = null)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlotDto>> CreateSlotSeriesAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, bool openForBooking = true, PlatformActorId? createdByActorId = null, ClassFormat format = ClassFormat.InPerson, string? meetingLink = null, IReadOnlyList<DateTimeOffset>? explicitStartsUtc = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, bool confidential = false)
            => throw new NotSupportedException();
        public Task<ScheduleSlotDto> OpenOwnSlotAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task DiscardOwnDraftAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task DeleteDraftAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId? tenantId, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId? actorId, Guid slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> PlaceDraftInLeasedHallAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid slotId, FlowOS.BuildingBlocks.Domain.Tenancy.TenantId studioTenantId, Guid hallId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> OpenSlotAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ScheduleSlotDto> CancelSlotAsync(TenantId tenantId, Guid slotId, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ScheduleSlotDto> PauseSlotAsync(TenantId tenantId, Guid slotId, DateTimeOffset resumeAtUtc, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> ResumeSlotAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> CancelVenuelessSlotAsync(PlatformActorId actorId, Guid slotId, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ScheduleSlotDto> SetSlotIncludeInPublicFeedAsync(TenantId tenantId, Guid slotId, bool includeInPublicFeed, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClassAvailabilityDto?> GetAvailabilityAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlotDto>> GetSlotsInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<string> UploadSlotCoverImageAsync(TenantId tenantId, string contentType, Stream stream, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ScheduleImportResult> ParseIcsImportAsync(TenantId tenantId, string icsText, string studioTimeZoneId, DateOnly from, DateOnly until, int defaultCapacity, string? defaultDiscipline, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ScheduleImportResult> ParseImportAsync(TenantId tenantId, string rawInput, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleImportConfirmRowResult>> ConfirmImportAsync(IReadOnlyList<ScheduleImportConfirmRow> rows, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<bool> HasPractitionerUnavailableConflictAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<SlotHostDetailDto?> GetSlotHostDetailAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
