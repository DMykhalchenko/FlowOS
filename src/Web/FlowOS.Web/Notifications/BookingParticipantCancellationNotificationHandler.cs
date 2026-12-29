// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Localization;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Notifications;

// #6553 — BookingCancelled had four subscribers (waitlist promotion, refund-owed, the studio host's own
// notice, the studio open-place announcement) and none addressed the person the booking was actually FOR.
// A studio or a venue-less event's teacher could remove someone from a class and that person would find
// out only by opening the app and noticing their own booking was gone.
//
// DUAL SUBJECT, ONE HANDLER. Booking.Subject (DEC-119) is a Client (tenant-scoped, resolved through CRM
// like BookingConfirmedNotificationHandler's own recipient) or a PlatformActor (a venue-less booking's
// participant, who has no CRM record at all — #5158/#6311). Both resolve to an actor-addressed-or-client
// RecipientRef; the PlatformActor branch mirrors SubscriptionSubjectNotificationHandler's own precedent for
// "no real tenant, address the actor directly": TenantId.Platform stands in for RequestNotificationCommand's
// required TenantId, since RequestNotificationHandler routes an actor-addressed recipient on
// RecipientRef.IsActor, never on TenantId.
//
// WHICH REASON CODES ACTUALLY NOTIFY. The issue's own acceptance criteria name two: a self-inflicted cancel
// (the participant's own client_request, or their own self-service reschedule) and a system release (an
// unpaid hold's payment_expired/payment_failed/payment_never_started lapse) must NOT notify — the person
// already knows, or nobody decided anything. This handler extends that same reasoning to `host_transfer`
// (#6223's host-initiated reschedule): it is a MOVE, not an abandonment — the participant keeps their spot,
// just on a different slot, and BookingConfirmedNotificationHandler already tells them about the new one.
// Telling them the old one was "cancelled" on top of that would read as losing a booking they still have.
// Every other reason code — a studio's own typed explanation, `host_added_in_error`, or a venue-less
// teacher's typed cancellation reason — is someone ELSE deciding the participant is no longer coming, which
// is exactly what this handler exists to say. An unrecognised future code defaults to notifying, the same
// posture BookingHostCancellationNotificationHandler takes for its own default: the failure mode of a wrong
// "yes" is one extra email, and of a wrong "no" is a person who never finds out.
internal sealed class BookingParticipantCancellationNotificationHandler : IOutboxEventHandler
{
    public const string TemplateKey = "booking.participant_cancelled";

    private static readonly HashSet<string> SuppressedReasonCodes =
        new(StringComparer.Ordinal) { "client_request", "reschedule", "host_transfer", "payment_expired", "payment_failed", "payment_never_started", FlowOS.Modules.Booking.Domain.Entities.BookingCancellationReasons.WalkInAdmissionFailed, FlowOS.Modules.Booking.Domain.Entities.BookingCancellationReasons.MergeDuplicate, FlowOS.Modules.Booking.Domain.Entities.BookingCancellationReasons.AccountMergeDuplicate };

    private static readonly NotificationChannel[] Channels = [NotificationChannel.Email, NotificationChannel.Telegram];

    private readonly RequestNotificationHandler _requestNotification;
    private readonly IClientRepository _clients;
    private readonly HostChannelReachability _reachability;
    private readonly IScheduleSlotRepository _slots;
    private readonly IHallRepository _halls;
    private readonly StudioTime _studioTime;
    private readonly IStringLocalizer<SharedResource> _localizer;
    private readonly HostPushRequester _push;
    private readonly ILogger<BookingParticipantCancellationNotificationHandler> _logger;
    private readonly Microsoft.AspNetCore.Identity.UserManager<FlowOS.Modules.Platform.Domain.Identity.FlowOSUser>? _users;
    private readonly FamilyAddressee? _family;

    public BookingParticipantCancellationNotificationHandler(
        RequestNotificationHandler requestNotification,
        IClientRepository clients,
        HostChannelReachability reachability,
        IScheduleSlotRepository slots,
        IHallRepository halls,
        StudioTime studioTime,
        IStringLocalizer<SharedResource> localizer,
        HostPushRequester push,
        ILogger<BookingParticipantCancellationNotificationHandler> logger,
        Microsoft.AspNetCore.Identity.UserManager<FlowOS.Modules.Platform.Domain.Identity.FlowOSUser>? users = null,
        FamilyAddressee? family = null)
    {
        _family = family;
        _requestNotification = requestNotification;
        _clients = clients;
        _reachability = reachability;
        _slots = slots;
        _halls = halls;
        _studioTime = studioTime;
        _localizer = localizer;
        _push = push;
        _logger = logger;
        _users = users;
    }

    public string EventType => typeof(FlowOS.Modules.Booking.Domain.Events.BookingCancelled).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<BookingCancelledPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.booking_cancelled_unreadable");

        if (SuppressedReasonCodes.Contains(payload.ReasonCode))
            return;

        var tenantId = payload.TenantId is { } t ? new TenantId(t.Value) : (TenantId?)null;
        var subjectId = payload.Subject.Id;

        string recipient;
        IReadOnlyList<NotificationChannel> channels;
        Client? client = null;
        string? childName = null;
        ScheduleSlot? slot;
        PlatformActorId? person;

