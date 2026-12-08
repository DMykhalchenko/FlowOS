using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Web.Leasing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #4647 / DEC-094 rule 5 — the rent a rented occurrence owes the venue, end to end.
//
// The component suite around these handlers substitutes both repositories, so it can prove the decisions
// (practitioner vs studio, rate vs zero, hall scope) but not the four links that actually carry a charge
// into the landlord's books, which are exactly the links WaitlistPromotionThroughTheOutboxTests was
// written for after #2555 shipped green tests over a reaction that never fired:
//
//   1. ScheduleCreated serialises into a shape RentChargeOnScheduleCreatedHandler can read — including
//      SlotOwner.Kind, which crosses the wire as an ORDINAL, so a hand-written "Practitioner" would pass
//      a fixture and read as Studio in production.
//   2. The type name the interceptor writes equals the string the handler subscribes with.
//   3. The drainer routes it, and the charge PERSISTS in Postgres.
//   4. A redelivery leaves one row — held by the handler's read AND by the unique index beneath it.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class RentChargeThroughTheOutboxTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);
    private readonly TenantId _landlord = new(Guid.NewGuid());
    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly HallId _hall = HallId.New();

    public RentChargeThroughTheOutboxTests(OutboxFixture db) => _db = db;

    private SchedulingDbContext Scheduling() => new(new DbContextOptionsBuilder<SchedulingDbContext>()
        .UseNpgsql(_db.ConnectionString).AddInterceptors(_interceptor).Options);

    private LeasingDbContext Leasing() => new(new DbContextOptionsBuilder<LeasingDbContext>()
        .UseNpgsql(_db.ConnectionString).AddInterceptors(_interceptor).Options);

    private OutboxDbContext Log() => new(new DbContextOptionsBuilder<OutboxDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task AClassCreatedUnderALiveGrant_LandsOneChargeInTheLandlordsBooks()
    {
        await GrantAsync(rateKopecks: 50_000);
        var slotId = await CreateClassAsync(SlotOwner.Practitioner(_teacher));

        await DrainAsync();

        var charge = await SingleChargeAsync();
        Assert.NotNull(charge);
        Assert.Equal(_landlord, charge.TenantId);
        Assert.Equal(RentPayer.Practitioner(_teacher), charge.Payer);
        Assert.Equal($"slot-{slotId.Value}", charge.OccurrenceRef);
        Assert.Equal(50_000, charge.AmountKopecks);
        Assert.Equal(RentChargeStatus.Due, charge.Status);
    }

    // Delivery is at-least-once, so the drain WILL hand over the same creation twice — exactly as a crash
    // between the call and the handled stamp would. One occurrence, one receivable.
    [Fact]
    public async Task ReplayingTheSameCreation_LeavesOneCharge()
    {
        await GrantAsync(rateKopecks: 50_000);
        await CreateClassAsync(SlotOwner.Practitioner(_teacher));

        await DrainAsync();
        await ResetHandledStampAsync("ScheduleCreated");
        await DrainAsync();

        await using var leasing = Leasing();
        Assert.Equal(1, await leasing.RentCharges.CountAsync(c => c.TenantId == _landlord));
    }

    // The venue and the earner are the same party — nothing is rented, so nothing is owed.
    [Fact]
    public async Task AStudioOwnedClass_LandsNoCharge()
    {
        await GrantAsync(rateKopecks: 50_000);
        await CreateClassAsync(SlotOwner.Studio(_landlord));

        await DrainAsync();

        Assert.Null(await SingleChargeAsync());
    }

    // A free lease is not a forgiven one (DEC-096): no row at all, rather than a zero one that could
    // never be settled into anything.
    [Fact]
    public async Task AGrantWithARateOfZero_LandsNoCharge()
    {
        await GrantAsync(rateKopecks: 0);
        await CreateClassAsync(SlotOwner.Practitioner(_teacher));

        await DrainAsync();

        Assert.Null(await SingleChargeAsync());
    }

    // DEC-096 — the occurrence never happened, so nothing was ever owed for it.
    [Fact]
    public async Task CancellingTheClass_CancelsItsCharge()
    {
        await GrantAsync(rateKopecks: 50_000);
        var slotId = await CreateClassAsync(SlotOwner.Practitioner(_teacher));
        await DrainAsync();

        await using (var scheduling = Scheduling())
        {
            var slot = await scheduling.ScheduleSlots.SingleAsync(s => s.Id == slotId);
            slot.Cancel("instructor_ill", DateTimeOffset.UtcNow);
            await scheduling.SaveChangesAsync();
        }

        await DrainAsync();

        var charge = await SingleChargeAsync();
        Assert.NotNull(charge);
        Assert.Equal(RentChargeStatus.Cancelled, charge.Status);
        Assert.Equal("instructor_ill", charge.TerminalReasonCode);
    }

    // A second cancellation must be a no-op, not the "rent_charge.already_terminal" the aggregate throws:
    // a handler that threw here would fail the drain forever on a row it can never get past.
    [Fact]
    public async Task ReplayingTheCancellation_LeavesTheChargeCancelledInsteadOfThrowing()
    {
        await GrantAsync(rateKopecks: 50_000);
        var slotId = await CreateClassAsync(SlotOwner.Practitioner(_teacher));
        await DrainAsync();

        await using (var scheduling = Scheduling())
        {
            var slot = await scheduling.ScheduleSlots.SingleAsync(s => s.Id == slotId);
            slot.Cancel("instructor_ill", DateTimeOffset.UtcNow);
            await scheduling.SaveChangesAsync();
        }

        await DrainAsync();
        await ResetHandledStampAsync("ClassCancelled");
        await DrainAsync();

        Assert.Equal(RentChargeStatus.Cancelled, (await SingleChargeAsync())?.Status);
    }

    // DEC-228 item 4 — the other side of the window, against the real slot read: a class that starts in six
    // hours and is cancelled now is inside the studio's 24 h, so the obligation stays.
    [Fact]
    public async Task CancellingInsideTheFreeCancelWindow_LeavesTheChargeDue()
    {
        await GrantAsync(rateKopecks: 50_000);
        await SaveTermsAsync(hallId: null, freeCancelHours: 24);
        var slotId = await CreateClassAsync(SlotOwner.Practitioner(_teacher), DateTimeOffset.UtcNow.AddHours(6));
        await DrainAsync();

        await CancelClassAsync(slotId);
        await DrainAsync();

        Assert.Equal(RentChargeStatus.Due, (await SingleChargeAsync())?.Status);
    }

    // The window is the HALL's: a hall that asks for 72 h makes a cancellation two days out late, which the
    // studio-wide default would have let go. Also proves the terms row round-trips through Postgres.
    [Fact]
    public async Task TheHallsOwnTermsDecideTheWindow()
    {
        await GrantAsync(rateKopecks: 50_000);
        await SaveTermsAsync(hallId: _hall.Value, freeCancelHours: 72);
        var slotId = await CreateClassAsync(SlotOwner.Practitioner(_teacher), DateTimeOffset.UtcNow.AddDays(2));
        await DrainAsync();

        await CancelClassAsync(slotId);
        await DrainAsync();

        Assert.Equal(RentChargeStatus.Due, (await SingleChargeAsync())?.Status);
    }

    [Fact]
    public async Task ATeacherOnTheFreeForList_IsWaivedInTheLandlordsBooks()
    {
        await GrantAsync(rateKopecks: 50_000);
        await SaveTermsAsync(hallId: null, freeCancelHours: 24, freeFor: [_teacher.Value]);
        await CreateClassAsync(SlotOwner.Practitioner(_teacher));

        await DrainAsync();

        var charge = await SingleChargeAsync();
        Assert.Equal(RentChargeStatus.Waived, charge?.Status);
        Assert.Equal(50_000, charge?.AmountKopecks);
    }

    private async Task CancelClassAsync(ScheduleSlotId slotId)
    {
        await using var scheduling = Scheduling();
        var slot = await scheduling.ScheduleSlots.SingleAsync(s => s.Id == slotId);
        slot.Cancel("instructor_ill", DateTimeOffset.UtcNow);
        await scheduling.SaveChangesAsync();
    }

    private async Task SaveTermsAsync(Guid? hallId, int freeCancelHours, IEnumerable<Guid>? freeFor = null)
    {
        await using var leasing = Leasing();
        await new SetRentalTermsHandler(new RentalTermsRepository(leasing), new NoQuota(), new OneHall(_hall.Value), TimeProvider.System).HandleAsync(
            new SetRentalTermsCommand(
                _landlord, hallId, 35_000, 45_000, RentalTerms.DefaultEveningFrom, RentalHours.MinutesInDay, false, ConfirmationMode.Manual,
                freeCancelHours, (freeFor ?? []).ToList(), RentalHours.AllDay, IsRentable: true),
            CancellationToken.None);
    }

    // Three days out: a cancellation made now is earlier than the default 24 h window, so it is free. The late
    // case builds its own class starting inside the window.
    private static DateTimeOffset ClassStartUtc => DateTimeOffset.UtcNow.AddDays(3);

    // The grant as the projection holds it — written directly, because what is under test here is the
    // rent raiser, not LeasedHostGrantOnLeaseActivatedHandler (which has its own suite).
    private async Task GrantAsync(long rateKopecks)
    {
        await using var scheduling = Scheduling();
        scheduling.LeasedHostGrants.Add(LeasedHostGrant.Project(
            Guid.NewGuid(),
            _landlord,
            _teacher,
            _hall,
            rateKopecks,
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddDays(30),
            DateTimeOffset.UtcNow.AddDays(-1)));
        await scheduling.SaveChangesAsync();
    }

    private async Task<ScheduleSlotId> CreateClassAsync(SlotOwner owner, DateTimeOffset? startUtc = null)
    {
        var start = startUtc ?? ClassStartUtc;
        await using var scheduling = Scheduling();
        var slot = ScheduleSlot.Create(
            _landlord,
            "Ранкова практика",
            new TimeRange(start, start.AddHours(1)),
            capacity: 12,
            discipline: "Hatha Yoga",
            hallId: _hall,
            ownedBy: owner);

        scheduling.ScheduleSlots.Add(slot);
        await scheduling.SaveChangesAsync();

        return slot.Id;
    }

    // The real drainer, the real handlers, the real repositories, against the real database. Nothing here
    // is told what the payload looks like: routing is by the event's own type name.
    private async Task<int> DrainAsync()
    {
        await using var scheduling = Scheduling();
        await using var leasing = Leasing();
        await using var log = Log();

        var charges = new RentChargeRepository(leasing);

        var terms = new RentalTermsRepository(leasing);

        var raise = new RentChargeOnScheduleCreatedHandler(
            new LeasedHostGrantRepository(scheduling),
            terms,
            new RecordRentChargeHandler(charges, TimeProvider.System),
            new WaiveRentChargeHandler(charges, TimeProvider.System),
            new ScheduleSlotRepository(scheduling),
            NullLogger<RentChargeOnScheduleCreatedHandler>.Instance);

        var cancel = new RentChargeOnClassCancelledHandler(
            charges,
            terms,
            new ScheduleSlotRepository(scheduling),
            new CancelRentChargeHandler(charges, TimeProvider.System),
            NullLogger<RentChargeOnClassCancelledHandler>.Instance);

        var drainer = new OutboxDrainer(
            log, [raise, cancel], TimeProvider.System, NullLogger<OutboxDrainer>.Instance);

        return await drainer.DrainAsync(batchSize: 50, CancellationToken.None);
    }

    // #4653 — the window filter moved into SQL, and until this test nothing in any suite ran it against a
    // database: both remaining doubles reimplement the predicate by hand, so a boundary written the wrong
    // way round (`<=` where `<` was meant) or a dropped tombstone term would have been agreed with by
    // every test that mattered. Postgres is the only reader whose opinion counts here.
    //
    // Three rows, one query, and the in-window row is the CONTROL: an assertion that two grants are absent
    // passes just as well when the query returns nothing at all — including when it throws in translation
    // and something swallows it. The live one is what proves the query ran.
    [Fact]
    public async Task ListForActor_ReturnsTheLiveGrantOnly_ExcludingTheLapsedAndTheTombstoned()
    {
        var asOf = DateTimeOffset.UtcNow;
        var liveId = Guid.NewGuid();

        await using (var seed = Scheduling())
        {
            seed.LeasedHostGrants.Add(LeasedHostGrant.Project(
                liveId, _landlord, _teacher, _hall, 50_000,
                asOf.AddDays(-1), asOf.AddDays(30), asOf.AddDays(-1)));

            // Over before the instant asked about.
            seed.LeasedHostGrants.Add(LeasedHostGrant.Project(
                Guid.NewGuid(), _landlord, _teacher, _hall, 50_000,
                asOf.AddDays(-30), asOf.AddDays(-2), asOf.AddDays(-30)));

            // In-window by its dates, and ended — the #4652 tombstone, which authorises nothing at any
            // instant. Without the `EndedAtUtc == null` term this row comes back and nothing else notices.
            var ended = LeasedHostGrant.Project(
                Guid.NewGuid(), _landlord, _teacher, _hall, 50_000,
                asOf.AddDays(-1), asOf.AddDays(30), asOf.AddDays(-1));
            ended.MarkEnded(asOf.AddHours(-1));
            seed.LeasedHostGrants.Add(ended);

            await seed.SaveChangesAsync();
        }

        await using var read = Scheduling();
        var grants = await new LeasedHostGrantRepository(read)
            .ListForActorAsync(_landlord, _teacher, asOf, CancellationToken.None);

        Assert.Equal(liveId, Assert.Single(grants).HostLeaseId);
    }

    private async Task<RentCharge?> SingleChargeAsync()
    {
        await using var leasing = Leasing();
        return await leasing.RentCharges.AsNoTracking()
            .SingleOrDefaultAsync(c => c.TenantId == _landlord);
    }

    private async Task ResetHandledStampAsync(string eventTypeSuffix)
    {
        await using var log = Log();
        await log.Messages
            .Where(m => m.TenantId == _landlord && m.EventType.EndsWith(eventTypeSuffix))
            .ExecuteUpdateAsync(m => m.SetProperty(x => x.HandledAtUtc, (DateTimeOffset?)null));
    }

    // These tests are about rent, not the plan: no limit, and the studio's one hall is the hall the class is in.
    private sealed class NoQuota : FlowOS.BuildingBlocks.Application.Entitlements.IPlanQuotaQuery
    {
        public int? NewStudioLimit(FlowOS.BuildingBlocks.Application.Entitlements.QuotaKind kind) => null;

        public Task<int?> LimitAsync(TenantId tenant, FlowOS.BuildingBlocks.Application.Entitlements.QuotaKind kind, CancellationToken cancellationToken)
            => Task.FromResult<int?>(null);

        public Task<int?> LimitAsync(PlatformActorId actor, FlowOS.BuildingBlocks.Application.Entitlements.QuotaKind kind, CancellationToken cancellationToken)
            => Task.FromResult<int?>(null);
    }

    private sealed class OneHall(Guid hall) : FlowOS.Modules.Leasing.Application.Queries.IStudioHallDirectory
    {
        public Task<IReadOnlyList<Guid>> ListHallIdsAsync(TenantId landlordTenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<Guid>>([hall]);
    }
}
