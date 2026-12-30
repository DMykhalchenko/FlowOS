// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Relationships;

// #5160 / DEC-118 / INV-REL-002 — the caller AddEventParticipantToClientBaseHandler has lacked since
// #2559: an outbox consumer of BookingConfirmed, filtered to the venue-less (platform-actor-subject)
// case DEC-119 added. A no-studio event's confirmation is what DEC-118 says authorizes the write — not
// attendance — so this reacts to BookingConfirmed directly rather than to any later sealing/attendance
// event.
//
// Lives in the Web composition root, matching every other BookingConfirmed/OutboxEventHandler consumer
// here (#1904): it composes Booking's event shape with Scheduling (the slot's owner, to learn WHO
// taught it) and Relationships (the portable ClientBase write) — no module may reference another's
// internals (AGENTS.md).
//
// The tenant-scoped twin of this event is Payments' OrderOnBookingConfirmedHandler, which now returns
// early on a null TenantId (#5255) for the mirror-image reason: it has nothing tenant-scoped to bill
// for a no-studio event. This handler is that event's tenant-LESS half.
public sealed class AddEventParticipantOnVenuelessBookingConfirmedHandler : IOutboxEventHandler
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<AddEventParticipantOnVenuelessBookingConfirmedHandler> _logger;

    public AddEventParticipantOnVenuelessBookingConfirmedHandler(
        IServiceScopeFactory scopeFactory,
        ILogger<AddEventParticipantOnVenuelessBookingConfirmedHandler> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Booking.Domain.Events.BookingConfirmed).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<BookingConfirmedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.booking_confirmed_unreadable");

        // A Client-subject booking is a studio's, and Payments'/CRM's concern, not this one.
        // #7480 — the filter is the SUBJECT, not whether a tenant is present: a practitioner's class in a studio's hall is booked by
        // the student's own actor under the hall's tenant, and it forms the same StudentProfile + teacher→student edge as a venue-less
        // class (the studio's CRM is never written for it).
        if (payload.Subject.Kind != BookingSubjectKind.PlatformActor)
        {
            if (payload.TenantId is null)
            {
                // Should be unreachable per Booking.cs's own construction invariant (a tenant-less booking is an
                // actor booking) — logged rather than thrown: an outbox handler must never poison a message over a
                // data shape it can safely decline instead (ADR-0015).
                _logger.LogWarning(
                    "BookingConfirmed {BookingId} carries no TenantId but a non-platform-actor Subject; skipping.",
                    payload.BookingId.Value);
            }

            return;
        }

        using var scope = _scopeFactory.CreateScope();
        var sp = scope.ServiceProvider;

        var slot = await sp.GetRequiredService<IScheduleSlotRepository>()
            .FindByIdAsync(new ScheduleSlotId(payload.SlotId.Value), cancellationToken)
            .ConfigureAwait(false);

        if (slot is null)
        {
            // Deleted between confirmation and drain — nothing to attribute the event to. Mirrors
            // OrderOnBookingConfirmedHandler's own "no slot" fallback: skip rather than throw.
            _logger.LogWarning(
                "BookingConfirmed {BookingId} names slot {SlotId}, which no longer exists; skipping.",
                payload.BookingId.Value, payload.SlotId.Value);
            return;
        }

        if (slot.Owner.Kind != SlotOwnerKind.Practitioner)
        {
            // ScheduleSlot.CreateCore refuses any other owner for a tenant-less slot
            // (schedule.venueless_slot_requires_practitioner_owner), and Booking.CreateForActorOnTenantSlot refuses a
            // non-practitioner slot — unreachable in practice, guarded for the same reason as the Subject check above.
            _logger.LogWarning(
                "Slot {SlotId} has a non-practitioner owner; skipping BookingConfirmed {BookingId}.",
                payload.SlotId.Value, payload.BookingId.Value);
            return;
        }

        var teacherId = PlatformActorId.From(slot.Owner.Id);
        var participantId = PlatformActorId.From(payload.Subject.Id);

        // #3229's own established fallback (DisciplinesSettingsPage.GetDisplayNameAsync) — used only if
        // AddEventParticipantToClientBaseHandler has to provision the participant's StudentProfile
        // defensively here. In the ordinary case the profile already exists (every account provisions
        // one at registration/facet-activation), so this rarely does anything at all.
        var command = new AddEventParticipantToClientBaseCommand(teacherId, participantId, "Student");

        // Idempotent under at-least-once redelivery: the handler itself checks for an existing profile
        // and an existing edge before writing either (AddEventParticipantToClientBaseHandler).
        await sp.GetRequiredService<AddEventParticipantToClientBaseHandler>()
            .HandleAsync(command, cancellationToken)
            .ConfigureAwait(false);

        if (participantId == teacherId)
            return;

        _logger.LogInformation(
            "Actor booking {BookingId} confirmed: participant {ParticipantId} added to teacher {TeacherId}'s portable ClientBase.",
            payload.BookingId.Value, participantId.Value, teacherId.Value);
    }

    private sealed record BookingConfirmedPayload(
        GuidValue? TenantId,
        GuidValue BookingId,
        SubjectPayload Subject,
        GuidValue SlotId,
        Guid? MembershipId,
        bool IsTrial,
        DateTimeOffset OccurredAtUtc,
        bool IsDiscountedTrial = false);

    private sealed record SubjectPayload(BookingSubjectKind Kind, Guid Id);

    private sealed record GuidValue(Guid Value);
}
