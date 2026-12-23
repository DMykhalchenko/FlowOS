// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using FlowOS.Web.Components.Pages.Scheduling;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #6523 Part 2 — the manage destination EventDetail's «Редагувати» key navigates a venue-less slot's
// owning practitioner to. Component (bUnit) coverage: not-found for a missing/not-owned slot, correct
// prefill, save calling UpdateVenuelessSlotAsync with the signed-in actor, and the cancel-with-reason
// confirm step calling CancelVenuelessSlotAsync.
public sealed class EditVenuelessEventPageTests : FlowOSTestContext
{
    private static readonly DateTimeOffset DraftStartUtc = new(2099, 1, 2, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeScheduleAdminClient _scheduleClient = new();
    private readonly FakePractitionerClient _practitionerClient = new();
    private readonly ISlotPlaceClient _places = Substitute.For<ISlotPlaceClient>();
    private readonly Guid _actorId = Guid.NewGuid();
    private readonly Guid _slotId = Guid.NewGuid();

    public EditVenuelessEventPageTests()
    {
        Services.AddSingleton<IScheduleAdminClient>(_scheduleClient);
        Services.AddSingleton<IPractitionerClient>(_practitionerClient);
        Services.AddSingleton(_places);
        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
    }

    // #9204 (boards EditOverviewDraft, ConfirmDeleteDraft) — a personal draft is deleted from its edit: the row sits under «Дублювати», the confirmation takes the form's place, and a yes deletes under the
    // owning practitioner (no tenant) and returns to the calendar. An opened class offers no such row.
    // #10732 (audit class К5) — a failed read is an error with a retry, never an empty page; the retry shows the class once the read works.
    [Fact]
    public void WhenTheReadFails_ShowsAnErrorWithARetry_ThenTheRetryShowsTheClass()
    {
        _scheduleClient.SlotForEdit = new SlotEditDto(_slotId, "Ранкова практика", DraftStartUtc, DraftStartUtc.AddHours(1), 8, null, "Hatha", null, "Draft");
        _scheduleClient.FailingReads = 1;

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert] button")));
        Assert.Empty(cut.FindAll(".edd"));

        cut.Find("[role=alert] button").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".edd")));
    }

    [Fact]
    public async Task ADraft_OffersDeletion_AsAConfirmationStep_AndDeletesUnderTheOwner()
    {
        _scheduleClient.SlotForEdit = new SlotEditDto(_slotId, "Ранкова практика", DraftStartUtc, DraftStartUtc.AddHours(1), 8, null, "Hatha", null, "Draft");

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".edd")));

        cut.Find(".edd").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fcs")));
        Assert.Empty(cut.FindAll("form"));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Role == DockRoles.Confirm));
        await cut.InvokeAsync(dock.Current!.Keys!.Single(k => k.Role == DockRoles.Confirm).OnClick.InvokeAsync);

        cut.WaitForAssertion(() => Assert.Single(_scheduleClient.DeletedDrafts));
        var deleted = _scheduleClient.DeletedDrafts.Single();
        Assert.Equal(_slotId, deleted.Slot);
        Assert.Null(deleted.Tenant);
        Assert.Equal(_actorId, deleted.Actor!.Value.Value);
        Assert.EndsWith("/calendar", Services.GetRequiredService<NavigationManager>().Uri);
    }

    // #13172: a refused delete is said on the step itself; the page has to draw again, since the step's key re-renders only the step.
    [Fact]
    public async Task ARefusedDeletion_IsSaidOnTheConfirmationStep()
    {
        _scheduleClient.SlotForEdit = new SlotEditDto(_slotId, "Ранкова практика", DraftStartUtc, DraftStartUtc.AddHours(1), 8, null, "Hatha", null, "Draft");
        _scheduleClient.DeleteFailure = new InvalidOperationException("scheduling.invalid_transition");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".edd")));
        cut.Find(".edd").Click();
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Role == DockRoles.Confirm));

        await cut.InvokeAsync(dock.Current!.Keys!.Single(k => k.Role == DockRoles.Confirm).OnClick.InvokeAsync);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fcs .flow-inline-message-error")));
    }

    [Fact]
    public void AnOpenedClass_OffersNoDeletion()
    {
        _scheduleClient.SlotForEdit = new SlotEditDto(_slotId, "Ранкова практика", DraftStartUtc, DraftStartUtc.AddHours(1), 8, null, "Hatha", null, "BookingOpen");

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("Ранкова практика", cut.Markup));
        Assert.Empty(cut.FindAll(".edd"));
    }

    [Fact]
    public void NullSlot_RendersNotFound_NoForm()
    {
        _scheduleClient.SlotForEdit = null;

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("not found", cut.Markup, StringComparison.OrdinalIgnoreCase));
        Assert.Empty(cut.FindAll("h1.flow-create-title"));
    }

    // #11698 — the overview of a class in a rented hall says the hall and its space in «Де» and offers no «Змінити» for it; «Зберегти» goes to the owner's own update.
    [Fact]
    public void AClassInARentedHall_NamesTheHallInTheOverview_WithNoKeyToChangeIt()
    {
        var studio = Guid.NewGuid();
        var hall = Guid.NewGuid();
        _scheduleClient.RentedPlace = "Камерний зал · Простір Дихання";
        _scheduleClient.SlotForEdit = new SlotEditDto(_slotId, "Ранкова практика", DraftStartUtc, DraftStartUtc.AddHours(1), 8, hall, "Hatha", null, "BookingOpen",
            RentedStudioId: studio, RentedHallId: hall);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("Камерний зал · Простір Дихання", cut.Markup));
        var row = cut.FindAll(".wzr-row").Single(r => r.TextContent.Contains("Камерний зал · Простір Дихання", StringComparison.Ordinal));
        Assert.Empty(row.QuerySelectorAll("button"));
        Assert.Equal([(studio, hall)], _scheduleClient.RentedPlaceReads);
    }

    // #12684 — a class held at an address: «Де» has its «Змінити», and «Зберегти» carries the new address.
    [Fact]
    public async Task AClassAtAnAddress_ChangesTheAddressFromTheOverview_AndSavesIt()
    {
        _scheduleClient.SlotForEdit = new SlotEditDto(_slotId, "Ранкова практика", DraftStartUtc, DraftStartUtc.AddHours(1), 8, null, "Hatha", null, "BookingOpen",
            Location: "вул. Стара, 1");

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".wiz")));

        cut.FindAll(".wzr-row").Single(r => r.TextContent.Contains("вул. Стара, 1", StringComparison.Ordinal)).QuerySelector("button")!.Click();
        cut.WaitForElement("input[name=wzd-address]").Change("вул. Нова, 2");
        var model = cut.FindComponent<EventWizardWhereStep>().Instance.Model;
        var host = cut.FindComponent<EventWizardHost>().Instance;
        await cut.InvokeAsync(() => host.OnSave.InvokeAsync(model));

        cut.WaitForAssertion(() => Assert.Equal("вул. Нова, 2", _scheduleClient.LastUpdateLocation));
    }

    // #13155: a class in a studio's hall is reminded at that studio's hours, so the wizard names them — and a class with no hall names none.
    [Theory]
    [InlineData(true, 12)]
    [InlineData(false, null)]
    public void TheWizard_ReadsTheRentedHallsReminderHours_OnlyForAClassInAHall(bool rented, int? expected)
    {
        var studio = Guid.NewGuid();
        var defaults = Substitute.For<FlowOS.Web.Scheduling.IClassDefaultsClient>();
        defaults.GetLowAttendanceHoursAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(12);
        Services.AddScoped(_ => defaults);
        _scheduleClient.SlotForEdit = rented
            ? new SlotEditDto(_slotId, "Ранкова практика", DraftStartUtc, DraftStartUtc.AddHours(1), 8, Guid.NewGuid(), "Hatha", null, "BookingOpen", RentedStudioId: studio, RentedHallId: Guid.NewGuid())
            : new SlotEditDto(_slotId, "Ранкова практика", DraftStartUtc, DraftStartUtc.AddHours(1), 8, null, "Hatha", null, "BookingOpen");

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".wiz")));
        Assert.Equal(expected, cut.FindComponent<EventWizardHost>().Instance.RentedHallHours);
        if (rented)
            defaults.Received(1).GetLowAttendanceHoursAsync(new TenantId(studio), Arg.Any<CancellationToken>());
        else
            defaults.DidNotReceive().GetLowAttendanceHoursAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>());
    }

    // #11720, #10828 7f-3a — «Дублювати» inside «Змінити» goes to the wizard for every class of hers: a rented hall and an address alike (AsCopyOfOwn).
    [Theory]
    [InlineData(true, "/admin/schedule/new?from=")]
    [InlineData(false, "/admin/schedule/new?from=")]
    public void TheDuplicateRowOfTheOverview_OpensTheWizard_ForAClassInARentedHall_AndAtAnAddress(bool rented, string expectedPath)
    {
        var hall = rented ? Guid.NewGuid() : (Guid?)null;
        _scheduleClient.RentedPlace = "Камерний зал · Простір Дихання";
        _scheduleClient.SlotForEdit = new SlotEditDto(_slotId, "Ранкова практика", DraftStartUtc, DraftStartUtc.AddHours(1), 8, hall, "Hatha", null, "BookingOpen",
            Location: rented ? null : "вул. Тестова, 1", RentedStudioId: rented ? Guid.NewGuid() : null, RentedHallId: hall);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.edr")));
        cut.Find("button.edr").Click();

        Assert.EndsWith($"{expectedPath}{_slotId}", Services.GetRequiredService<NavigationManager>().Uri);
    }

    // #7980 — the teacher's own online class: a typed link is saved with no tenant, under her actor id (the handler checks she owns the class).
    [Fact]
    public async Task SavingHerOwnOnlineClass_RepairsTheLinkUnderHerActorId()
    {
        _scheduleClient.SlotForEdit = new SlotEditDto(_slotId, "Вечірня віньяса", DraftStartUtc, DraftStartUtc.AddHours(1), 8, null, "Hatha", null, "BookingOpen",
            Format: FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Online);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".wiz")));
        var host = cut.FindComponent<EventWizardHost>().Instance;
        host.Existing!.MeetingLink = "https://meet.google.com/abc-defg-hij";

        await cut.InvokeAsync(() => host.OnSave.InvokeAsync(host.Existing));

        await _places.Received(1).SetMeetingLinkAsync(
            null, new ScheduleSlotId(_slotId), new PlatformActorId(_actorId), "https://meet.google.com/abc-defg-hij", Arg.Any<CancellationToken>());
        Assert.True(_scheduleClient.UpdateCalled);
    }

    // #13155 (D52-X104): the teacher's own class carries the choice too — «Нічого» is saved as a clear, never dropped.
    [Theory]
    [InlineData(2, 4, null)]
    [InlineData(1, 3, 3)]
    [InlineData(0, 0, null)]
    public async Task SavingHerOwnClass_CarriesTheLowAttendanceChoice(int mode, int minimum, int? remindExpected)
    {
        _scheduleClient.SlotForEdit = new SlotEditDto(_slotId, "Вечірня віньяса", DraftStartUtc, DraftStartUtc.AddHours(1), 8, null, "Hatha", null, "BookingOpen");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".wiz")));
        var host = cut.FindComponent<EventWizardHost>().Instance;
        host.Existing!.LowAttendance = (FlowOS.Web.Scheduling.LowAttendanceMode)mode;
        host.Existing.MinBookings = Math.Max(minimum, 1);

        await cut.InvokeAsync(() => host.OnSave.InvokeAsync(host.Existing));

        var sent = Assert.IsType<FlowOS.Modules.Scheduling.Application.Commands.MinBookingsEdit>(_scheduleClient.LastMinBookings);
        Assert.Equal(remindExpected, sent.RemindBelow);
        Assert.Equal(mode == 2 ? new FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule(4, 3) : null, sent.Rule);
    }

    // #13250: the parts of a class without a studio are sent with the save — without them a changed part was refused (the length) or silently kept (a discipline).
    [Fact]
    public async Task SavingHerOwnClassOfSeveralParts_SendsTheParts()
    {
        _scheduleClient.SlotForEdit = new SlotEditDto(_slotId, "Вечірня віньяса", DraftStartUtc, DraftStartUtc.AddMinutes(90), 8, null, "Hatha", null, "BookingOpen",
            Parts: [new SlotPartDto(0, "Hatha", null, 60), new SlotPartDto(1, "Ashtanga Mysore", null, 30)]);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".wiz")));
        var host = cut.FindComponent<EventWizardHost>().Instance;
        host.Existing!.SetPart(1, new WizardPart("Ashtanga Mysore", null, 45));

        await cut.InvokeAsync(() => host.OnSave.InvokeAsync(host.Existing));

        Assert.Equal([new WizardPart("Hatha", null, 60), new WizardPart("Ashtanga Mysore", null, 45)], _scheduleClient.LastParts);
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
            .AddChildContent<EditVenuelessEventPage>(cps => cps.Add(p => p.SlotId, _slotId)));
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
        public SlotEditDto? SlotForEdit { get; set; }
        public bool UpdateCalled { get; private set; }

        public FlowOS.Modules.Scheduling.Application.Commands.MinBookingsEdit? LastMinBookings { get; private set; }

        public IReadOnlyList<WizardPart>? LastParts { get; private set; }
        public PlatformActorId? LastUpdateActorId { get; private set; }
        public Guid? LastUpdateSlotId { get; private set; }
        public string? LastUpdateTitle { get; private set; }
        public string? LastUpdateLocation { get; private set; }
        public bool CancelCalled { get; private set; }
        public PlatformActorId? LastCancelActorId { get; private set; }
        public Guid? LastCancelSlotId { get; private set; }

        public string RentedPlace { get; set; } = string.Empty;
        public List<(Guid Studio, Guid Hall)> RentedPlaceReads { get; } = [];

        public Task<string> GetRentedPlaceNameAsync(Guid studioTenantId, Guid hallId, CancellationToken cancellationToken)
        {
            RentedPlaceReads.Add((studioTenantId, hallId));
            return Task.FromResult(RentedPlace);
        }

        // #10732 — the first N reads fail, so the error state and its retry can be tested.
        public int FailingReads { get; set; }

        public Task<SlotEditDto?> GetVenuelessSlotForEditAsync(PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken)
        {
            if (FailingReads > 0)
            {
                FailingReads--;
                throw new InvalidOperationException("read failed");
            }

            return Task.FromResult(SlotForEdit);
        }

        public Task<SeriesEditResult> UpdateSlotSeriesAsync(TenantId tenantId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string? discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, FlowOS.Modules.Scheduling.Application.Commands.MinBookingsEdit? minBookings = null, bool? confidential = null, IReadOnlyList<string>? audiences = null, string? whatToBring = null, string? location = null, IReadOnlyList<WizardPart>? parts = null) => throw new NotSupportedException();

        public Task<ScheduleSlotDto> UpdateVenuelessSlotAsync(PlatformActorId actorId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, string discipline, long? priceKopecks, string? description, CancellationToken cancellationToken, bool? confidential = null, IReadOnlyList<string>? audiences = null, FlowOS.Modules.Scheduling.Application.Commands.MinBookingsEdit? minBookings = null, string? whatToBring = null, string? location = null, IReadOnlyList<WizardPart>? parts = null)
        {
            UpdateCalled = true;
            LastUpdateActorId = actorId;
            LastUpdateSlotId = slotId;
            LastUpdateTitle = title;
            LastUpdateLocation = location;
            LastMinBookings = minBookings;
            LastParts = parts;
            return Task.FromResult(new ScheduleSlotDto(slotId, title, startUtc, endUtc, capacity, "BookingOpen"));
        }

        public Task<ScheduleSlotDto> PauseSlotAsync(TenantId tenantId, Guid slotId, DateTimeOffset resumeAtUtc, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> ResumeSlotAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> CancelVenuelessSlotAsync(PlatformActorId actorId, Guid slotId, string reasonCode, CancellationToken cancellationToken)
        {
            CancelCalled = true;
            LastCancelActorId = actorId;
            LastCancelSlotId = slotId;
            return Task.FromResult(new ScheduleSlotDto(slotId, "Cancelled", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 0, "Cancelled"));
        }

        public Task<PagedResult<ScheduleSlotDto>> GetSlotsAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<HallDto>> GetHallsAsync(TenantId tenantId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> CreateSlotAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, ScheduleEventType eventType = ScheduleEventType.Class, bool openForBooking = true, PlatformActorId? createdByActorId = null, bool byInvitation = false, ClassFormat format = ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null) => throw new NotSupportedException();

        public Task<Guid> CreateSlotDraftAsync(TenantId? tenantId, string title, PlatformActorId? createdByActorId, DateTimeOffset? startUtc, DateTimeOffset? endUtc, int? capacity, string? discipline, Guid? hallId, Guid? instructorId, long? priceKopecks, string? description, ClassFormat format, string? meetingLink, CancellationToken cancellationToken, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, FlowOS.Modules.Scheduling.Domain.ValueObjects.PlannedLeasedHall? rentedHall = null, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> CreateSlotSeriesDraftAsync(TenantId? tenantId, string title, PlatformActorId? createdByActorId, DateTimeOffset startUtc, DateTimeOffset endUtc, RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, int? capacity, string? discipline, Guid? hallId, Guid? instructorId, long? priceKopecks, string? description, ClassFormat format, string? meetingLink, CancellationToken cancellationToken, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, IReadOnlyList<DateTimeOffset>? explicitStartsUtc = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlotDto>> CreateVenuelessSeriesAsync(PlatformActorId createdByActorId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, FlowOS.Modules.Scheduling.Domain.ValueObjects.RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, string discipline, string? location, FlowOS.BuildingBlocks.Domain.Geo.GeoCoordinates? geoLocation, long? priceKopecks, string? description, CancellationToken ct, FlowOS.BuildingBlocks.Domain.Online.ClassFormat format = FlowOS.BuildingBlocks.Domain.Online.ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, IReadOnlyList<DateTimeOffset>? explicitStartsUtc = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> CreateVenuelessSlotAsync(PlatformActorId createdByActorId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, string discipline, string? location, GeoCoordinates? geoLocation, long? priceKopecks, string? description, CancellationToken cancellationToken, ScheduleEventType eventType = ScheduleEventType.Class, bool byInvitation = false, FlowOS.BuildingBlocks.Domain.Online.ClassFormat format = FlowOS.BuildingBlocks.Domain.Online.ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null) => throw new NotSupportedException();
        public Task<SlotEditDto?> GetSlotForEditAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> UpdateSlotAsync(TenantId tenantId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, ScheduleEventType? eventType = null, FlowOS.Modules.Scheduling.Application.Commands.MinBookingsEdit? minBookings = null, bool? confidential = null, IReadOnlyList<string>? audiences = null, string? whatToBring = null, string? location = null, IReadOnlyList<WizardPart>? parts = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlotDto>> CreateSlotSeriesAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, bool openForBooking = true, PlatformActorId? createdByActorId = null, ClassFormat format = ClassFormat.InPerson, string? meetingLink = null, IReadOnlyList<DateTimeOffset>? explicitStartsUtc = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> OpenOwnSlotAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid slotId, CancellationToken ct, Guid? copiedFromSlotId = null) => throw new NotSupportedException();
        public Task DiscardOwnDraftAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid slotId, CancellationToken ct) => throw new NotSupportedException();
        public Exception? DeleteFailure { get; set; }
        public List<(TenantId? Tenant, PlatformActorId? Actor, Guid Slot)> DeletedDrafts { get; } = [];
        public Task DeleteDraftAsync(TenantId? tenantId, PlatformActorId? actorId, Guid slotId, CancellationToken ct)
        {
            if (DeleteFailure is not null) throw DeleteFailure;
            DeletedDrafts.Add((tenantId, actorId, slotId));
            return Task.CompletedTask;
        }
        public Task<ScheduleSlotDto> PlaceDraftInLeasedHallAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid slotId, FlowOS.BuildingBlocks.Domain.Tenancy.TenantId studioTenantId, Guid hallId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> OpenSlotAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> SetSlotIncludeInPublicFeedAsync(TenantId tenantId, Guid slotId, bool includeInPublicFeed, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ClassAvailabilityDto?> GetAvailabilityAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> HasPractitionerUnavailableConflictAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlotDto>> GetSlotsInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<string> UploadSlotCoverImageAsync(TenantId tenantId, string contentType, Stream stream, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ScheduleImportResult> ParseIcsImportAsync(TenantId tenantId, string icsText, string studioTimeZoneId, DateOnly from, DateOnly until, int defaultCapacity, string? defaultDiscipline, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ScheduleImportResult> ParseImportAsync(TenantId tenantId, string rawInput, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleImportConfirmRowResult>> ConfirmImportAsync(IReadOnlyList<ScheduleImportConfirmRow> rows, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<SlotHostDetailDto?> GetSlotHostDetailAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
