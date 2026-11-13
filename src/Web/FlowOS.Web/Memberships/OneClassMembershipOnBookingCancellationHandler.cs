// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Web.Memberships;

// DEC-405 (#10302) — the student of a cancelled class chose to keep what they paid as a membership for one class
// (or to move to another day, which ends the same way). The money is kept by PaymentRefundOwedOnBookingCancellationHandler
// not marking it owed; this is the other half, the membership. Web is the composition root, so it may hold Booking's
// and Memberships' vocabulary. Idempotent on the booking (the command), safe under at-least-once delivery.
public sealed class OneClassMembershipOnBookingCancellationHandler : IOutboxEventHandler
{
    private readonly CreateOneClassMembershipForCancelledClassHandler _create;
    private readonly TimeProvider _clock;

    public OneClassMembershipOnBookingCancellationHandler(CreateOneClassMembershipForCancelledClassHandler create, TimeProvider clock)
    {
        _create = create;
        _clock = clock;
    }

    public string EventType => typeof(FlowOS.Modules.Booking.Domain.Events.BookingCancelled).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<BookingCancelledPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.booking_cancelled_unreadable");

        if (payload.ClassCancelOutcome is not (ClassCancelOutcome.OneClassMembership or ClassCancelOutcome.Move))
            return;

        // A venue-less booking has no tenant and no CRM client, and the booking domain refuses a membership outcome for one.
        if (payload.TenantId is null || payload.ClientId is null || payload.BookingId is null)
            throw new InvalidOperationException("outbox.booking_cancelled_unreadable");

        await _create.HandleAsync(
                new CreateOneClassMembershipForCancelledClassCommand(
                    new TenantId(payload.TenantId.Value), new MembershipClientId(payload.ClientId.Value),
                    payload.BookingId.Value, _clock.GetUtcNow()),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record BookingCancelledPayload(
        GuidValue? TenantId,
        GuidValue? BookingId,
        GuidValue? ClientId,
        ClassCancelOutcome? ClassCancelOutcome = null);

    private sealed record GuidValue(Guid Value);
}
