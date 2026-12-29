// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Pages.Admin.Bookings;
using FlowOS.Web.CRM;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Radzen;
using Xunit;

namespace FlowOS.Tests.Component;

// #4805 — «Записати» from a client's own detail navigates here with ?clientId=, and the client must
// render LOCKED (no picker), the same "already answered who" treatment RecordPaymentSheet's PresetClient
// gives «Оплата» (#4797). An id that fails to resolve must fall back to the ordinary FlowClientPicker
// rather than error — the standalone /admin/bookings/new path must keep working exactly as before.
public sealed class CreateBookingPageTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();
    private readonly FakeCrmAdminClient _crmClient = new();
    private readonly FakeScheduleAdminClient _scheduleClient = new();
    private readonly FakeBookingAdminClient _bookingClient = new();

    public CreateBookingPageTests()
    {
        // FlowClientPicker → FlowEntityPicker → FlowDataGrid renders through Radzen.
        Services.AddRadzenComponents();
        Services.AddSingleton<ICrmAdminClient>(_crmClient);
        Services.AddSingleton<IScheduleAdminClient>(_scheduleClient);
        Services.AddSingleton<IBookingAdminClient>(_bookingClient);
    }

    [Fact]
    public void ClientIdQueryParam_RendersLockedClient_NotThePicker()
    {
        var client = SeedClient(Guid.NewGuid(), "Олена", "Коваль");
        _crmClient.Seed(client);

        var cut = RenderPage($"?clientId={client.Id}");

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Олена Коваль", cut.Markup);
            Assert.Empty(cut.FindComponents<FlowOS.Web.Components.Shared.FlowClientPicker>());
        });
    }

    // The DoD's "not editable": a booking created off a ?clientId= handoff records against THAT
    // client's real id, with no picker interaction ever taking place.
    [Fact]
    public async Task ClientIdQueryParam_CreateBooking_UsesTheLockedClientId()
    {
        var client = SeedClient(Guid.NewGuid(), "Олена", "Коваль");
        _crmClient.Seed(client);
        var slot = SeedSlot();
        _scheduleClient.Slots.Add(slot);

        var cut = RenderPage($"?clientId={client.Id}");
        cut.WaitForAssertion(() => Assert.Contains("Олена Коваль", cut.Markup));

        var picker = cut.FindComponent<FlowOS.Web.Components.Shared.FlowSlotPicker>();
        await cut.InvokeAsync(() => picker.Instance.SelectedChanged.InvokeAsync(slot));
        await cut.InvokeAsync(() => cut.FindComponent<FlowOS.Web.Components.Shared.FlowCreatePanel>().Instance.OnSave.InvokeAsync());

        Assert.Single(_bookingClient.Bookings);
        Assert.Equal(client.Id, _bookingClient.Bookings[0].ClientId);
    }

    [Fact]
    public async Task AClientWhoAlreadyHoldsABooking_IsNamed_NotAddressed()
    {
        var client = SeedClient(Guid.NewGuid(), "Олена", "Коваль");
        _crmClient.Seed(client);
        var slot = SeedSlot();
        _scheduleClient.Slots.Add(slot);
        _bookingClient.Refusal = "booking.duplicate_active_booking";

        var cut = RenderPage($"?clientId={client.Id}");
        cut.WaitForAssertion(() => Assert.Contains("Олена Коваль", cut.Markup));

        var picker = cut.FindComponent<FlowOS.Web.Components.Shared.FlowSlotPicker>();
        await cut.InvokeAsync(() => picker.Instance.SelectedChanged.InvokeAsync(slot));
        await cut.InvokeAsync(() => cut.FindComponent<FlowOS.Web.Components.Shared.FlowCreatePanel>().Instance.OnSave.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("Олена Коваль is already booked for this class.", cut.Markup));
    }

    // #11448 — the event list of a manual booking holds the NEXT events in start order, however the store returns them: the first version
    // read the first 50 slots by id (an arbitrary 50, past ones included) and only then filtered and sorted, so a studio with more than 50 slots
    // saw some events missing and the rest out of step with the calendar.
    [Fact]
    public void TheSlotPicker_ListsEveryUpcomingEvent_InStartOrder_WhateverOrderTheStoreReturnsThem()
    {
        var firstStart = SeedSlot().StartUtc;
        var slots = Enumerable.Range(1, 60)
            .Select(i => new ScheduleSlotDto(Guid.NewGuid(), $"Class {i:00}", firstStart.AddHours(i), firstStart.AddHours(i + 1), 12, "Open"))
            .ToList();
        // The store hands them back in an order that has nothing to do with the start time.
        _scheduleClient.Slots.AddRange(slots.OrderBy(s => s.Id));

        var cut = RenderPage("");

        cut.WaitForAssertion(() => Assert.Contains("Class 60", cut.Markup));
        var titles = cut.FindAll(".fep-result-name").Select(e => e.TextContent.Trim()).ToList();
        Assert.Equal(slots.Select(s => s.Title), titles);
    }

    [Fact]
    public void UnresolvableClientId_FallsBackToTheOrdinaryPicker_NotAnError()
    {
        var cut = RenderPage($"?clientId={Guid.NewGuid()}");

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindComponents<FlowOS.Web.Components.Shared.FlowClientPicker>());
            Assert.DoesNotContain("flow-state-panel", cut.Markup);
        });
    }

    // #10732 (audit class К5) — a failed lookup of the ?clientId= client is an error with a retry, not the ordinary picker standing in for it; the retry locks the client once the read works.
    [Fact]
    public void ClientIdQueryParam_WhenTheReadFails_ShowsAnErrorWithARetry_ThenTheRetryLocksTheClient()
    {
        var client = SeedClient(Guid.NewGuid(), "Олена", "Коваль");
        _crmClient.Seed(client);
        _crmClient.FailingReads = 1;

        var cut = RenderPage($"?clientId={client.Id}");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert] button")));
        Assert.Empty(cut.FindComponents<FlowOS.Web.Components.Shared.FlowClientPicker>());

        cut.Find("[role=alert] button").Click();

        cut.WaitForAssertion(() => Assert.Contains("Олена Коваль", cut.Markup));
    }

    // #10732 — a failed availability read is said and retried, never «checking…» for ever.
    [Fact]
    public async Task SlotAvailability_WhenTheReadFails_SaysSo_ThenTheRetryShowsTheCount()
    {
        var slot = SeedSlot();
        _scheduleClient.Slots.Add(slot);
        _bookingClient.FailingAvailabilityReads = 1;
        _bookingClient.Availability = new ClassAvailabilityDto(slot.Id, slot.StartUtc, slot.EndUtc, 12, 3, true, true);

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<FlowOS.Web.Components.Shared.FlowSlotPicker>()));
        var picker = cut.FindComponent<FlowOS.Web.Components.Shared.FlowSlotPicker>();
        await cut.InvokeAsync(() => picker.Instance.SelectedChanged.InvokeAsync(slot));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert] button")));
        Assert.DoesNotContain("flow-muted", cut.Find(".cb-avail").InnerHtml);

        cut.Find("[role=alert] button").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[role=alert] button")));
        Assert.Contains("flow-status-badge-confirmed", cut.Find(".cb-avail").InnerHtml);
    }

    [Fact]
    public void NoClientIdQueryParam_RendersTheOrdinaryPicker_Unchanged()
    {
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<FlowOS.Web.Components.Shared.FlowClientPicker>()));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(string query = "")
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo($"/admin/bookings/new{query}");

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("tenant_id", TenantGuid.ToString()),
        ], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<CreateBookingPage>());
    }

    private static ClientDto SeedClient(Guid id, string firstName, string lastName) =>
        new(id, firstName, lastName, $"{firstName.ToLowerInvariant()}@example.com", null, "Active",
            GdprConsentGiven: true, IsErased: false);

    private static ScheduleSlotDto SeedSlot() => new(
        Guid.NewGuid(), "Vinyasa", DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
        12, "Open");

    private sealed class FakeCrmAdminClient : ICrmAdminClient
    {
        private readonly Dictionary<Guid, ClientDto> _clients = [];

        public void Seed(ClientDto client) => _clients[client.Id] = client;

        public Task<PagedResult<ClientDto>> SearchClientsAsync(
            TenantId tenantId, string? searchTerm, int page, int pageSize, CancellationToken cancellationToken)
            => Task.FromResult(new PagedResult<ClientDto>([.. _clients.Values], _clients.Count, page, pageSize));

        // #10732 — the first N reads fail, so the error state and its retry can be tested.
        public int FailingReads { get; set; }

        public Task<ClientDto?> GetClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
        {
            if (FailingReads > 0)
            {
                FailingReads--;
                throw new InvalidOperationException("read failed");
            }

            _clients.TryGetValue(clientId, out var client);
            return Task.FromResult(client);
        }

        public Task<IReadOnlyList<ClientDto>> GetJoinedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ClientDto>>([]);
        public Task<ClientCardModel?> GetClientCardAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto> CreateClientAsync(TenantId tenantId, string firstName, string lastName, string? email, string? phone, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto> CreateAnonymousVisitorAsync(TenantId tenantId, string? displayLabel, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto> UpdateClientAsync(TenantId tenantId, Guid clientId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto> InactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto> ReactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<MergeCandidates> GetMergeCandidatesAsync(TenantId tenantId, Guid startedFrom, string? searchTerm, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ClientDto> MergeClientsAsync(TenantId tenantId, Guid survivorId, Guid retiredId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ClientDto> SetClientNoteAsync(TenantId tenantId, Guid clientId, string? note, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<string> InviteClientAsStudentAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto?> GetClientByActorAsync(TenantId tenantId, Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<ClientDto?>(null);
        public Task<IReadOnlyList<(TenantId TenantId, Guid ClientId, string TenantName)>> GetStudiosWhereActorIsClientAsync(Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<(TenantId, Guid, string)>>([]);
    }

    private sealed class FakeScheduleAdminClient : IScheduleAdminClient
    {
        public List<ScheduleSlotDto> Slots { get; } = [];

        public Task<PagedResult<ScheduleSlotDto>> GetSlotsAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken)
            // Honest about paging: a page is the first `pageSize` rows in the order the store returns them, which is NOT start order
            // (#11448 — the real store ordered by a GUID).
            => Task.FromResult(new PagedResult<ScheduleSlotDto>(Slots.Skip((page - 1) * pageSize).Take(pageSize).ToList(), Slots.Count, page, pageSize));
        public Task<IReadOnlyList<HallDto>> GetHallsAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HallDto>>([]);
        public Task<Guid> CreateSlotDraftAsync(TenantId? tenantId, string title, PlatformActorId? createdByActorId, DateTimeOffset? startUtc, DateTimeOffset? endUtc, int? capacity, string? discipline, Guid? hallId, Guid? instructorId, long? priceKopecks, string? description, ClassFormat format, string? meetingLink, CancellationToken cancellationToken, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, FlowOS.Modules.Scheduling.Domain.ValueObjects.PlannedLeasedHall? rentedHall = null, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> CreateSlotSeriesDraftAsync(TenantId? tenantId, string title, PlatformActorId? createdByActorId, DateTimeOffset startUtc, DateTimeOffset endUtc, RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, int? capacity, string? discipline, Guid? hallId, Guid? instructorId, long? priceKopecks, string? description, ClassFormat format, string? meetingLink, CancellationToken cancellationToken, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, IReadOnlyList<DateTimeOffset>? explicitStartsUtc = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null) => throw new NotSupportedException();

        public Task<ScheduleSlotDto> CreateSlotAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, ScheduleEventType eventType = ScheduleEventType.Class, bool openForBooking = true, PlatformActorId? createdByActorId = null, bool byInvitation = false, ClassFormat format = ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlotDto>> CreateVenuelessSeriesAsync(PlatformActorId createdByActorId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, FlowOS.Modules.Scheduling.Domain.ValueObjects.RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, string discipline, string? location, FlowOS.BuildingBlocks.Domain.Geo.GeoCoordinates? geoLocation, long? priceKopecks, string? description, CancellationToken ct, FlowOS.BuildingBlocks.Domain.Online.ClassFormat format = FlowOS.BuildingBlocks.Domain.Online.ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, IReadOnlyList<DateTimeOffset>? explicitStartsUtc = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> CreateVenuelessSlotAsync(PlatformActorId createdByActorId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, string discipline, string? location, FlowOS.BuildingBlocks.Domain.Geo.GeoCoordinates? geoLocation, long? priceKopecks, string? description, CancellationToken cancellationToken, ScheduleEventType eventType = ScheduleEventType.Class, bool byInvitation = false, FlowOS.BuildingBlocks.Domain.Online.ClassFormat format = FlowOS.BuildingBlocks.Domain.Online.ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null)
            => throw new NotSupportedException();
        public Task<SlotEditDto?> GetSlotForEditAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<SlotEditDto?> GetVenuelessSlotForEditAsync(PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ScheduleSlotDto> UpdateSlotAsync(TenantId tenantId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, ScheduleEventType? eventType = null, FlowOS.Modules.Scheduling.Application.Commands.MinBookingsEdit? minBookings = null, bool? confidential = null, IReadOnlyList<string>? audiences = null, string? whatToBring = null, string? location = null, IReadOnlyList<WizardPart>? parts = null)
            => throw new NotSupportedException();
        public Task<SeriesEditResult> UpdateSlotSeriesAsync(TenantId tenantId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string? discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, FlowOS.Modules.Scheduling.Application.Commands.MinBookingsEdit? minBookings = null, bool? confidential = null, IReadOnlyList<string>? audiences = null, string? whatToBring = null, string? location = null, IReadOnlyList<WizardPart>? parts = null) => throw new NotSupportedException();

        public Task<ScheduleSlotDto> UpdateVenuelessSlotAsync(PlatformActorId actorId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, string discipline, long? priceKopecks, string? description, CancellationToken cancellationToken, bool? confidential = null, IReadOnlyList<string>? audiences = null, FlowOS.Modules.Scheduling.Application.Commands.MinBookingsEdit? minBookings = null, string? whatToBring = null, string? location = null, IReadOnlyList<WizardPart>? parts = null)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlotDto>> CreateSlotSeriesAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, bool openForBooking = true, PlatformActorId? createdByActorId = null, ClassFormat format = ClassFormat.InPerson, string? meetingLink = null, IReadOnlyList<DateTimeOffset>? explicitStartsUtc = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null)
            => throw new NotSupportedException();
        public Task<ScheduleSlotDto> OpenOwnSlotAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid slotId, CancellationToken ct, Guid? copiedFromSlotId = null) => throw new NotSupportedException();
        public Task DiscardOwnDraftAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task DeleteDraftAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId? tenantId, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId? actorId, Guid slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> PlaceDraftInLeasedHallAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid slotId, FlowOS.BuildingBlocks.Domain.Tenancy.TenantId studioTenantId, Guid hallId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> OpenSlotAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ScheduleSlotDto> SetSlotIncludeInPublicFeedAsync(TenantId tenantId, Guid slotId, bool includeInPublicFeed, CancellationToken ct) => throw new NotSupportedException();

        public Task<ScheduleSlotDto> PauseSlotAsync(TenantId tenantId, Guid slotId, DateTimeOffset resumeAtUtc, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> ResumeSlotAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> CancelVenuelessSlotAsync(PlatformActorId actorId, Guid slotId, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClassAvailabilityDto?> GetAvailabilityAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult<ClassAvailabilityDto?>(null);
        public Task<IReadOnlyList<ScheduleSlotDto>> GetSlotsInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ScheduleSlotDto>>(Slots.Where(x => x.StartUtc >= from && x.StartUtc <= to).OrderBy(x => x.StartUtc).ToList());
        public Task<string> UploadSlotCoverImageAsync(TenantId tenantId, string contentType, Stream stream, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ScheduleImportResult> ParseIcsImportAsync(TenantId tenantId, string icsText, string studioTimeZoneId, DateOnly from, DateOnly until, int defaultCapacity, string? defaultDiscipline, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ScheduleImportResult> ParseImportAsync(TenantId tenantId, string rawInput, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleImportConfirmRowResult>> ConfirmImportAsync(IReadOnlyList<ScheduleImportConfirmRow> rows, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<bool> HasPractitionerUnavailableConflictAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult(false);
        public Task<SlotHostDetailDto?> GetSlotHostDetailAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult<SlotHostDetailDto?>(null);
    }

    private sealed class FakeBookingAdminClient : IBookingAdminClient
    {
        public Task<TimeSpan> GetCancellationWindowAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult(TimeSpan.FromHours(24));

        public List<(Guid ClientId, Guid SlotId)> Bookings { get; } = [];

        public Task<IReadOnlyList<TenantBookingView>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<TenantBookingView>>([]);
        public Task<IReadOnlyList<FlowOS.Web.Booking.TenantBookingView>> GetForTeacherInWindowAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId teacherActorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.Booking.TenantBookingView>>([]);
        public Task<FlowOS.Web.Booking.VenuelessCancelEligibility> GetVenuelessCancelEligibilityAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task CancelVenuelessBookingAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid bookingId, Guid slotId, string reasonCode, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<BookingDto> CancelBookingWithReasonAsync(TenantId tenantId, Guid bookingId, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PagedResult<BookingDto>> GetClientBookingsAsync(TenantId tenantId, Guid clientId, int page, int pageSize, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public string? Refusal { get; set; }

        public Task<BookingDto> CreateBookingAsync(TenantId tenantId, Guid clientId, Guid slotId, int slotCapacity, CancellationToken cancellationToken)
        {
            if (Refusal is { } code)
                throw new InvalidOperationException(code);

            Bookings.Add((clientId, slotId));
            return Task.FromResult(new BookingDto(
                Guid.NewGuid(), FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind.Client, clientId, slotId, "Confirmed", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null));
        }

        // #10732 — the first N availability reads fail, so the error state and its retry can be tested.
        public int FailingAvailabilityReads { get; set; }
        public ClassAvailabilityDto? Availability { get; set; }

        public Task<ClassAvailabilityDto?> GetSlotAvailabilityAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
        {
            if (FailingAvailabilityReads > 0)
            {
                FailingAvailabilityReads--;
                throw new InvalidOperationException("read failed");
            }

            return Task.FromResult(Availability);
        }
        public Task<IReadOnlyList<BookingDto>> GetSlotBookingsAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
