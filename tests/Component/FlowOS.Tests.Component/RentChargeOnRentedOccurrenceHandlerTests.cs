using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Leasing;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #4647 / DEC-094 rule 5 — a class created under a live host grant owes the venue its fixed rent.
//
// The payload is produced by SERIALIZING THE REAL ScheduleCreated, never by hand-writing the JSON this
// handler happens to expect, for the reason LeasedHostGrantProjectionHandlerTests gives: the two sides
// are a record in one module and a private decoder in another, connected by nothing the compiler checks.
// This one has a sharper edge than most — SlotOwner.Kind crosses the wire as an ORDINAL, so a fixture
// that hand-wrote "Practitioner" would pass while the live drain read Studio.
public sealed class RentChargeOnRentedOccurrenceHandlerTests
{
    private readonly TenantId _landlord = TenantId.New();
    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly ScheduleSlotId _slotId = ScheduleSlotId.New();
    private readonly Guid _hallId = Guid.NewGuid();
    private readonly Guid _leaseId = Guid.NewGuid();
    // #4653 — anchored to the CLOCK, not to a calendar date. The redelivery regression below needs "the
    // creation happened, and its lease lapsed, both before now" to be true at every wall clock. With the
    // hardcoded 2026-09-10T09:00Z it was true only until that date arrived: for the ~25 hours real time
    // spent inside the fixture's own window, an implementation that read UtcNow in the repository — the
    // exact defect that test exists to catch — would have been handed the grant and passed. A regression
    // test that stops discriminating on a particular Tuesday is worse than none, because it still reports
    // green. (Caught in code review of this change.)
    private readonly DateTimeOffset _createdAt = DateTimeOffset.UtcNow.AddDays(-30);

    private OutboxMessage CreatedMessage(SlotOwner owner, Guid? hallId = null) =>
        OutboxMessage.For(
            _landlord,
            typeof(ScheduleCreated).FullName!,
            JsonSerializer.Serialize(new ScheduleCreated(
                _landlord,
                _slotId,
                _createdAt,
                Capacity: 12,
                Title: "Ранкова практика",
                StartUtc: _createdAt.AddDays(3),
                EndUtc: _createdAt.AddDays(3).AddHours(1),
                Location: "Велика зала",
                HallId: hallId ?? _hallId,
                Owner: owner)),
            _createdAt);

    private LeasedHostGrant Grant(long rateKopecks, Guid? hallId = null) =>
        LeasedHostGrant.Project(
            _leaseId, _landlord, _teacher,
            hallId is null ? new HallId(_hallId) : new HallId(hallId.Value),
            rateKopecks,
            _createdAt.AddDays(-1),
            _createdAt.AddDays(30),
            _createdAt.AddDays(-1));

    private (RentChargeOnScheduleCreatedHandler Handler, IRentChargeRepository Charges) Raiser(
        params LeasedHostGrant[] grants) => RaiserWithTerms(null, grants);

    private (RentChargeOnScheduleCreatedHandler Handler, IRentChargeRepository Charges) RaiserWithTerms(
        RentalTerms? terms,
        params LeasedHostGrant[] grants) => RaiserOver(null, terms, grants);

    private (RentChargeOnScheduleCreatedHandler Handler, IRentChargeRepository Charges) RaiserOver(
        IScheduleSlotRepository? slots,
        RentalTerms? terms,
        params LeasedHostGrant[] grants)
    {
        var grantRepo = Substitute.For<ILeasedHostGrantRepository>();

        // #4653 — the stub APPLIES the window it is asked about instead of answering with everything. A
        // stub that ignored the instant would return the same grants whatever the handler passed, so the
        // handler could ask about `now` instead of the creation's own moment and every test here would
        // still be green — the defect this parameter exists to make impossible would be invisible in the
        // one suite that covers it.
        grantRepo.ListForActorAsync(_landlord, _teacher, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var asOf = call.Arg<DateTimeOffset>();
                return (IReadOnlyList<LeasedHostGrant>)grants
                    // All three terms the real query filters on, tombstone included — the two doubles must
                    // not disagree about what the database would have returned, or the first test to seed
                    // an ended grant learns something untrue here.
                    .Where(g => g.EndedAtUtc is null && g.EffectiveFromUtc <= asOf && asOf < g.EffectiveToUtc)
                    .ToList();
            });

