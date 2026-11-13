// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// D52-B1 (#10300) — the clock's check of one class: the number of active bookings decides, the class is cancelled once, and a class that is not due is left alone.
public sealed class ApplyMinBookingsRuleHandlerTests
{
    private static readonly DateTimeOffset Start = new(2099, 6, 1, 18, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Moment = Start.AddHours(-3);
    private static readonly TenantId Studio = TenantId.New();

    private sealed class FixedCount(int count) : ISlotBookedCountReader
    {
        public Task<int> CountAsync(ScheduleSlotId slotId, CancellationToken cancellationToken) => Task.FromResult(count);
    }

    private static async Task<(FakeScheduleSlotRepository Repo, ScheduleSlot Slot)> RuleClassAsync(TenantId? tenant = null, SlotOwner? owner = null)
    {
        var repo = new FakeScheduleSlotRepository();
        var slot = ScheduleSlot.Create(
            tenant ?? (owner is null ? Studio : null), "Yoga", new TimeRange(Start, Start.AddHours(1)), 8, "Hatha",
            owner is null ? HallId.New() : null, location: owner is null ? null : "Park", ownedBy: owner);
        slot.SetMinBookingsRule(new MinBookingsRule(3, 3));
        slot.OpenBooking(nowUtc: Start.AddDays(-7));
        await repo.AddAsync(slot, CancellationToken.None);
        return (repo, slot);
    }

    [Fact]
    public async Task FewerThanTheMinimum_CancelsTheClass()
    {
        var (repo, slot) = await RuleClassAsync();

        var outcome = await new ApplyMinBookingsRuleHandler(repo, new FixedCount(2))
            .HandleAsync(new ApplyMinBookingsRuleCommand(Studio, slot.Id, Moment), CancellationToken.None);

        Assert.Equal(MinBookingsCheckOutcome.Cancelled, outcome);
        Assert.Equal(ScheduleSlotStatus.Cancelled, slot.Status);
    }

    [Fact]
    public async Task EnoughBookings_TheClassGoesOn_AndIsNotCheckedTwice()
    {
        var (repo, slot) = await RuleClassAsync();
        var handler = new ApplyMinBookingsRuleHandler(repo, new FixedCount(3));

        var first = await handler.HandleAsync(new ApplyMinBookingsRuleCommand(Studio, slot.Id, Moment), CancellationToken.None);
        var second = await handler.HandleAsync(new ApplyMinBookingsRuleCommand(Studio, slot.Id, Moment.AddMinutes(5)), CancellationToken.None);

        Assert.Equal(MinBookingsCheckOutcome.WentOn, first);
        Assert.Equal(MinBookingsCheckOutcome.NotDue, second);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
    }

    [Fact]
    public async Task BeforeTheMoment_NothingHappens()
    {
        var (repo, slot) = await RuleClassAsync();

        var outcome = await new ApplyMinBookingsRuleHandler(repo, new FixedCount(0))
            .HandleAsync(new ApplyMinBookingsRuleCommand(Studio, slot.Id, Moment.AddMinutes(-1)), CancellationToken.None);

        Assert.Equal(MinBookingsCheckOutcome.NotDue, outcome);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
    }

    [Fact]
    public async Task AnotherTenantsClass_IsNotFound_AndStaysOpen()
    {
        var (repo, slot) = await RuleClassAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ApplyMinBookingsRuleHandler(repo, new FixedCount(0))
                .HandleAsync(new ApplyMinBookingsRuleCommand(TenantId.New(), slot.Id, Moment), CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", ex.Message);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
    }

    [Fact]
    public async Task AClassWithNoStudio_IsCheckedByANullTenant()
    {
        var (repo, slot) = await RuleClassAsync(owner: SlotOwner.Practitioner(PlatformActorId.New()));

        var outcome = await new ApplyMinBookingsRuleHandler(repo, new FixedCount(1))
            .HandleAsync(new ApplyMinBookingsRuleCommand(null, slot.Id, Moment), CancellationToken.None);

        Assert.Equal(MinBookingsCheckOutcome.Cancelled, outcome);
    }

    [Fact]
    public async Task TheCancellationEvent_CarriesTheNumbers_AcrossTheOutbox()
    {
        var (repo, slot) = await RuleClassAsync();
        slot.ClearDomainEvents();
        await new ApplyMinBookingsRuleHandler(repo, new FixedCount(2))
            .HandleAsync(new ApplyMinBookingsRuleCommand(Studio, slot.Id, Moment), CancellationToken.None);

        var raised = Assert.Single(slot.DomainEvents.OfType<ClassCancelled>());
        var read = JsonSerializer.Deserialize<ClassCancelled>(JsonSerializer.Serialize(raised))!;

        Assert.Equal(ScheduleSlot.MinBookingsCancelReason, read.ReasonCode);
        Assert.Equal(2, read.BookedCount);
        Assert.Equal(3, read.MinBookings);
        Assert.Equal(slot.Id, read.SlotId);
    }
}
