// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Memberships;

// #12666 (owner, 2026-12-11) — the participant cancelled after the window (the event says WithoutRefund). A booking made on the TEACHER'S abonement then takes one
// visit from it, as the studio's does (LateCancelVisitOnBookingCancellationHandler, DEC-420). It is a sibling of that handler, not a branch of it: that one stops on a
// booking with no tenant, and a teacher's class has none (or the hall's). The booking is re-read for its recorded abonement (the event carries no membership);
// the teacher is the slot's owner. Idempotent on the booking (the command), safe under at-least-once delivery.
public sealed class TeacherLateCancelVisitOnBookingCancellationHandler : IOutboxEventHandler
{
    private readonly IBookingRepository _bookings;
    private readonly Modules.Scheduling.Application.Queries.IScheduleSlotRepository _slots;
    private readonly ConsumeTeacherLateCancelVisitHandler _consume;
    private readonly StudioTime _studioTime;
    private readonly IReleaseFlagGate _flags;

    public TeacherLateCancelVisitOnBookingCancellationHandler(
        IBookingRepository bookings, Modules.Scheduling.Application.Queries.IScheduleSlotRepository slots,
        ConsumeTeacherLateCancelVisitHandler consume, StudioTime studioTime, IReleaseFlagGate flags)
    {
        _bookings = bookings;
        _slots = slots;
        _consume = consume;
        _studioTime = studioTime;
        _flags = flags;
    }

    public string EventType => typeof(FlowOS.Modules.Booking.Domain.Events.BookingCancelled).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<BookingCancelledPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.booking_cancelled_unreadable");

        if (!payload.WithoutRefund || payload.BookingId is null || !_flags.IsEnabled(ReleaseFlags.MembershipsTeacherSales))
            return;

        var booking = (await _bookings.GetByIdsAsync([new BookingId(payload.BookingId.Value)], cancellationToken).ConfigureAwait(false)).SingleOrDefault();
        if (booking?.TeacherMembershipId is not { } membershipId)
            return;

        var slot = await _slots.FindByIdAsync(new ScheduleSlotId(booking.SlotId.Value), cancellationToken).ConfigureAwait(false);
        if (slot is null || slot.Owner.Kind != SlotOwnerKind.Practitioner)
            return;

        await _consume.HandleAsync(
                new ConsumeTeacherLateCancelVisitCommand(
                    new PlatformActorId(slot.Owner.Id), new MembershipId(membershipId), booking.Id.Value,
                    DateOnly.FromDateTime(_studioTime.ToDisplay(payload.OccurredAtUtc).Date)),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record BookingCancelledPayload(GuidValue? BookingId, DateTimeOffset OccurredAtUtc, bool WithoutRefund = false);

    private sealed record GuidValue(Guid Value);
}
