using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Web.Leasing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #7387 / DEC-237, D18-C1/C3/LC — a rental is billed once, for its window, when it is confirmed, and the free-cancel rule runs on the
// RENTAL's cancellation. End to end: the real aggregates write their events through the outbox interceptor, the real drainer
// delivers them to the real handlers, and the charge lands in Postgres. Nothing is told what the payload looks like.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class RentChargeOnHallRentalThroughTheOutboxTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);
    private readonly TenantId _landlord = new(Guid.NewGuid());
    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly Guid _hall = Guid.NewGuid();

    public RentChargeOnHallRentalThroughTheOutboxTests(OutboxFixture db) => _db = db;

    private LeasingDbContext Leasing() => new(new DbContextOptionsBuilder<LeasingDbContext>()
        .UseNpgsql(_db.ConnectionString).AddInterceptors(_interceptor).Options);

    private OutboxDbContext Log() => new(new DbContextOptionsBuilder<OutboxDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    // On the whole hour: a rental request off the half-hour grid is refused (DEC-284 D28-K16), and the clock is not on it.
    private static DateTimeOffset In(TimeSpan span)
    {
        var at = DateTimeOffset.UtcNow + span;
        return new DateTimeOffset(at.Year, at.Month, at.Day, at.Hour, 0, 0, TimeSpan.Zero);
    }

    private async Task SetTermsAsync(int freeCancelHours = 24, IEnumerable<Guid>? freeFor = null)
    {
        await using var ctx = Leasing();
        await new SetRentalTermsHandler(new RentalTermsRepository(ctx), new NoLimit(), new TheHall(_hall), TimeProvider.System).HandleAsync(
            new SetRentalTermsCommand(
                _landlord, _hall, 35_000, 35_000, RentalTerms.DefaultEveningFrom, RentalHours.MinutesInDay, false, ConfirmationMode.Manual,
                freeCancelHours, (freeFor ?? []).ToList(), RentalHours.AllDay, IsRentable: true),
            CancellationToken.None);
    }

    // A confirmed rental, as the confirmation handler leaves it: the request, its lease, and the events both raised.
    private async Task<HallRentalRequest> ConfirmedRentalAsync(TimeSpan startsIn, long price = 52_500, int freeCancelHours = 24)
    {
        var start = In(startsIn);
        var request = HallRentalRequest.Request(_landlord, _teacher, _hall, start, start.AddMinutes(90), freeCancelHours, DateTimeOffset.UtcNow.AddMinutes(-1));
        var lease = HostLease.GrantForRental(_landlord, _teacher, _hall, start, start.AddMinutes(90), DateTimeOffset.UtcNow.AddMinutes(-1));
        request.Confirm(price, lease.Id, DateTimeOffset.UtcNow.AddMinutes(-1) is var at && at < start ? at : start.AddSeconds(-1));

        await using var ctx = Leasing();
        ctx.HostLeases.Add(lease);
        ctx.HallRentalRequests.Add(request);
        await ctx.SaveChangesAsync();
        return request;
    }

    private async Task CancelAsync(HallRentalRequestId id, RentalParty by)
    {
        await using var ctx = Leasing();
        var request = await ctx.HallRentalRequests.SingleAsync(r => r.Id == id);
        request.Cancel(by, by == RentalParty.Landlord ? "hall_closed" : "changed_mind", DateTimeOffset.UtcNow);
        await ctx.SaveChangesAsync();
    }

    private async Task<int> DrainAsync()
    {
        await using var leasing = Leasing();
        await using var log = Log();
        var charges = new RentChargeRepository(leasing);
        var terms = new RentalTermsRepository(leasing);

        var confirmed = new RentChargeOnHallRentalConfirmedHandler(
            new RecordRentChargeHandler(charges, TimeProvider.System), new WaiveRentChargeHandler(charges, TimeProvider.System), terms,
            new HallRentalRequestRepository(leasing), new MarkRentChargeLateCancelledHandler(charges));
        var cancelled = new RentChargeOnHallRentalCancelledHandler(
            charges, terms, new CancelRentChargeHandler(charges, TimeProvider.System), new MarkRentChargeLateCancelledHandler(charges));

        return await new OutboxDrainer(log, [confirmed, cancelled], TimeProvider.System, NullLogger<OutboxDrainer>.Instance)
            .DrainAsync(batchSize: 100, CancellationToken.None);
    }

    private async Task<List<RentCharge>> ChargesAsync()
    {
        await using var ctx = Leasing();
        return await ctx.RentCharges.AsNoTracking().Where(c => c.TenantId == _landlord).ToListAsync();
    }

    private async Task ResetHandledStampAsync(string eventTypeSuffix)
    {
        await using var log = Log();
        await log.Messages
            .Where(m => m.TenantId == _landlord && m.EventType.EndsWith(eventTypeSuffix))
            .ExecuteUpdateAsync(m => m.SetProperty(x => x.HandledAtUtc, (DateTimeOffset?)null));
    }

    [Fact]
    public async Task AConfirmedRental_RaisesOneChargeForTheWindow_AtTheSnapshotPrice()
    {
        await SetTermsAsync();
        var rental = await ConfirmedRentalAsync(TimeSpan.FromDays(3), price: 52_500);

        await DrainAsync();

        var charge = Assert.Single(await ChargesAsync());
        Assert.Equal($"rental-{rental.Id.Value}", charge.OccurrenceRef);
        Assert.Equal(52_500, charge.AmountKopecks);
        Assert.Equal(RentChargeStatus.Due, charge.Status);
        Assert.Equal(RentPayer.Practitioner(_teacher), charge.Payer);
        Assert.Equal(rental.HostLeaseId, charge.LeaseId);
        Assert.Null(charge.LateCancelledAt);
    }

    // #12371 — a failed row is retried after the rows behind it, so the cancellation can be handled first and find no charge. Held
    // back here the way a retry holds it: the confirmation's row is not delivered until the cancellation's has been handled.
    [Theory]
    [InlineData(72, RentalParty.Requester, null)]
    [InlineData(5, RentalParty.Landlord, null)]
    [InlineData(5, RentalParty.Requester, "changed_mind")]
    public async Task ACancellationHandledBeforeTheConfirmation_LeavesOnlyALateTenantsDebt(int startsInHours, RentalParty by, string? lateReason)
    {
        await SetTermsAsync(freeCancelHours: 24);
        var rental = await ConfirmedRentalAsync(TimeSpan.FromHours(startsInHours));
        await HoldBackAsync("HallRentalConfirmed", held: true);

        await CancelAsync(rental.Id, by);
        await DrainAsync();
        await HoldBackAsync("HallRentalConfirmed", held: false);
        await DrainAsync();

        var charges = await ChargesAsync();
        if (lateReason is null)
        {
            Assert.Empty(charges);
            return;
        }

        var charge = Assert.Single(charges);
        Assert.Equal(RentChargeStatus.Due, charge.Status);
        Assert.NotNull(charge.LateCancelledAt);
        Assert.Equal(lateReason, charge.LateCancellationReasonCode);
    }

    private async Task HoldBackAsync(string eventTypeSuffix, bool held)
    {
        await using var log = Log();
        var stamp = held ? new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero) : (DateTimeOffset?)null;
        var moved = await log.Messages
            .Where(m => m.TenantId == _landlord && m.EventType.EndsWith(eventTypeSuffix))
            .ExecuteUpdateAsync(m => m.SetProperty(x => x.HandledAtUtc, stamp));
        Assert.Equal(1, moved);
    }

    [Fact]
    public async Task ASecondDelivery_RaisesNoSecondCharge()
    {
        await SetTermsAsync();
        await ConfirmedRentalAsync(TimeSpan.FromDays(3));
        await DrainAsync();

        await ResetHandledStampAsync("HallRentalConfirmed");
        await DrainAsync();

        Assert.Single(await ChargesAsync());
    }

    [Fact]
    public async Task AFreeWindow_RaisesNoCharge()
    {
        await SetTermsAsync();
        await ConfirmedRentalAsync(TimeSpan.FromDays(3), price: 0);

        await DrainAsync();

        Assert.Empty(await ChargesAsync());
    }

    [Fact]
    public async Task ATeacherOnTheFreeForList_IsWaived()
    {
        await SetTermsAsync(freeFor: [_teacher.Value]);
        await ConfirmedRentalAsync(TimeSpan.FromDays(3));

        await DrainAsync();

        var charge = Assert.Single(await ChargesAsync());
        Assert.Equal(RentChargeStatus.Waived, charge.Status);
        Assert.Equal(52_500, charge.AmountKopecks);
    }

    [Fact]
    public async Task CancellingEarlierThanTheWindow_CancelsTheCharge()
    {
        await SetTermsAsync(freeCancelHours: 24);
        var rental = await ConfirmedRentalAsync(TimeSpan.FromDays(3));
        await DrainAsync();

        await CancelAsync(rental.Id, RentalParty.Requester);
        await DrainAsync();

        var charge = Assert.Single(await ChargesAsync());
        Assert.Equal(RentChargeStatus.Cancelled, charge.Status);
        Assert.Equal(RentChargeOnHallRentalCancelledHandler.InTimeReasonCode, charge.TerminalReasonCode);
        Assert.Null(charge.LateCancelledAt);
    }

    // Later than the window: the obligation stays, the status does not change, and the charge says why.
    [Fact]
    public async Task CancellingLaterThanTheWindow_LeavesTheChargeDue_MarkedLate()
    {
        await SetTermsAsync(freeCancelHours: 24);
        var rental = await ConfirmedRentalAsync(TimeSpan.FromHours(5));
        await DrainAsync();

        await CancelAsync(rental.Id, RentalParty.Requester);
        await DrainAsync();

        var charge = Assert.Single(await ChargesAsync());
        Assert.Equal(RentChargeStatus.Due, charge.Status);
        Assert.NotNull(charge.LateCancelledAt);
        Assert.Equal("changed_mind", charge.LateCancellationReasonCode);
        await using var log = Log();
        Assert.Equal(1, await log.Messages.CountAsync(m => m.TenantId == _landlord && m.EventType.EndsWith("RentChargeLateCancelled")));
    }

    // DEC-362 B-4 — the window is the one the teacher agreed to at the request. The studio shortening it afterwards must not turn
    // a late cancellation into a free one, and lengthening it must not turn a free one late.
    [Fact]
    public async Task TheWindowOfTheRequest_RulesNotTheTermsInForceAtTheCancellation()
    {
        await SetTermsAsync(freeCancelHours: 1);
        var late = await ConfirmedRentalAsync(TimeSpan.FromHours(5), freeCancelHours: 24);
        // A second live request of the same requester for the same hall and window is refused by ux_hall_rental_requests_live_window (#8013), so the two sit in different windows.
        var free = await ConfirmedRentalAsync(TimeSpan.FromHours(8), freeCancelHours: 2);
        await DrainAsync();

        await CancelAsync(late.Id, RentalParty.Requester);
        await CancelAsync(free.Id, RentalParty.Requester);
        await DrainAsync();

        var charges = await ChargesAsync();
        Assert.Equal(2, charges.Count);
        Assert.Single(charges, c => c.Status == RentChargeStatus.Due && c.LateCancelledAt is not null);
        Assert.Single(charges, c => c.Status == RentChargeStatus.Cancelled);
    }

    // A row written before the snapshot existed carries no FreeCancelHours: the conditions the teacher agreed to are unknown, so the
    // charge is neither cancelled nor marked late. Rows are rewritten to that shape here because no real one is left to replay.
    [Fact]
    public async Task ACancellationWithoutASnapshot_IsNotJudged_TheChargeIsLeftAlone()
    {
        await SetTermsAsync(freeCancelHours: 24);
        var rental = await ConfirmedRentalAsync(TimeSpan.FromHours(5));
        await DrainAsync();
        await CancelAsync(rental.Id, RentalParty.Requester);

        await using (var log = Log())
        {
            var rewritten = await log.Database.ExecuteSqlRawAsync(
                "UPDATE flowos.outbox_messages SET payload = regexp_replace(payload, '\"FreeCancelHours\":[0-9]+,?', '') "
                + "WHERE tenant_id = {0} AND event_type LIKE '%HallRentalCancelled' AND payload LIKE '%FreeCancelHours%'",
                _landlord.Value);
            Assert.Equal(1, rewritten);
        }

        await DrainAsync();

        var charge = Assert.Single(await ChargesAsync());
        Assert.Equal(RentChargeStatus.Due, charge.Status);
        Assert.Null(charge.LateCancelledAt);
    }

    // The mark survives Settle, and Settle and Waive keep working: the status never moved.
    [Fact]
    public async Task ALateCancelledCharge_CanStillBeSettled_AndKeepsItsMark()
    {
        await SetTermsAsync(freeCancelHours: 24);
        var rental = await ConfirmedRentalAsync(TimeSpan.FromHours(5));
        await DrainAsync();
        await CancelAsync(rental.Id, RentalParty.Requester);
        await DrainAsync();

        await using (var ctx = Leasing())
        {
            var charge = await ctx.RentCharges.SingleAsync(c => c.TenantId == _landlord);
            charge.Settle(DateTimeOffset.UtcNow);
            await ctx.SaveChangesAsync();
        }

        var settled = Assert.Single(await ChargesAsync());
        Assert.Equal(RentChargeStatus.Settled, settled.Status);
        Assert.NotNull(settled.LateCancelledAt);
    }

    [Fact]
    public async Task ALateCancellationRedelivered_MarksOnce()
    {
        await SetTermsAsync(freeCancelHours: 24);
        var rental = await ConfirmedRentalAsync(TimeSpan.FromHours(5));
        await DrainAsync();
        await CancelAsync(rental.Id, RentalParty.Requester);
        await DrainAsync();
        var first = Assert.Single(await ChargesAsync()).LateCancelledAt;

        await ResetHandledStampAsync("HallRentalCancelled");
        await DrainAsync();

        Assert.Equal(first, Assert.Single(await ChargesAsync()).LateCancelledAt);
    }

    // The studio ending a rental is never the teacher's lateness, however close to the start.
    [Fact]
    public async Task TheLandlordCancellingInsideTheWindow_CancelsTheCharge()
    {
        await SetTermsAsync(freeCancelHours: 24);
        var rental = await ConfirmedRentalAsync(TimeSpan.FromHours(5));
        await DrainAsync();

        await CancelAsync(rental.Id, RentalParty.Landlord);
        await DrainAsync();

        var charge = Assert.Single(await ChargesAsync());
        Assert.Equal(RentChargeStatus.Cancelled, charge.Status);
        Assert.Equal(RentChargeOnHallRentalCancelledHandler.ByLandlordReasonCode, charge.TerminalReasonCode);
    }

    // Withdrawing a request nobody had answered: no window was ever billed, and nothing throws.
    [Fact]
    public async Task WithdrawingAPendingRequest_TouchesNoCharge()
    {
        await SetTermsAsync();
        var start = In(TimeSpan.FromDays(3));
        var pending = HallRentalRequest.Request(_landlord, _teacher, _hall, start, start.AddHours(1), 24, DateTimeOffset.UtcNow);
        pending.Cancel(RentalParty.Requester, "changed_mind", DateTimeOffset.UtcNow);
        await using (var ctx = Leasing())
        {
            ctx.HallRentalRequests.Add(pending);
            await ctx.SaveChangesAsync();
        }

        await DrainAsync();

        Assert.Empty(await ChargesAsync());
    }

    // A class cancelled inside a rental does not touch the rental's charge: the per-class canceller looks for a «slot-» ref, and the
    // window's charge is keyed «rental-».
    [Fact]
    public async Task AClassCancelledInsideARental_DoesNotTouchTheRentalsCharge()
    {
        await SetTermsAsync();
        await ConfirmedRentalAsync(TimeSpan.FromDays(3));
        await DrainAsync();

        await using var leasing = Leasing();
        await using var scheduling = new SchedulingDbContext(
            new DbContextOptionsBuilder<SchedulingDbContext>().UseNpgsql(_db.ConnectionString).Options);
        var charges = new RentChargeRepository(leasing);
        var canceller = new RentChargeOnClassCancelledHandler(
            charges, new RentalTermsRepository(leasing), new ScheduleSlotRepository(scheduling),
            new CancelRentChargeHandler(charges, TimeProvider.System), NullLogger<RentChargeOnClassCancelledHandler>.Instance);
        var classCancelled = new FlowOS.Modules.Scheduling.Domain.Events.ClassCancelled(
            _landlord, FlowOS.Modules.Scheduling.Domain.ValueObjects.ScheduleSlotId.New(), DateTimeOffset.UtcNow, "instructor_ill", true);

        await canceller.HandleAsync(
            OutboxMessage.For(_landlord, typeof(FlowOS.Modules.Scheduling.Domain.Events.ClassCancelled).FullName!,
                System.Text.Json.JsonSerializer.Serialize(classCancelled), DateTimeOffset.UtcNow),
            CancellationToken.None);

        Assert.Equal(RentChargeStatus.Due, Assert.Single(await ChargesAsync()).Status);
    }

    [Fact]
    public async Task AnotherStudiosRentalCharge_IsNotTouchedByThisStudiosCancellation()
    {
        await SetTermsAsync(freeCancelHours: 24);
        var mine = await ConfirmedRentalAsync(TimeSpan.FromDays(3));
        await DrainAsync();
        var otherChargeId = RentChargeId.New();
        var other = TenantId.New();
        await using (var ctx = Leasing())
        {
            ctx.RentCharges.Add(RentCharge.RecordForRental(
                other, RentPayer.Practitioner(_teacher), HostLeaseId.New(), mine.Id.Value, 10_000, DateTimeOffset.UtcNow));
            await ctx.SaveChangesAsync();
        }

        await CancelAsync(mine.Id, RentalParty.Requester);
        await DrainAsync();

        await using var check = Leasing();
        var theirs = await check.RentCharges.AsNoTracking().SingleAsync(c => c.TenantId == other);
        Assert.Equal(RentChargeStatus.Due, theirs.Status);
        _ = otherChargeId;
    }

    // These tests are about rent, not the plan: no limit, and the studio's one hall is the hall the rental is for.
    private sealed class NoLimit : FlowOS.BuildingBlocks.Application.Entitlements.IPlanQuotaQuery
    {
        public int? NewStudioLimit(FlowOS.BuildingBlocks.Application.Entitlements.QuotaKind kind) => null;

        public Task<int?> LimitAsync(TenantId tenant, FlowOS.BuildingBlocks.Application.Entitlements.QuotaKind kind, CancellationToken cancellationToken)
            => Task.FromResult<int?>(null);

        public Task<int?> LimitAsync(PlatformActorId actor, FlowOS.BuildingBlocks.Application.Entitlements.QuotaKind kind, CancellationToken cancellationToken)
            => Task.FromResult<int?>(null);
    }

    private sealed class TheHall(Guid hall) : FlowOS.Modules.Leasing.Application.Queries.IStudioHallDirectory
    {
        public Task<IReadOnlyList<Guid>> ListHallIdsAsync(TenantId landlordTenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<Guid>>([hall]);
    }
}
