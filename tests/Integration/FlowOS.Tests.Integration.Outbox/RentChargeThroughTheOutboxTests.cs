using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Domain.RentCharges;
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

    private static DateTimeOffset ClassStartUtc => DateTimeOffset.UtcNow.AddHours(6);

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

    private async Task<ScheduleSlotId> CreateClassAsync(SlotOwner owner)
    {
        await using var scheduling = Scheduling();
        var slot = ScheduleSlot.Create(
            _landlord,
            "Ранкова практика",
            new TimeRange(ClassStartUtc, ClassStartUtc.AddHours(1)),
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

        var raise = new RentChargeOnScheduleCreatedHandler(
            new LeasedHostGrantRepository(scheduling),
            new RecordRentChargeHandler(charges, TimeProvider.System),
            NullLogger<RentChargeOnScheduleCreatedHandler>.Instance);

        var cancel = new RentChargeOnClassCancelledHandler(
            charges, new CancelRentChargeHandler(charges, TimeProvider.System));

        var drainer = new OutboxDrainer(
            log, [raise, cancel], TimeProvider.System, NullLogger<OutboxDrainer>.Instance);

        return await drainer.DrainAsync(batchSize: 50, CancellationToken.None);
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
}
