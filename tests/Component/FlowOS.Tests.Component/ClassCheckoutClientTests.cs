// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Attendance;
using FlowOS.Web.Booking;
using FlowOS.Web.CRM;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #6443 — ClassCheckoutClient is a pure composition of four already scope-isolated Web clients (no
// IServiceScopeFactory of its own), so each is faked directly rather than through a DI-scope harness —
// see WalkInPaymentClientBookingTests for the shape that composition needs instead.
public sealed class ClassCheckoutClientTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly Guid SlotId = Guid.NewGuid();
    private static readonly Guid ClientId = Guid.NewGuid();
    private static readonly PlatformActorId Actor = PlatformActorId.New();

    private readonly IScheduleAdminClient _schedule = Substitute.For<IScheduleAdminClient>();
    private readonly IBookingAdminClient _booking = Substitute.For<IBookingAdminClient>();
    private readonly IAttendanceAdminClient _attendance = Substitute.For<IAttendanceAdminClient>();
    private readonly ICrmAdminClient _crm = Substitute.For<ICrmAdminClient>();
    private readonly FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate _flags = Substitute.For<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>();
    private readonly ClassCheckoutClient _client;

    public ClassCheckoutClientTests()
    {
        _client = new ClassCheckoutClient(_schedule, _booking, _attendance, _crm, TimeProvider.System, _flags);
        _booking.GetSlotBookingsAsync(Tenant, SlotId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<BookingDto>>([]));
        _schedule.GetHallsAsync(Tenant, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<HallDto>>([]));
        // Default: nobody's occurrence has ever been opened. Individual tests below override this to
        // exercise the Sealed / already-started-and-never-opened exclusions (#6460).
        _attendance.GetOccurrenceStatusesForSlotsAsync(Tenant.Value, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<Guid, OccurrenceStatus>>(new Dictionary<Guid, OccurrenceStatus>()));
    }

    // #6443 — a draft slot has no price set yet and a cancelled one no longer happens; GetSlotsInWindowAsync
    // returns every status (the ops feed's own contract), so the picker must narrow it itself.
    [Fact]
    public async Task GetOccurrences_KeepsOnlyBookingOpenSlots_AndResolvesHallNames()
    {
        var hallId = Guid.NewGuid();
        // Start time is in the FUTURE: a not-yet-opened, not-yet-started occurrence is still bookable
        // (#6460) — this test exercises the status filter, not the already-started exclusion, which has
        // its own tests below.
        var start = DateTimeOffset.UtcNow.AddDays(1);
        _schedule.GetSlotsInWindowAsync(Tenant, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ScheduleSlotDto>>([
                new ScheduleSlotDto(Guid.NewGuid(), "Draft class", start, start.AddHours(1), 10, "Draft"),
                new ScheduleSlotDto(Guid.NewGuid(), "Cancelled class", start, start.AddHours(1), 10, "Cancelled"),
                new ScheduleSlotDto(SlotId, "Ранкова йога", start, start.AddHours(1), 10, "BookingOpen", HallId: hallId, PriceKopecks: 30000),
            ]));
        _schedule.GetHallsAsync(Tenant, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<HallDto>>([new HallDto(hallId, "Зал 1", 20, null, null, [])]));

        var occurrences = await _client.GetOccurrencesAsync(Tenant, CancellationToken.None);

        var only = Assert.Single(occurrences);
        Assert.Equal(SlotId, only.SlotId);
        Assert.Equal("Зал 1", only.HallName);
        Assert.Equal(30000, only.PriceKopecks);
    }

    // #11777, DEC-276 — a teacher's class the actor route holds cannot be booked for a studio client (the checkout answers booking.slot_not_found), so the pay-link picker does not offer it.
    // The route is the flag or a confidential class; a teacher's class with the flag off and not confidential is still booked as a studio client, and a studio's own class is always offered.
    [Theory]
    [InlineData(true, false, true, false)]   // the flag on: closed
    [InlineData(false, true, true, false)]   // confidential: closed with the flag off too
    [InlineData(false, false, true, true)]   // flag off, not confidential: booked as before, offered
    [InlineData(true, true, false, true)]    // a studio's own class: offered whatever the flag
    public async Task GetOccurrences_OffersATeachersClass_OnlyWhereTheStudioCanBookIt(bool routeByOwner, bool confidential, bool ownedByPractitioner, bool offered)
    {
        _flags.IsEnabled(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.BookingRouteByOwner).Returns(routeByOwner);
        var start = new DateTimeOffset(2099, 1, 7, 10, 0, 0, TimeSpan.Zero);
        _schedule.GetSlotsInWindowAsync(Tenant, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ScheduleSlotDto>>([
                new ScheduleSlotDto(SlotId, "Ранкова йога", start, start.AddHours(1), 10, "BookingOpen", PriceKopecks: 30000, Confidential: confidential, OwnedByPractitioner: ownedByPractitioner),
            ]));

        var occurrences = await _client.GetOccurrencesAsync(Tenant, CancellationToken.None);

        Assert.Equal(offered, occurrences.Count == 1);
    }

    // Owner ruling 2026-09-28 (#6460): a Sealed roster refuses any retroactive attach
    // (act.occurrence_already_sealed on submit), so the picker must not offer it at all.
    [Fact]
    public async Task GetOccurrences_ExcludesASealedOccurrence()
    {
        SeedSingleBookingOpenSlot(DateTimeOffset.UtcNow.AddDays(1));
        _attendance.GetOccurrenceStatusesForSlotsAsync(Tenant.Value, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<Guid, OccurrenceStatus>>(
                new Dictionary<Guid, OccurrenceStatus> { [SlotId] = OccurrenceStatus.Sealed }));

        var occurrences = await _client.GetOccurrencesAsync(Tenant, CancellationToken.None);

        Assert.Empty(occurrences);
    }

    // Owner ruling 2026-09-28 (#6460): never opened AND already started has neither a booking path
    // (Booking.Create refuses once nowUtc >= slotStartUtc) nor a roster to walk in against — the same
    // dead end ResolveSubjectAsync's "not yet opened" branch already surfaces on submit.
    [Fact]
    public async Task GetOccurrences_ExcludesAnAlreadyStartedOccurrenceNeverOpened()
    {
        SeedSingleBookingOpenSlot(DateTimeOffset.UtcNow.AddHours(-1));
        // Default fixture stub already returns an empty dictionary (never opened) for every slot.

        var occurrences = await _client.GetOccurrencesAsync(Tenant, CancellationToken.None);

        Assert.Empty(occurrences);
    }

    // Once an occurrence has been opened (Open/Closing), a walk-in remains possible regardless of the
    // slot's own start time — the picker must not re-derive "already started" once a roster exists.
    [Fact]
    public async Task GetOccurrences_KeepsAnAlreadyStartedOccurrenceThatWasOpened()
    {
        SeedSingleBookingOpenSlot(DateTimeOffset.UtcNow.AddHours(-1));
        _attendance.GetOccurrenceStatusesForSlotsAsync(Tenant.Value, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<Guid, OccurrenceStatus>>(
                new Dictionary<Guid, OccurrenceStatus> { [SlotId] = OccurrenceStatus.Open }));

        var occurrences = await _client.GetOccurrencesAsync(Tenant, CancellationToken.None);

        Assert.Single(occurrences);
    }

    private void SeedSingleBookingOpenSlot(DateTimeOffset start) =>
        _schedule.GetSlotsInWindowAsync(Tenant, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ScheduleSlotDto>>([
                new ScheduleSlotDto(SlotId, "Ранкова йога", start, start.AddHours(1), 10, "BookingOpen"),
            ]));

    [Fact]
    public async Task ResolveSubject_AnExistingConfirmedBooking_WinsOutright_AndNeverTouchesTheRoster()
    {
        var bookingId = Guid.NewGuid();
        _booking.GetSlotBookingsAsync(Tenant, SlotId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<BookingDto>>([
                new BookingDto(bookingId, FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind.Client, ClientId, SlotId, "Confirmed", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null),
            ]));

        var result = await _client.ResolveSubjectAsync(Tenant, SlotId, ClientId, Actor, CancellationToken.None);

        Assert.Equal(ClassPaymentSubjectKind.Booking, result.Subject!.Value.Kind);
        Assert.Equal(bookingId, result.Subject!.Value.Id);
        await _attendance.DidNotReceive().GetRosterForSlotAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    // A booking for a DIFFERENT client on the same slot must not be mistaken for this client's own.
    [Fact]
    public async Task ResolveSubject_ABookingBelongingToAnotherClient_IsIgnored()
    {
        _booking.GetSlotBookingsAsync(Tenant, SlotId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<BookingDto>>([
                new BookingDto(Guid.NewGuid(), FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind.Client, Guid.NewGuid(), SlotId, "Confirmed", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null),
            ]));
        _attendance.GetRosterForSlotAsync(Tenant.Value, SlotId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RosterDto(RosterStateKind.Sealed, Guid.NewGuid(), [], [])));

        var result = await _client.ResolveSubjectAsync(Tenant, SlotId, ClientId, Actor, CancellationToken.None);

        Assert.Equal("act.occurrence_already_sealed", result.ErrorCode);
    }

    [Fact]
    public async Task ResolveSubject_NoBookingAndSealed_Refuses()
    {
        _attendance.GetRosterForSlotAsync(Tenant.Value, SlotId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RosterDto(RosterStateKind.Sealed, Guid.NewGuid(), [], [])));

        var result = await _client.ResolveSubjectAsync(Tenant, SlotId, ClientId, Actor, CancellationToken.None);

        Assert.Null(result.Subject);
        Assert.Equal("act.occurrence_already_sealed", result.ErrorCode);
        await _booking.DidNotReceive().CreateBookingAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    // Not yet opened — no roster to attach a walk-in to, so a plain booking is created instead, the same
    // path /admin/bookings/new uses. A past occurrence whose conduct was never opened is refused by
    // Booking.Create itself (nowUtc >= slotStartUtc) — this test covers the FUTURE, succeeding half.
    [Fact]
    public async Task ResolveSubject_NotYetOpened_CreatesABooking()
    {
        var newBookingId = Guid.NewGuid();
        _attendance.GetRosterForSlotAsync(Tenant.Value, SlotId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RosterDto(RosterStateKind.NotOpen, null, [], [])));
        _schedule.GetAvailabilityAsync(Tenant, SlotId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ClassAvailabilityDto?>(new ClassAvailabilityDto(SlotId, DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(2), 10, 0, true, true)));
        _booking.CreateBookingAsync(Tenant, ClientId, SlotId, 10, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new BookingDto(newBookingId, FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind.Client, ClientId, SlotId, "Confirmed", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null)));

        var result = await _client.ResolveSubjectAsync(Tenant, SlotId, ClientId, Actor, CancellationToken.None);

        Assert.Equal(ClassPaymentSubjectKind.Booking, result.Subject!.Value.Kind);
        Assert.Equal(newBookingId, result.Subject!.Value.Id);
    }

    // Booking.Create's own past-slot refusal (via CreateBookingAsync) must surface as this call's refusal,
    // not throw past it — this is the sharpest gap the domain-design pass found: a past occurrence whose
    // conduct was never opened has neither a booking nor a walk-in path, and this is where that shows up.
    [Fact]
    public async Task ResolveSubject_NotYetOpened_ABookingRefusal_SurfacesAsThisCallsRefusal()
    {
        _attendance.GetRosterForSlotAsync(Tenant.Value, SlotId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RosterDto(RosterStateKind.NotOpen, null, [], [])));
        _schedule.GetAvailabilityAsync(Tenant, SlotId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ClassAvailabilityDto?>(new ClassAvailabilityDto(SlotId, DateTimeOffset.UtcNow.AddHours(-2), DateTimeOffset.UtcNow.AddHours(-1), 10, 0, true, true)));
        _booking.CreateBookingAsync(Tenant, ClientId, SlotId, 10, Arg.Any<CancellationToken>())
            .Returns(Task.FromException<BookingDto>(new InvalidOperationException("schedule.slot_start_in_past")));

        var result = await _client.ResolveSubjectAsync(Tenant, SlotId, ClientId, Actor, CancellationToken.None);

        Assert.Null(result.Subject);
        Assert.Equal("schedule.slot_start_in_past", result.ErrorCode);
    }

    [Fact]
    public async Task ResolveSubject_ConductingNow_AlreadyOnTheRosterAsAWalkIn_ReusesTheExistingPart()
    {
        var actorGuid = Guid.NewGuid();
        var partId = Guid.NewGuid();
        var occurrenceId = Guid.NewGuid();
        _attendance.GetRosterForSlotAsync(Tenant.Value, SlotId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RosterDto(RosterStateKind.Open, occurrenceId,
                [new RosterRowDto(ActRole.Student, actorGuid, "Олена Коваль", PartFulfilment.Present, CommitKind.WalkIn, PartId: partId)], [])));
        _crm.GetClientAsync(Tenant, ClientId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ClientDto?>(SeedClient(ClientId, actorGuid)));

        var result = await _client.ResolveSubjectAsync(Tenant, SlotId, ClientId, Actor, CancellationToken.None);

        Assert.Equal(ClassPaymentSubjectKind.WalkIn, result.Subject!.Value.Kind);
        Assert.Equal(partId, result.Subject!.Value.Id);
        await _attendance.DidNotReceive().AddWalkInAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    // The documented gap: no existing capability attaches an already-existing, actor-less CRM client to a
    // conducting occurrence as a walk-in (only a freshly-minted anonymous visitor can be added that way).
    [Fact]
    public async Task ResolveSubject_ConductingNow_ClientHasNoPlatformActor_Refuses()
    {
        _attendance.GetRosterForSlotAsync(Tenant.Value, SlotId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RosterDto(RosterStateKind.Open, Guid.NewGuid(), [], [])));
        _crm.GetClientAsync(Tenant, ClientId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ClientDto?>(SeedClient(ClientId, linkedActorId: null)));

        var result = await _client.ResolveSubjectAsync(Tenant, SlotId, ClientId, Actor, CancellationToken.None);

        Assert.Equal("checkout.client_has_no_platform_actor", result.ErrorCode);
        await _attendance.DidNotReceive().MayConductAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ResolveSubject_ConductingNow_OperatorIsNotTheConductor_Refuses()
    {
        var actorGuid = Guid.NewGuid();
        _attendance.GetRosterForSlotAsync(Tenant.Value, SlotId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RosterDto(RosterStateKind.Open, Guid.NewGuid(), [], [])));
        _crm.GetClientAsync(Tenant, ClientId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ClientDto?>(SeedClient(ClientId, actorGuid)));
        _attendance.MayConductAsync(Tenant.Value, SlotId, Actor.Value, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(false));

        var result = await _client.ResolveSubjectAsync(Tenant, SlotId, ClientId, Actor, CancellationToken.None);

        Assert.Equal("act.not_conductor", result.ErrorCode);
        await _attendance.DidNotReceive().AddWalkInAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ResolveSubject_ConductingNow_CreatesTheWalkIn_AndReadsBackItsPartId()
    {
        var actorGuid = Guid.NewGuid();
        var occurrenceId = Guid.NewGuid();
        var newPartId = Guid.NewGuid();
        _attendance.GetRosterForSlotAsync(Tenant.Value, SlotId, Arg.Any<CancellationToken>())
            .Returns(
                Task.FromResult(new RosterDto(RosterStateKind.Open, occurrenceId, [], [])),
                Task.FromResult(new RosterDto(RosterStateKind.Open, occurrenceId,
                    [new RosterRowDto(ActRole.Student, actorGuid, "Олена Коваль", PartFulfilment.Present, CommitKind.WalkIn, PartId: newPartId)], [])));
        _crm.GetClientAsync(Tenant, ClientId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ClientDto?>(SeedClient(ClientId, actorGuid)));
        _attendance.MayConductAsync(Tenant.Value, SlotId, Actor.Value, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(true));
        _attendance.AddWalkInAsync(Tenant.Value, occurrenceId, actorGuid, Actor.Value, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(RosterActionResult.Success()));

        var result = await _client.ResolveSubjectAsync(Tenant, SlotId, ClientId, Actor, CancellationToken.None);

        Assert.Equal(ClassPaymentSubjectKind.WalkIn, result.Subject!.Value.Kind);
        Assert.Equal(newPartId, result.Subject!.Value.Id);
    }

    [Fact]
    public async Task ResolveSubject_ConductingNow_AddWalkInRefusal_SurfacesAsThisCallsRefusal()
    {
        var actorGuid = Guid.NewGuid();
        var occurrenceId = Guid.NewGuid();
        _attendance.GetRosterForSlotAsync(Tenant.Value, SlotId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RosterDto(RosterStateKind.Open, occurrenceId, [], [])));
        _crm.GetClientAsync(Tenant, ClientId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ClientDto?>(SeedClient(ClientId, actorGuid)));
        _attendance.MayConductAsync(Tenant.Value, SlotId, Actor.Value, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(true));
        _attendance.AddWalkInAsync(Tenant.Value, occurrenceId, actorGuid, Actor.Value, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(RosterActionResult.Failed("act.occurrence_already_sealed")));

        var result = await _client.ResolveSubjectAsync(Tenant, SlotId, ClientId, Actor, CancellationToken.None);

        Assert.Equal("act.occurrence_already_sealed", result.ErrorCode);
    }

    private static ClientDto SeedClient(Guid id, Guid? linkedActorId) =>
        new(id, "Олена", "Коваль", "olena@example.com", null, "Active", GdprConsentGiven: true, IsErased: false, LinkedActorId: linkedActorId);
}