        if (payload.Subject.Kind == BookingSubjectKind.Client)
        {
            if (tenantId is not { } clientTenantId)
                throw new InvalidOperationException("outbox.booking_cancelled_unreadable");

            client = await _clients.FindAsync(new FlowOS.Modules.CRM.Domain.ValueObjects.ClientId(subjectId), clientTenantId, cancellationToken)
                .ConfigureAwait(false);
            if (_family is not null)
                (client, childName) = await _family.ForBookingAsync(clientTenantId, client, payload.BookingId.Value, cancellationToken).ConfigureAwait(false);
            person = client?.LinkedActorId;
            recipient = RecipientRef.ForClient(childName is null ? subjectId : client!.Id.Value).ToString();
            channels = client?.LinkedActorId is { } linkedActorId
                ? await _reachability.FilterAsync(Channels, clientTenantId, linkedActorId, cancellationToken).ConfigureAwait(false)
                : [NotificationChannel.Email];
            channels = await ClientEmailAddress.RequestableAsync(client, channels, _users, cancellationToken).ConfigureAwait(false);
            slot = await _slots.FindAsync(new ScheduleSlotId(payload.SlotId.Value), clientTenantId, cancellationToken)
                .ConfigureAwait(false);
        }
        else
        {
            var actorId = new PlatformActorId(subjectId);
            person = actorId;
            recipient = RecipientRef.ForActor(subjectId).ToString();
            channels = await _reachability.FilterAsync(Channels, TenantId.Platform, actorId, cancellationToken)
                .ConfigureAwait(false);
            // Cross-tenant by-id: a venue-less slot has no tenant to look it up under.
            slot = await _slots.FindByIdAsync(new ScheduleSlotId(payload.SlotId.Value), cancellationToken)
                .ConfigureAwait(false);
        }

        var requestTenantId = tenantId ?? TenantId.Platform;
        var target = slot is not null ? NotificationTarget.ForEvent(slot.Id.Value) : "/me/feed";
        var parameters = new Dictionary<string, string> { [NotificationParameterKeys.TargetRoute] = target };
        if (!string.IsNullOrWhiteSpace(slot?.Title))
            parameters["ClassName"] = slot.Title;
        if (slot is not null)
            parameters["When"] = _studioTime.ToDisplay(slot.ScheduledRange.StartUtc).ToString("d MMMM, HH:mm", NotificationCulture.Of());
        var where = await ResolveWhereAsync(slot, tenantId, cancellationToken).ConfigureAwait(false);
        if (where is not null)
            parameters["Where"] = where;
        ConfidentialClassNotice.Neutralise(slot, parameters);
        var sentWith = ChildClassName.Add(parameters, childName);

        foreach (var channel in channels)
        {
            try
            {
                await _requestNotification.HandleAsync(
                    new RequestNotificationCommand(
                        requestTenantId,
                        channel,
                        TemplateKey,
                        recipient,
                        payload.BookingId.Value.ToString(),
                        sentWith,
                        IsRequeue: message.WasRequeued),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
            {
                // At-least-once delivery: a replay collides with the row the first attempt wrote (unique on
                // tenant/recipient/correlation/channel/template) and is refused by the database, not raced here.
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                _logger.LogWarning(
                    "Domain refused the {TemplateKey} notification on channel {Channel} for outbox message {OutboxId}: {Code}. " +
                    "Not retried — a rejection does not become acceptance.",
                    TemplateKey, channel, message.Id, ex.Message);
            }
        }

        // D52-X25 — someone else cancelled the student's booking: pushed too when they have a device, «Термін» within 24 h of the class and «Інфо» later (or when the class is unknown).
        if (person is { } actor)
            await _push.RequestAsync(
                requestTenantId, TemplateKey, EventRelation.Attends, actor, payload.BookingId.Value.ToString(), HostPushRequester.WithoutPersonNames(sentWith),
                message.WasRequeued, slot?.ScheduledRange.StartUtc, cancellationToken).ConfigureAwait(false);
    }

    // Same rule as BookingConfirmedNotificationHandler's own resolver: a venue-less slot's HallId is always
    // null (Online), so the halls repository — which needs a real tenant — is never reached on that branch.
    private async Task<string?> ResolveWhereAsync(ScheduleSlot? slot, TenantId? tenantId, CancellationToken cancellationToken)
    {
        if (slot is null)
            return null;
        if (slot.HallId is not { } hallId || tenantId is not { } realTenantId)
        {
            using var culture = NotificationCulture.Render();
            return _localizer["Notifications.Where.Online"].Value;
        }

        var hall = await _halls.FindAsync(hallId, realTenantId, cancellationToken).ConfigureAwait(false);
        return hall?.Name;
    }

    // The event's own current shape (DEC-119): TenantId is nullable and the subject is discriminated rather
    // than a flat ClientId — unlike the older sibling handlers, this one was written after that shape landed
    // and so reads it directly instead of through the ClientId/TenantId backward-compatible facade.
    private sealed record BookingCancelledPayload(
        GuidValue? TenantId,
        GuidValue BookingId,
        BookingSubjectPayload Subject,
        GuidValue SlotId,
        DateTimeOffset OccurredAtUtc,
        string ReasonCode);

    private sealed record BookingSubjectPayload(BookingSubjectKind Kind, Guid Id);

    private sealed record GuidValue(Guid Value);
}
