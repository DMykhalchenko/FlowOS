// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Web.Leasing;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #7389 / DEC-236 — cancelling a rental is ONE operation: the classes the teacher made inside the window first (one choice for all), then the
// rental. Real Postgres, real aggregates; the quota is the one thing stood in for (a plan with a limit, or Pro).
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class CancelHallRentalOperationTests : IClassFixture<OutboxFixture>
{
    private const string Room = "https://zoom.us/j/123456789?room=main";

    private readonly OutboxFixture _db;
    private readonly TenantId _landlord = TenantId.New();
    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly HallId _hall = HallId.New();
    private readonly DateTimeOffset _windowStart;
    private readonly DateTimeOffset _windowEnd;

    public CancelHallRentalOperationTests(OutboxFixture db)
    {
        _db = db;
        var day = DateTimeOffset.UtcNow.AddDays(14).Date;
        _windowStart = new DateTimeOffset(day.AddHours(10), TimeSpan.Zero);
        _windowEnd = _windowStart.AddHours(5);
    }

    private LeasingDbContext Leasing() => new(new DbContextOptionsBuilder<LeasingDbContext>().UseNpgsql(_db.ConnectionString).Options);
    private SchedulingDbContext Scheduling() => new(new DbContextOptionsBuilder<SchedulingDbContext>().UseNpgsql(_db.ConnectionString).Options);

    private sealed class Plan(int? limit) : IPlanQuotaQuery
    {
        public int? NewStudioLimit(QuotaKind kind) => limit;

        public Task<int?> LimitAsync(TenantId tenant, QuotaKind kind, CancellationToken cancellationToken) => Task.FromResult(limit);
        public Task<int?> LimitAsync(PlatformActorId actor, QuotaKind kind, CancellationToken cancellationToken) => Task.FromResult(limit);
    }

    private async Task<HallRentalRequest> ConfirmedRentalAsync()
    {
        var request = HallRentalRequest.Request(_landlord, _teacher, _hall.Value, _windowStart, _windowEnd, 24, DateTimeOffset.UtcNow.AddMinutes(-2));
        var lease = HostLease.GrantForRental(_landlord, _teacher, _hall.Value, _windowStart, _windowEnd, DateTimeOffset.UtcNow.AddMinutes(-2));
        request.Confirm(52_500, lease.Id, DateTimeOffset.UtcNow.AddMinutes(-1));

        await using var ctx = Leasing();
        ctx.HostLeases.Add(lease);
        ctx.HallRentalRequests.Add(request);
        await ctx.SaveChangesAsync();
        return request;
    }

    private async Task<ScheduleSlotId> ClassAsync(
        DateTimeOffset start, PlatformActorId? owner = null, bool online = false, HallId? hall = null)
    {
        await using var db = Scheduling();
        var slot = ScheduleSlot.Create(
            _landlord, "Клас", new TimeRange(start, start.AddHours(1)), 8, "yoga", online ? null : hall ?? _hall,
            ownedBy: SlotOwner.Practitioner(owner ?? _teacher), format: online ? ClassFormat.Online : ClassFormat.InPerson,
            meetingLink: online ? "https://zoom.us/j/555555555" : null);
        db.ScheduleSlots.Add(slot);
        await db.SaveChangesAsync();
        return slot.Id;
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private async Task RunAsync(CancelHallRentalOperationCommand command, int? planLimit, TimeProvider? clock = null)
    {
        clock ??= TimeProvider.System;
        await using var leasing = Leasing();
        await using var scheduling = Scheduling();
        var slots = new ScheduleSlotRepository(scheduling);
        var requests = new HallRentalRequestRepository(leasing);
        var operation = new CancelHallRentalOperation(
            requests, slots, new MoveSlotOnlineHandler(slots, new Plan(planLimit)), new CancelSlotHandler(slots),
            new CancelHallRentalHandler(requests, new HostLeaseRepository(leasing), clock), clock);

        await operation.HandleAsync(command, CancellationToken.None);
    }

    private CancelHallRentalOperationCommand Command(
        HallRentalRequest request, RentalCancellationClassChoice choice, RentalParty by = RentalParty.Requester, PlatformActorId? caller = null) =>
        new(_landlord, request.Id, by, caller ?? (by == RentalParty.Requester ? _teacher : null), choice, Room, "changed_mind");

    private async Task<ScheduleSlot> SlotAsync(ScheduleSlotId id)
    {
        await using var db = Scheduling();
        return await db.ScheduleSlots.AsNoTracking().SingleAsync(s => s.Id == id);
    }

    private async Task<HallRentalRequest> RequestAsync(HallRentalRequest request)
    {
        await using var db = Leasing();
        return await db.HallRentalRequests.AsNoTracking().SingleAsync(r => r.Id == request.Id);
    }

    private async Task<HostLeaseStatus> LeaseStatusAsync(HallRentalRequest request)
    {
        await using var db = Leasing();
        return (await db.HostLeases.AsNoTracking().SingleAsync(l => l.Id == request.HostLeaseId)).Status;
    }

    [Fact]
    public async Task MovingOnline_WithTheQuotaFree_MovesEveryClassInTheWindow_ThenCancelsTheRental()
    {
        var rental = await ConfirmedRentalAsync();
        var first = await ClassAsync(_windowStart);
        var second = await ClassAsync(_windowStart.AddHours(2));
        var outside = await ClassAsync(_windowEnd.AddHours(3));
        var someoneElses = await ClassAsync(_windowStart.AddHours(1), owner: PlatformActorId.New());

        await RunAsync(Command(rental, RentalCancellationClassChoice.MoveOnline), planLimit: null);

        Assert.Equal(ClassFormat.Online, (await SlotAsync(first)).Format);
        Assert.Equal(ClassFormat.Online, (await SlotAsync(second)).Format);
        Assert.Equal(ClassFormat.InPerson, (await SlotAsync(outside)).Format);
        Assert.Equal(ClassFormat.InPerson, (await SlotAsync(someoneElses)).Format);
        Assert.Equal(HallRentalStatus.Cancelled, (await RequestAsync(rental)).Status);
        Assert.Equal(HostLeaseStatus.Ended, await LeaseStatusAsync(rental));
    }

    // The week is asked about ALL the classes together: one online class already stands, the limit is two, and the two to move would make three.
    // Asked class by class the first would fit and the second not, leaving the rental half done.
    [Fact]
    public async Task ATakenWeekWithoutPro_RefusesTheWholeOperation_AndNothingIsChanged()
    {
        var rental = await ConfirmedRentalAsync();
        var first = await ClassAsync(_windowStart);
        var second = await ClassAsync(_windowStart.AddHours(2));
        await ClassAsync(_windowStart.AddHours(3), online: true);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RunAsync(Command(rental, RentalCancellationClassChoice.MoveOnline), planLimit: 2));

        Assert.Equal("platform.quota_exceeded.online_classes", ex.Message);
        Assert.Equal(ClassFormat.InPerson, (await SlotAsync(first)).Format);
        Assert.Equal(ClassFormat.InPerson, (await SlotAsync(second)).Format);
        Assert.Equal(HallRentalStatus.Confirmed, (await RequestAsync(rental)).Status);
        Assert.Equal(HostLeaseStatus.Active, await LeaseStatusAsync(rental));
    }

    [Fact]
    public async Task CancellingTheClasses_CancelsEachAndThenTheRental()
    {
        var rental = await ConfirmedRentalAsync();
        var first = await ClassAsync(_windowStart);
        var second = await ClassAsync(_windowStart.AddHours(2));

        await RunAsync(Command(rental, RentalCancellationClassChoice.CancelClasses), planLimit: 0);

        Assert.Equal(ScheduleSlotStatus.Cancelled, (await SlotAsync(first)).Status);
        Assert.Equal(ScheduleSlotStatus.Cancelled, (await SlotAsync(second)).Status);
        Assert.Equal(HallRentalStatus.Cancelled, (await RequestAsync(rental)).Status);
    }

    [Fact]
    public async Task WithNoClassInTheWindow_TheRentalIsCancelledAlone_EvenWithoutALink()
    {
        var rental = await ConfirmedRentalAsync();

        await RunAsync(Command(rental, RentalCancellationClassChoice.MoveOnline) with { MeetingLink = null }, planLimit: 0);

        Assert.Equal(HallRentalStatus.Cancelled, (await RequestAsync(rental)).Status);
        Assert.Equal(HostLeaseStatus.Ended, await LeaseStatusAsync(rental));
    }

    // A repeat after a failure: one class was already cancelled by the first attempt, the rental was not; the repeat finishes the rest.
    [Fact]
    public async Task ARepeatAfterAPartialRun_FinishesTheRest()
    {
        var rental = await ConfirmedRentalAsync();
        var done = await ClassAsync(_windowStart);
        var left = await ClassAsync(_windowStart.AddHours(2));
        await using (var db = Scheduling())
        {
            var slot = await db.ScheduleSlots.SingleAsync(s => s.Id == done);
            slot.Cancel("changed_mind", DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
        }

        await RunAsync(Command(rental, RentalCancellationClassChoice.CancelClasses), planLimit: 0);
        await RunAsync(Command(rental, RentalCancellationClassChoice.CancelClasses), planLimit: 0);

        Assert.Equal(ScheduleSlotStatus.Cancelled, (await SlotAsync(left)).Status);
        Assert.Equal(HallRentalStatus.Cancelled, (await RequestAsync(rental)).Status);
    }

    [Fact]
    public async Task ARepeatOfAMoveOnline_IsASuccess_NotRefusedByTheQuotaTheClassesNowFill()
    {
        var rental = await ConfirmedRentalAsync();
        var first = await ClassAsync(_windowStart);
        var command = Command(rental, RentalCancellationClassChoice.MoveOnline);

        await RunAsync(command, planLimit: 1);
        await RunAsync(command, planLimit: 1);

        Assert.Equal(ClassFormat.Online, (await SlotAsync(first)).Format);
        Assert.Equal(HallRentalStatus.Cancelled, (await RequestAsync(rental)).Status);
    }

    [Fact]
    public async Task TheStudioCannotMoveTheTeachersClassesOnline()
    {
        var rental = await ConfirmedRentalAsync();
        var first = await ClassAsync(_windowStart);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RunAsync(Command(rental, RentalCancellationClassChoice.MoveOnline, by: RentalParty.Landlord), planLimit: null));

        Assert.Equal("hall_rental.landlord_cannot_move_online", ex.Message);
        Assert.Equal(ClassFormat.InPerson, (await SlotAsync(first)).Format);
        Assert.Equal(HallRentalStatus.Confirmed, (await RequestAsync(rental)).Status);
    }

    [Fact]
    public async Task TheStudioCancelling_CancelsTheTeachersClassesInItsHall()
    {
        var rental = await ConfirmedRentalAsync();
        var first = await ClassAsync(_windowStart);

        await RunAsync(Command(rental, RentalCancellationClassChoice.CancelClasses, by: RentalParty.Landlord), planLimit: 0);

        Assert.Equal(ScheduleSlotStatus.Cancelled, (await SlotAsync(first)).Status);
        Assert.Equal(HallRentalStatus.Cancelled, (await RequestAsync(rental)).Status);
    }

    // #12077 — the window has begun (its first class is under way): the rental's own refusal comes before any class is touched, so the later
    // class is not cancelled one save ahead of a refusal on the started one.
    [Theory]
    [InlineData(RentalParty.Requester)]
    [InlineData(RentalParty.Landlord)]
    public async Task OnceTheWindowHasBegun_TheWholeOperationIsRefused_AndNoClassIsTouched(RentalParty by)
    {
        var rental = await ConfirmedRentalAsync();
        var started = await ClassAsync(_windowStart);
        var later = await ClassAsync(_windowStart.AddHours(2));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RunAsync(Command(rental, RentalCancellationClassChoice.CancelClasses, by), planLimit: 0, new FixedClock(_windowStart.AddMinutes(30))));

        Assert.Equal("hall_rental.window_started", ex.Message);
        Assert.NotEqual(ScheduleSlotStatus.Cancelled, (await SlotAsync(started)).Status);
        Assert.NotEqual(ScheduleSlotStatus.Cancelled, (await SlotAsync(later)).Status);
        Assert.Equal(HallRentalStatus.Confirmed, (await RequestAsync(rental)).Status);
        Assert.Equal(HostLeaseStatus.Active, await LeaseStatusAsync(rental));
    }

    [Fact]
    public async Task SomeoneWhoIsNotTheRequester_IsRefused_AndNothingIsChanged()
    {
        var rental = await ConfirmedRentalAsync();
        var first = await ClassAsync(_windowStart);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RunAsync(Command(rental, RentalCancellationClassChoice.CancelClasses, caller: PlatformActorId.New()), planLimit: 0));

        Assert.Equal("hall_rental.not_the_requester", ex.Message);
        Assert.NotEqual(ScheduleSlotStatus.Cancelled, (await SlotAsync(first)).Status);
        Assert.Equal(HallRentalStatus.Confirmed, (await RequestAsync(rental)).Status);
    }

    [Fact]
    public async Task ThePreview_CountsTheClasses_AndSaysWhetherTheWindowIsFree()
    {
        var rental = await ConfirmedRentalAsync();
        await ClassAsync(_windowStart);
        await ClassAsync(_windowStart.AddHours(2));

        await using var leasing = Leasing();
        await using var scheduling = Scheduling();
        var slots = new ScheduleSlotRepository(scheduling);
        var requests = new HallRentalRequestRepository(leasing);
        var operation = new CancelHallRentalOperation(
            requests, slots, new MoveSlotOnlineHandler(slots, new Plan(null)), new CancelSlotHandler(slots),
            new CancelHallRentalHandler(requests, new HostLeaseRepository(leasing), TimeProvider.System), TimeProvider.System);

        var preview = await operation.PreviewAsync(_landlord, rental.Id, RentalParty.Requester, _teacher, CancellationToken.None);

        Assert.Equal(2, preview.ClassCount);
        Assert.True(preview.IsFreeToCancel); // two weeks ahead, 24 h window
        Assert.Equal(52_500, preview.PriceKopecks);
        Assert.Equal(24, preview.FreeCancelHours);
    }
}