        var charges = Substitute.For<IRentChargeRepository>();
        charges.FindByOccurrenceAsync(_landlord, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((RentCharge?)null);

        // The waiver finds the charge the raiser just added, the way the real repository would.
        charges.AddAsync(Arg.Any<RentCharge>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var added = call.Arg<RentCharge>();
                charges.FindByOccurrenceAsync(_landlord, added.OccurrenceRef, Arg.Any<CancellationToken>()).Returns(added);
                charges.FindAsync(_landlord, added.Id, Arg.Any<CancellationToken>()).Returns(added);
                return Task.CompletedTask;
            });

        var termsRepo = Substitute.For<IRentalTermsRepository>();
        termsRepo.ResolveAsync(_landlord, _hallId, Arg.Any<CancellationToken>()).Returns(terms);

        return (new RentChargeOnScheduleCreatedHandler(
            grantRepo,
            termsRepo,
            new RecordRentChargeHandler(charges, TimeProvider.System),
            new WaiveRentChargeHandler(charges, TimeProvider.System),
            slots ?? Substitute.For<IScheduleSlotRepository>(),
            NullLogger<RentChargeOnScheduleCreatedHandler>.Instance), charges);
    }

    private static RentalTerms TermsFreeFor(params Guid[] teachers) =>
        RentalTerms.Create(
            TenantId.New(), hallId: null, hourPriceKopecks: 35_000, eveningPriceKopecks: 40_000,
            RentalTerms.DefaultEveningFrom, RentalHours.MinutesInDay, false, ConfirmationMode.Manual, 24,
            teachers, RentalHours.AllDay, isRentable: true, DateTimeOffset.UtcNow);

    private static RentCharge? Recorded(IRentChargeRepository charges) =>
        charges.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(IRentChargeRepository.AddAsync))
            .Select(c => c.GetArguments()[0] as RentCharge)
            .SingleOrDefault();

    // #12371 — the cancellation was handled first and found no charge. A class cancelled in time raises none; one cancelled later than
    // the hall's window keeps its obligation (DEC-228 item 4), whichever of the two events was handled first.
    [Theory]
    [InlineData(720, false)]
    [InlineData(1, true)]
    public async Task AClassAlreadyCancelled_IsChargedOnlyWhenTheCancellationWasLate(int hoursBeforeStart, bool charged)
    {
        var start = new DateTimeOffset(2099, 1, 1, 10, 0, 0, TimeSpan.Zero);
        var cancelledAt = start.AddHours(-hoursBeforeStart);
        var slot = ScheduleSlot.Create(
            _landlord, "Ранкова практика", new TimeRange(start, start.AddHours(1)), 12, "Hatha", new HallId(_hallId),
            ownedBy: SlotOwner.Practitioner(_teacher));
        slot.Cancel("sick", cancelledAt);
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindAsync(Arg.Any<ScheduleSlotId>(), _landlord, Arg.Any<CancellationToken>()).Returns(slot);
        var (handler, charges) = RaiserOver(slots, TermsFreeFor(), Grant(50_000));

        await handler.HandleAsync(CreatedMessage(SlotOwner.Practitioner(_teacher)), CancellationToken.None);

        Assert.Equal(charged, Recorded(charges) is not null);
    }

    [Fact]
    public async Task APractitionerClassUnderALiveGrant_RecordsOneChargeAtTheGrantsRate()
    {
        var (handler, charges) = Raiser(Grant(50_000));

        await handler.HandleAsync(CreatedMessage(SlotOwner.Practitioner(_teacher)), CancellationToken.None);

        var charge = Recorded(charges);
        Assert.NotNull(charge);
        Assert.Equal(_landlord, charge.TenantId);
        Assert.Equal(RentPayer.Practitioner(_teacher), charge.Payer);
        Assert.Equal(HostLeaseId.From(_leaseId), charge.LeaseId);
        Assert.Equal($"slot-{_slotId.Value}", charge.OccurrenceRef);
        Assert.Equal(50_000, charge.AmountKopecks);
        Assert.Equal(RentChargeStatus.Due, charge.Status);
    }

    // The venue and the earner are the same party, so a charge would be the studio invoicing itself.
    [Fact]
    public async Task AStudioOwnedClass_RecordsNothing()
    {
        var (handler, charges) = Raiser(Grant(50_000));

        await handler.HandleAsync(CreatedMessage(SlotOwner.Studio(_landlord)), CancellationToken.None);

        Assert.Null(Recorded(charges));
    }

    // A free lease is not a forgiven one (DEC-096): the absence of a charge IS the record of a free grant,
    // and a zero-amount receivable could never be settled into anything.
    [Fact]
    public async Task AGrantWithARateOfZero_RecordsNothing()
    {
        var (handler, charges) = Raiser(Grant(0));

        await handler.HandleAsync(CreatedMessage(SlotOwner.Practitioner(_teacher)), CancellationToken.None);

        Assert.Null(Recorded(charges));
    }

    [Fact]
    public async Task AGrantScopedToAnotherHall_RecordsNothing()
    {
        var (handler, charges) = Raiser(Grant(50_000, hallId: Guid.NewGuid()));

        await handler.HandleAsync(CreatedMessage(SlotOwner.Practitioner(_teacher)), CancellationToken.None);

        Assert.Null(Recorded(charges));
    }

    // #4653 — THE REGRESSION the instant-as-a-parameter exists for. The window filter moved into SQL, and
    // the naive version of that change reads the clock inside the repository. Here the lease lapsed long
    // before "now" and the creation being drained is an old one from inside it — a redelivery, which the
    // outbox produces by design. Asking for grants live NOW returns nothing and the landlord silently
    // loses a receivable they are owed; asking about the creation's own instant returns the grant that
    // authorised it.
    [Fact]
    public async Task ARedeliveredCreationWhoseLeaseHasSinceLapsed_IsStillChargedUnderThatLease()
    {
        var lapsedGrant = LeasedHostGrant.Project(
            _leaseId, _landlord, _teacher, new HallId(_hallId), 50_000,
            _createdAt.AddDays(-1),
            // Ends an hour after the creation: live when the slot was made, long over by any later clock.
            _createdAt.AddHours(1),
            _createdAt.AddDays(-1));

        var (handler, charges) = Raiser(lapsedGrant);

        await handler.HandleAsync(CreatedMessage(SlotOwner.Practitioner(_teacher)), CancellationToken.None);

        var charge = Recorded(charges);
        Assert.NotNull(charge);
        Assert.Equal(50_000, charge.AmountKopecks);
        Assert.Equal(HostLeaseId.From(_leaseId), charge.LeaseId);
    }

    // The negative half of the same window: a grant already over WHEN THE SLOT WAS CREATED authorises
    // nothing. It guards AuthorisesAt's window test, NOT the new asOfUtc parameter — both a correct
    // implementation and one reading its own clock refuse this grant, so it discriminates between "the
    // window is checked at all" and "everything is returned", which is what it is here for. The parameter
    // itself is guarded by the redelivery test above, and only by it.
    [Fact]
    public async Task AGrantThatHadAlreadyLapsedAtTheMomentOfCreation_RecordsNothing()
    {
        var expiredBeforeCreation = LeasedHostGrant.Project(
            _leaseId, _landlord, _teacher, new HallId(_hallId), 50_000,
            _createdAt.AddDays(-30),
            _createdAt.AddDays(-2),
            _createdAt.AddDays(-30));

        var (handler, charges) = Raiser(expiredBeforeCreation);

        await handler.HandleAsync(CreatedMessage(SlotOwner.Practitioner(_teacher)), CancellationToken.None);

        Assert.Null(Recorded(charges));
    }

    // The grant is read at the moment of CREATION, which is the moment CreateScheduleSlotHandler read to
    // decide the slot was the practitioner's — not at the class's start. A class booked past the lease's
    // end is still rented under the lease that authorised it.
    [Fact]
    public async Task AClassStartingAfterTheLeaseEnds_IsStillChargedUnderTheLeaseThatAuthorisedIt()
    {
        var expiringGrant = LeasedHostGrant.Project(
            _leaseId, _landlord, _teacher, new HallId(_hallId), 50_000,
            _createdAt.AddDays(-1), _createdAt.AddDays(1), _createdAt.AddDays(-1));
        var (handler, charges) = Raiser(expiringGrant);

        await handler.HandleAsync(CreatedMessage(SlotOwner.Practitioner(_teacher)), CancellationToken.None);

        Assert.Equal(50_000, Recorded(charges)?.AmountKopecks);
    }

    // The outbox delivers at least once. RecordRentChargeHandler is idempotent on the occurrence ref, so a
    // redelivery must return the charge that exists rather than add a second receivable.
    [Fact]
    public async Task Redelivery_AddsNoSecondCharge()
    {
        var (handler, charges) = Raiser(Grant(50_000));
        await handler.HandleAsync(CreatedMessage(SlotOwner.Practitioner(_teacher)), CancellationToken.None);

        var first = Recorded(charges);
        Assert.NotNull(first);
        charges.FindByOccurrenceAsync(_landlord, $"slot-{_slotId.Value}", Arg.Any<CancellationToken>())
            .Returns(first);

        await handler.HandleAsync(CreatedMessage(SlotOwner.Practitioner(_teacher)), CancellationToken.None);

        await charges.Received(1).AddAsync(Arg.Any<RentCharge>(), Arg.Any<CancellationToken>());
    }

    // «Безкоштовно для» (DEC-228): the charge is raised and forgiven, so the landlord's list keeps what was
    // given up. Not raising it would leave no trace of the free hour.
    [Fact]
    public async Task ATeacherOnTheFreeForList_GetsAWaivedCharge()
    {
        var (handler, charges) = RaiserWithTerms(TermsFreeFor(_teacher.Value), Grant(50_000));

        await handler.HandleAsync(CreatedMessage(SlotOwner.Practitioner(_teacher)), CancellationToken.None);

        var charge = Recorded(charges);
        Assert.NotNull(charge);
        Assert.Equal(RentChargeStatus.Waived, charge.Status);
        Assert.Equal(RentChargeOnScheduleCreatedHandler.FreeForReasonCode, charge.TerminalReasonCode);
        Assert.Equal(50_000, charge.AmountKopecks);
    }

    [Fact]
    public async Task ATeacherNotOnTheFreeForList_StaysDue()
    {
        var (handler, charges) = RaiserWithTerms(TermsFreeFor(Guid.NewGuid()), Grant(50_000));

        await handler.HandleAsync(CreatedMessage(SlotOwner.Practitioner(_teacher)), CancellationToken.None);

        Assert.Equal(RentChargeStatus.Due, Recorded(charges)?.Status);
    }

    // A free LEASE still raises nothing (existing behaviour kept): the free-for list does not turn a zero
    // rate into a waived zero.
    [Fact]
    public async Task AFreeForTeacherUnderAZeroRateLease_StillRecordsNothing()
    {
        var (handler, charges) = RaiserWithTerms(TermsFreeFor(_teacher.Value), Grant(0));

        await handler.HandleAsync(CreatedMessage(SlotOwner.Practitioner(_teacher)), CancellationToken.None);

        Assert.Null(Recorded(charges));
    }

    // The redelivery finds the charge already Waived and must neither throw "already_terminal" nor add a second.
    [Fact]
    public async Task RedeliveryOfAWaivedCharge_ChangesNothing()
    {
        var (handler, charges) = RaiserWithTerms(TermsFreeFor(_teacher.Value), Grant(50_000));
        await handler.HandleAsync(CreatedMessage(SlotOwner.Practitioner(_teacher)), CancellationToken.None);

        await handler.HandleAsync(CreatedMessage(SlotOwner.Practitioner(_teacher)), CancellationToken.None);

        await charges.Received(1).AddAsync(Arg.Any<RentCharge>(), Arg.Any<CancellationToken>());
        Assert.Equal(RentChargeStatus.Waived, Recorded(charges)?.Status);
    }

    // The raiser commits the Due charge and the waiver in two steps. When the first delivery died between them,
    // the redelivery finds a charge that is Due and must still waive it — Record returns the existing one.
    [Fact]
    public async Task AFreeForChargeLeftDueByAnInterruptedFirstDelivery_IsWaivedOnRedelivery()
    {
        var (handler, charges) = RaiserWithTerms(TermsFreeFor(_teacher.Value), Grant(50_000));
        var leftDue = RentCharge.Record(
            _landlord, RentPayer.Practitioner(_teacher), HostLeaseId.From(_leaseId),
            $"slot-{_slotId.Value}", 50_000, _createdAt);
        charges.FindByOccurrenceAsync(_landlord, $"slot-{_slotId.Value}", Arg.Any<CancellationToken>()).Returns(leftDue);
        charges.FindAsync(_landlord, leftDue.Id, Arg.Any<CancellationToken>()).Returns(leftDue);

        await handler.HandleAsync(CreatedMessage(SlotOwner.Practitioner(_teacher)), CancellationToken.None);

        Assert.Equal(RentChargeStatus.Waived, leftDue.Status);
        await charges.DidNotReceive().AddAsync(Arg.Any<RentCharge>(), Arg.Any<CancellationToken>());
    }

    // A slot whose owner is a practitioner but whose grant the projection has since dropped: nothing to
    // read a rate from, and DEC-098 forbids inventing one.
    [Fact]
    public async Task NoGrantAtAll_RecordsNothing()
    {
        var (handler, charges) = Raiser();

        await handler.HandleAsync(CreatedMessage(SlotOwner.Practitioner(_teacher)), CancellationToken.None);

        Assert.Null(Recorded(charges));
    }

    // Anchored to the CLOCK because ScheduleSlot.Create refuses a start in the past by the real clock, and
    // every cancellation instant below is stated relative to this start.
    private readonly DateTimeOffset _classStart = DateTimeOffset.UtcNow.AddDays(10);

    private OutboxMessage CancelledMessage(string reasonCode = "instructor_ill", TimeSpan? beforeStart = null) =>
        OutboxMessage.For(
            _landlord,
            typeof(ClassCancelled).FullName!,
            JsonSerializer.Serialize(new ClassCancelled(
                _landlord, _slotId, _classStart - (beforeStart ?? TimeSpan.FromDays(5)), reasonCode, WasBookingOpen: true)),
            _createdAt.AddDays(1));

    private RentCharge DueCharge() =>
        RentCharge.Record(
            _landlord,
            RentPayer.Practitioner(_teacher),
            HostLeaseId.From(_leaseId),
            $"slot-{_slotId.Value}",
            50_000,
            _createdAt);

    private static RentalTerms TermsWithFreeCancel(int hours, Guid? hallId = null) =>
        RentalTerms.Create(
            TenantId.New(), hallId, hourPriceKopecks: 35_000, eveningPriceKopecks: 35_000,
            RentalTerms.DefaultEveningFrom, RentalHours.MinutesInDay, false, ConfirmationMode.Manual, hours, [], RentalHours.AllDay, isRentable: true, DateTimeOffset.UtcNow);

    // `terms` is what the repository resolves for the slot's hall; `slotReadable: false` is the degenerate
    // case of a slot the handler cannot find.
    private (RentChargeOnClassCancelledHandler Handler, IRentChargeRepository Charges) Canceller(
        RentCharge? existing, RentalTerms? terms = null, bool slotReadable = true)
    {
        var charges = Substitute.For<IRentChargeRepository>();
        charges.FindByOccurrenceAsync(_landlord, $"slot-{_slotId.Value}", Arg.Any<CancellationToken>())
            .Returns(existing);
        if (existing is not null)
            charges.FindAsync(_landlord, existing.Id, Arg.Any<CancellationToken>()).Returns(existing);

        var slot = ScheduleSlot.Create(
            _landlord, "Ранкова практика", new TimeRange(_classStart, _classStart.AddHours(1)), capacity: 10,
            discipline: "yoga", new HallId(_hallId), instructorId: null);
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindAsync(_slotId, _landlord, Arg.Any<CancellationToken>())
            .Returns(slotReadable ? slot : null);

        var termsRepo = Substitute.For<IRentalTermsRepository>();
        termsRepo.ResolveAsync(_landlord, _hallId, Arg.Any<CancellationToken>()).Returns(terms);

        return (new RentChargeOnClassCancelledHandler(
            charges, termsRepo, slots, new CancelRentChargeHandler(charges, TimeProvider.System),
            NullLogger<RentChargeOnClassCancelledHandler>.Instance), charges);
    }

    // DEC-228 item 4 — the free-cancel window, both sides and the instant between them.
    [Fact]
    public async Task CancellingEarlierThanTheWindow_CancelsTheCharge()
    {
        var charge = DueCharge();
        var (handler, _) = Canceller(charge, TermsWithFreeCancel(48));

        await handler.HandleAsync(CancelledMessage(beforeStart: TimeSpan.FromHours(72)), CancellationToken.None);

        Assert.Equal(RentChargeStatus.Cancelled, charge.Status);
    }

    [Fact]
    public async Task CancellingLaterThanTheWindow_LeavesTheChargeDue()
    {
        var charge = DueCharge();
        var (handler, charges) = Canceller(charge, TermsWithFreeCancel(48));

        await handler.HandleAsync(CancelledMessage(beforeStart: TimeSpan.FromHours(47)), CancellationToken.None);

        Assert.Equal(RentChargeStatus.Due, charge.Status);
        await charges.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CancellingExactlyAtTheWindowEdge_IsStillFree()
    {
        var charge = DueCharge();
        var (handler, _) = Canceller(charge, TermsWithFreeCancel(48));

        await handler.HandleAsync(CancelledMessage(beforeStart: TimeSpan.FromHours(48)), CancellationToken.None);

        Assert.Equal(RentChargeStatus.Cancelled, charge.Status);
    }

    // DEC-362 B-1 — a studio that never set terms has no window and the domain invents none: the charge is cancelled at any hour,
    // as it was before the window existed.
    [Theory]
    [InlineData(1)]
    [InlineData(23)]
    [InlineData(25)]
    public async Task WithNoTermsAtAll_ThereIsNoWindow_TheChargeIsCancelled(int hoursBeforeStart)
    {
        var charge = DueCharge();
        var (handler, _) = Canceller(charge, terms: null);

        await handler.HandleAsync(CancelledMessage(beforeStart: TimeSpan.FromHours(hoursBeforeStart)), CancellationToken.None);

        Assert.Equal(RentChargeStatus.Cancelled, charge.Status);
    }

    // Unreadable slot: the behaviour this handler had before the window existed (cancel), not a silent charge.
    [Fact]
    public async Task ASlotThatCannotBeRead_KeepsTheOldBehaviourAndCancels()
    {
        var charge = DueCharge();
        var (handler, _) = Canceller(charge, TermsWithFreeCancel(48), slotReadable: false);

        await handler.HandleAsync(CancelledMessage(beforeStart: TimeSpan.FromHours(1)), CancellationToken.None);

        Assert.Equal(RentChargeStatus.Cancelled, charge.Status);
    }

    // DEC-096 — the occurrence never happened, so nothing was ever owed. Cancel, never Waive.
    [Fact]
    public async Task CancellingTheClass_CancelsItsCharge()
    {
        var charge = DueCharge();
        var (handler, _) = Canceller(charge);

        await handler.HandleAsync(CancelledMessage(), CancellationToken.None);

        Assert.Equal(RentChargeStatus.Cancelled, charge.Status);
        Assert.Equal("instructor_ill", charge.TerminalReasonCode);
    }

    // A second delivery must be a no-op, not the "rent_charge.already_terminal" the aggregate would throw.
    [Fact]
    public async Task CancellationRedelivery_LeavesTheChargeAloneInsteadOfThrowing()
    {
        var charge = DueCharge();
        var (handler, _) = Canceller(charge);
        await handler.HandleAsync(CancelledMessage(), CancellationToken.None);

        await handler.HandleAsync(CancelledMessage(), CancellationToken.None);

        Assert.Equal(RentChargeStatus.Cancelled, charge.Status);
    }

    // A settled charge asserts something the landlord already said happened; cancelling it would rewrite
    // that. The overwhelmingly common case is the one below it: a studio-owned class rented nothing.
    [Fact]
    public async Task ASettledCharge_IsLeftAlone()
    {
        var charge = DueCharge();
        charge.Settle(_createdAt.AddHours(1));
        var (handler, _) = Canceller(charge);

        await handler.HandleAsync(CancelledMessage(), CancellationToken.None);

        Assert.Equal(RentChargeStatus.Settled, charge.Status);
    }

    // ClassCancelled's ReasonCode is unbounded free text (the 120-char cap is client-side only) and
    // RentCharge.TerminalReasonCode is varchar(256). Left unclamped, the overflow does not merely lose a
    // reason: it fails the whole ClassCancelled MESSAGE, taking the calendar removal and the studio
    // announcement down with it — OutboxDrainer runs a message's subscribers in one try block.
    [Fact]
    public async Task AReasonCodeLongerThanTheColumn_IsClampedInsteadOfPoisoningTheMessage()
    {
        var charge = DueCharge();
        var (handler, _) = Canceller(charge);

        await handler.HandleAsync(CancelledMessage(new string('x', 400)), CancellationToken.None);

        Assert.Equal(RentChargeStatus.Cancelled, charge.Status);
        Assert.Equal(256, charge.TerminalReasonCode?.Length);
    }

    // Blank is not a reason, and RentCharge.Cancel refuses one.
    [Fact]
    public async Task ABlankReasonCode_FallsBackToANamedOne()
    {
        var charge = DueCharge();
        var (handler, _) = Canceller(charge);

        await handler.HandleAsync(CancelledMessage("   "), CancellationToken.None);

        Assert.Equal("occurrence_cancelled", charge.TerminalReasonCode);
    }

    [Fact]
    public async Task CancellingAClassThatRentedNothing_IsANoOp()
    {
        var (handler, charges) = Canceller(existing: null);

        await handler.HandleAsync(CancelledMessage(), CancellationToken.None);

        await charges.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
