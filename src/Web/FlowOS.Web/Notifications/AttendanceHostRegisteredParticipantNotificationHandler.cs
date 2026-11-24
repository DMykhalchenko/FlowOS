// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.Logging;
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Notifications;

// #6126 — the notification half of epic #6122: a host adding someone to the roster during class (walk-in,
// linked or unlinked — DEC-057) is a roster change the studio would not otherwise see until the class
// closed, mirroring #3871's reasoning for a cancelled booking. Reuses BookingHostRecipientResolver's chain
// rather than a second copy (its own doc comment names exactly this risk — #2507/#2530).
//
// WHY ONLY A FRESH ADD, NOT EVERY ParticipantMarkedPresent RAISE FOR A WALK-IN PART. The same event shape
// is re-raised by ActOccurrence.CorroborateWalkInAfterSeal when the walk-in later self-attests their own
// presence within the reflection window — the event itself carries nothing that tells the two apart
// (OccurrenceId/Role/Subject/CommitKind/OccurredAtUtc are identical either time). The part's OWN current
// state is what differs: a freshly host-added walk-in has no SelfAttestedAt yet; a corroborated one always
// does, because CorroborateWalkInAfterSeal is the thing that stamps it. By the time this handler drains the
// event, the part already reflects whichever raised it — so re-fetching the occurrence and checking
// SelfAttestedAt on the matching part is what distinguishes "the host just added them" (notify) from "they
// corroborated a walk-in the host already added" (skip — the studio was already told once).
public sealed class AttendanceHostRegisteredParticipantNotificationHandler : IOutboxEventHandler
{
    public const string TemplateKey = "attendance.host_registered_participant";

    private static readonly NotificationChannel[] Channels = [NotificationChannel.Email, NotificationChannel.Telegram];

    private readonly IActOccurrenceRepository _occurrences;
    private readonly IClientRepository _clients;
    private readonly IScheduleSlotRepository _slots;
    private readonly BookingHostRecipientResolver _recipients;
    private readonly HostChannelReachability _reachability;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly HostPushRequester _push;
    private readonly ILogger<AttendanceHostRegisteredParticipantNotificationHandler> _logger;

    public AttendanceHostRegisteredParticipantNotificationHandler(
        IActOccurrenceRepository occurrences,
        IClientRepository clients,
        IScheduleSlotRepository slots,
        BookingHostRecipientResolver recipients,
        HostChannelReachability reachability,
        RequestNotificationHandler requestNotification,
        HostPushRequester push,
        ILogger<AttendanceHostRegisteredParticipantNotificationHandler> logger)
    {
        _occurrences = occurrences;
        _clients = clients;
        _slots = slots;
        _recipients = recipients;
        _reachability = reachability;
        _requestNotification = requestNotification;
        _push = push;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Attendance.Domain.Events.ParticipantMarkedPresent).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<ParticipantMarkedPresentPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.participant_marked_present_unreadable");

        // Only the roster's walk-in path (linked or DEC-057 surrogate) — a booked/self-attested student was
        // already told about via booking.host_notified at booking time (#3645), and a Teacher/Host part is
        // never raised with CommitKind.WalkIn.
        if (payload.CommitKind != CommitKind.WalkIn || payload.Role != ActRole.Student)
            return;

        var tenantId = message.TenantId
            ?? throw new InvalidOperationException("outbox.participant_marked_present_missing_tenant");

        var occurrenceId = new ActOccurrenceId(payload.OccurrenceId.Value);
        var occurrence = await _occurrences.FindAsync(occurrenceId, tenantId, cancellationToken).ConfigureAwait(false);
        if (occurrence is null)
            return; // The occurrence is gone by the time this drained — nothing left to notify about.

        var subject = new TrustSubjectRef(payload.Subject.Kind, payload.Subject.Opaque);
        var part = occurrence.Parts.FirstOrDefault(p => p.Role == ActRole.Student && p.Subject == subject);
        if (part is null || part.CommitKind != CommitKind.WalkIn || part.SelfAttestedAt.HasValue)
            return;

