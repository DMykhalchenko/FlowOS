using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Web.Attendance;
using NSubstitute;
using Xunit;
using SchedulingSlotId = FlowOS.Modules.Scheduling.Domain.ValueObjects.ScheduleSlotId;

namespace FlowOS.Tests.Component;

// #7347 — the payload a handler reads is the one the outbox interceptor wrote: the real event, serialized the way DomainEventOutboxInterceptor does it.
// A property renamed on the event, or a shape the handler's own record no longer matches, fails here instead of surfacing as «unreadable» in production.
public sealed class ClassAlarmHoldHandlersTests
{
    private static readonly DateTimeOffset End = new(2099, 6, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = TenantId.New();

    private static OutboxMessage Message(object domainEvent, TenantId? tenant) =>
        OutboxMessage.For(tenant, domainEvent.GetType().FullName!, JsonSerializer.Serialize(domainEvent, domainEvent.GetType()), End);

    private static (IActOccurrenceRepository Repo, ActOccurrence Occurrence, Guid Slot) OpenOccurrence(TenantId? tenant)
    {
        var slot = Guid.NewGuid();
        var occurrence = ActOccurrence.Open(tenant, new SlotId(slot), TrustSubjectRef.From(PlatformActorId.New()), End);
        var repo = Substitute.For<IActOccurrenceRepository>();
        repo.FindBySlotAsync(new SlotId(slot), tenant, Arg.Any<CancellationToken>()).Returns(occurrence);
        return (repo, occurrence, slot);
    }

    [Fact]
    public async Task ClassAlarmEntered_AsTheOutboxWritesIt_HoldsTheOccurrenceOfThatSlot()
    {
        var (repo, occurrence, slot) = OpenOccurrence(Tenant);
        var handler = new HoldOccurrenceOnClassAlarmEnteredHandler(new HoldOccurrenceForAlarmHandler(repo));

        await handler.HandleAsync(Message(new ClassAlarmEntered(Tenant, new SchedulingSlotId(slot), End.AddMinutes(-20)), Tenant), CancellationToken.None);

        Assert.Equal(End.AddMinutes(-20), occurrence.AlarmHeldSinceUtc);
    }

    [Fact]
    public async Task ClassAlarmEnded_AsTheOutboxWritesIt_ReleasesTheHoldAndCountsTheTime()
    {
        var (repo, occurrence, slot) = OpenOccurrence(Tenant);
        occurrence.HoldForAlarm(End.AddMinutes(-20));
        var handler = new ReleaseOccurrenceOnClassAlarmEndedHandler(new ReleaseOccurrenceFromAlarmHandler(repo));

        await handler.HandleAsync(
            Message(new ClassAlarmEnded(Tenant, new SchedulingSlotId(slot), End.AddMinutes(40), End.AddMinutes(-20)), Tenant), CancellationToken.None);

        Assert.Null(occurrence.AlarmHeldSinceUtc);
        Assert.Equal(TimeSpan.FromMinutes(40), occurrence.AlarmHeldTotal);
    }

    [Fact]
    public async Task AClassWithNoStudio_CarriesANullTenant_AndIsStillHeld()
    {
        var (repo, occurrence, slot) = OpenOccurrence(null);
        var handler = new HoldOccurrenceOnClassAlarmEnteredHandler(new HoldOccurrenceForAlarmHandler(repo));

        await handler.HandleAsync(Message(new ClassAlarmEntered(null, new SchedulingSlotId(slot), End), null), CancellationToken.None);

        Assert.Equal(End, occurrence.AlarmHeldSinceUtc);
    }

    [Fact]
    public async Task APayloadWithNoSlot_IsRefusedLoudly_NotSilentlyIgnored()
    {
        var handler = new HoldOccurrenceOnClassAlarmEnteredHandler(new HoldOccurrenceForAlarmHandler(Substitute.For<IActOccurrenceRepository>()));
        var message = OutboxMessage.For(Tenant, typeof(ClassAlarmEntered).FullName!, "{}", End);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(message, CancellationToken.None));

        Assert.Equal("outbox.class_alarm_entered_unreadable", ex.Message);
    }

    // #12076 — the class was cancelled from its alarm: the act did not happen.
    [Fact]
    public async Task ClassCancelled_AsTheOutboxWritesIt_AbandonsTheOccurrenceOfThatSlot()
    {
        var (repo, occurrence, slot) = OpenOccurrence(Tenant);
        var handler = new AbandonOccurrenceOnClassCancelledHandler(new AbandonOccurrenceHandler(repo));

        await handler.HandleAsync(
            Message(new ClassCancelled(Tenant, new SchedulingSlotId(slot), occurrence.OpenedAt.AddMinutes(30), "alarm", WasBookingOpen: true), Tenant),
            CancellationToken.None);

        Assert.Equal(OccurrenceStatus.Abandoned, occurrence.Status);
        Assert.Equal(typeof(ClassCancelled).FullName, handler.EventType);
    }

    [Fact]
    public async Task ClassCancelled_OfAClassWithNoStudio_AbandonsItsOccurrence()
    {
        var (repo, occurrence, slot) = OpenOccurrence(null);
        var handler = new AbandonOccurrenceOnClassCancelledHandler(new AbandonOccurrenceHandler(repo));

        await handler.HandleAsync(
            Message(new ClassCancelled(null, new SchedulingSlotId(slot), occurrence.OpenedAt.AddMinutes(30), "alarm", WasBookingOpen: true), null),
            CancellationToken.None);

        Assert.Equal(OccurrenceStatus.Abandoned, occurrence.Status);
    }

    [Fact]
    public async Task AClassCancelledPayloadWithNoSlot_IsRefusedLoudly()
    {
        var handler = new AbandonOccurrenceOnClassCancelledHandler(new AbandonOccurrenceHandler(Substitute.For<IActOccurrenceRepository>()));
        var message = OutboxMessage.For(Tenant, typeof(ClassCancelled).FullName!, "{}", End);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(message, CancellationToken.None));

        Assert.Equal("outbox.class_cancelled_unreadable", ex.Message);
    }

    [Fact]
    public void BothHandlers_AnswerToTheEventTypesTheOutboxWrites()
    {
        var repo = Substitute.For<IActOccurrenceRepository>();

        Assert.Equal(typeof(ClassAlarmEntered).FullName, new HoldOccurrenceOnClassAlarmEnteredHandler(new HoldOccurrenceForAlarmHandler(repo)).EventType);
        Assert.Equal(typeof(ClassAlarmEnded).FullName, new ReleaseOccurrenceOnClassAlarmEndedHandler(new ReleaseOccurrenceFromAlarmHandler(repo)).EventType);
    }
}