        var client = subject.Kind == TrustSubjectKind.PlatformActor
            ? await _clients.FindByLinkedActorAsync(
                tenantId, new PlatformActorId(subject.Opaque), cancellationToken).ConfigureAwait(false)
            : await _clients.FindAsync(
                new FlowOS.Modules.CRM.Domain.ValueObjects.ClientId(subject.Opaque), tenantId, cancellationToken).ConfigureAwait(false);

        // The Feature's own contract (#6126): fires only when the added participant is reachable by phone,
        // never for a contact-less/name-only add.
        if (client is null || client.IsErased || string.IsNullOrWhiteSpace(client.Phone))
            return;

        var slotId = new ScheduleSlotId(occurrence.SlotId.Value);
        var resolved = await _recipients.ResolveAsync(tenantId, slotId, cancellationToken).ConfigureAwait(false);
        if (resolved is null)
        {
            _logger.LogWarning(
                "No notifiable host actor for occurrence {OccurrenceId} on tenant {TenantId} — studio has no " +
                "linked instructor and no Host-role account. Not retried.",
                occurrenceId.Value, tenantId.Value);
            return;
        }

        var recipient = RecipientRef.ForActor(resolved.Value.ActorId.Value).ToString();
        var target = NotificationTarget.ForBookingHost(resolved.Value.Kind, slotId.Value);

        var channels = await _reachability
            .FilterAsync(Channels, tenantId, resolved.Value.ActorId, cancellationToken)
            .ConfigureAwait(false);

        var slot = await _slots.FindAsync(slotId, tenantId, cancellationToken).ConfigureAwait(false);
        var parameters = BookingHostNotifiedNotificationHandler.BuildParameters(client, slot, target);

        // No BookingId/PartId exists to key this event on, so the correlation key is the (occurrence,
        // subject) pair — stable across an at-least-once retry within the same drain, same idempotency
        // shape as every other host-addressed handler.
        var correlationKey = $"{occurrenceId.Value}:{subject.Opaque}";

        // D52-X25 — a participant registered on the roster: the leader or the host of the space is told by push too, when they have a device.
        await _push.RequestAsync(
            tenantId, TemplateKey, resolved.Value.Kind is BookingHostRecipientKind.LinkedInstructor ? EventRelation.Leads : EventRelation.Hosts, resolved.Value.ActorId,
            correlationKey, HostPushRequester.WithoutPersonNames(parameters), message.WasRequeued, cancellationToken).ConfigureAwait(false);

        foreach (var channel in channels)
        {
            try
            {
                await _requestNotification.HandleAsync(
                    new RequestNotificationCommand(
                        tenantId,
                        channel,
                        TemplateKey,
                        recipient,
                        correlationKey,
                        parameters,
                        IsRequeue: message.WasRequeued),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
            {
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                _logger.LogWarning(
                    "Domain refused the {TemplateKey} notification on channel {Channel} for outbox message {OutboxId}: {Code}. " +
                    "Not retried — a rejection does not become acceptance.",
                    TemplateKey, channel, message.Id, ex.Message);
            }
        }
    }

    // The event's own shape, as JSON. Value objects serialise as { "Value": "<guid>" }; TrustSubjectRef as
    // { "Kind": <int>, "Opaque": "<guid>" } (its two public properties); enums as their underlying int —
    // System.Text.Json's default converter, no JsonStringEnumConverter is registered for the outbox.
    private sealed record ParticipantMarkedPresentPayload(
        GuidValue OccurrenceId,
        ActRole Role,
        SubjectPayload Subject,
        CommitKind CommitKind,
        DateTimeOffset OccurredAtUtc);

    private sealed record SubjectPayload(TrustSubjectKind Kind, Guid Opaque);

    private sealed record GuidValue(Guid Value);
}
