// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.Logging;
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Notifications;

// #3871 — the studio side of BookingCancelled. Its sibling BookingHostNotifiedNotificationHandler tells the
// host a seat was TAKEN (#3645); until this, nothing told them a seat was GIVEN BACK, so a studio watching
// its notifications saw bookings accumulate and never saw one leave.
//
// WHY TWO TEMPLATE KEYS AND NOT ONE. BookingCancelled is not one event semantically — its ReasonCode spans
// two genuinely different facts, and telling a host the wrong one is worse than telling them nothing:
//
//   * A PERSON cancelled — `client_request` (the client, via the app or the Telegram adapter), an
//     admin-supplied code (the studio itself, BookingAdminClient), or `reschedule` (the client moved to
//     another slot; they also generate a booking on the new one, which is correct information for whichever
//     host owns it, possibly a different one). Someone decided to leave. → `booking.host_cancelled`
//
//   * AN UNPAID HOLD LAPSED — `payment_expired` (ReleaseSeatOnPaymentExpiryHandler), `payment_failed`
//     (ReleaseSeatOnAbandonmentLapseHandler) or `payment_never_started`
//     (ReleaseSeatOnOrderUnattemptedHandler, #5566). Nobody cancelled anything; a reservation that was
//     never paid for timed out and the seat returned to stock. → `booking.host_seat_released`
//
// The lapse half is not optional politeness, and it is the reason this handler does not simply skip system
// cancellations: BookingCreated is raised at RESERVATION, before any payment step, so #3645 already told the
// host "New booking for your class" for every hold — including the ones that are never paid. Today that
// booking then vanishes in silence, which leaves the host's picture of their own class strictly WRONG rather
// than merely incomplete. Suppressing the lapse notification would preserve exactly that defect.
//
// A single key cannot carry the distinction, because RequestNotificationCommand has no parameter bag —
// templates are static per (key, locale), resolved by the channel's own resolver. So the reason is carried
// by CHOOSING THE KEY, which is the only mechanism the pipeline offers. Two keys, not five: the split that
// changes what a host should DO (refill a seat someone left vs. a hold that expired) is worth a message of
// its own; the difference between `client_request` and an admin code is not, and inventing a key per reason
// code would make every future code a silent no-template delivery failure (#3644's exact shape).
public sealed class BookingHostCancellationNotificationHandler : IOutboxEventHandler
{
    public const string CancelledTemplateKey = "booking.host_cancelled";
    public const string SeatReleasedTemplateKey = "booking.host_seat_released";

    // The reason codes raised by the three automatic seat-release handlers, which are the only cancellations
    // no human asked for. #5566 added the third and this line with it: the default below is deliberately
    // "a person cancelled", so a lapse code missing from this set does not fail — it tells the host someone
    // decided to leave, which is a false claim about their own class rather than a missing message. Matched exactly, and anything unrecognised falls to the person-cancelled key:
    // a new reason code is far more likely to be another way a PERSON cancels than a new lapse mechanism,
    // and that default degrades to a slightly generic message rather than to a false "expired" claim.
    private static readonly HashSet<string> LapseReasonCodes =
        new(StringComparer.Ordinal) { "payment_expired", "payment_failed", "payment_never_started" };

    private static readonly NotificationChannel[] Channels = [NotificationChannel.Email, NotificationChannel.Telegram];

    private readonly BookingHostRecipientResolver _recipients;
    private readonly HostChannelReachability _reachability;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly IClientRepository _clients;
    private readonly IScheduleSlotRepository _slots;
    private readonly HostPushRequester _push;
    private readonly ILogger<BookingHostCancellationNotificationHandler> _logger;

    public BookingHostCancellationNotificationHandler(
        BookingHostRecipientResolver recipients,
        HostChannelReachability reachability,
        RequestNotificationHandler requestNotification,
        IClientRepository clients,
        IScheduleSlotRepository slots,
        HostPushRequester push,
        ILogger<BookingHostCancellationNotificationHandler> logger)
    {
        _recipients = recipients;
        _reachability = reachability;
        _requestNotification = requestNotification;
        _clients = clients;
        _slots = slots;
        _push = push;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Booking.Domain.Events.BookingCancelled).FullName!;

    // Used to self-catch here because OutboxDrainer ran every subscriber of one message inside a single
    // try: an exception here would have skipped BookingCancelled's other two subscribers (the seat
    // release, #2559, and the refund-owed obligation, DEC-069/#3415) rather than just this notification.
    // OutboxDrainer now isolates each subscriber's failure (#5262) — a throwing handler no longer denies
    // the event to a co-subscriber — so that workaround is gone. An exception here is now recorded on the
    // row (Attempts/LastError) and retried like any other handler failure, without gating the others.
    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<BookingCancelledPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.booking_cancelled_unreadable");

        // #6311 / DEC-119 — a venue-less booking serializes TenantId as JSON null. It has no studio and so no
        // studio host to tell; the person who cancelled it is the class's own teacher.
        if (payload.TenantId is null)
        {
            // A payload with neither a tenant NOR a booking/slot is not a venue-less cancellation, it is an
            // unreadable one — that stays a failure so it is recorded and retried, not swallowed.
            if (payload.BookingId is null || payload.SlotId is null)
                throw new InvalidOperationException("outbox.booking_cancelled_unreadable");
            return;
        }

        // #7480 — a practitioner's class in a studio's hall: the booking carries the hall's tenant AND the student's actor, with no
        // studio Client. The studio is not told about a person who is not its client (it sees a number, never the people), and
        // payload.ClientId is absent for it — the practitioner's own cancellation needs no notice to anyone.
        if (payload.Subject is { Kind: FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind.PlatformActor })
            return;

        // #6591 — the host cancelled the whole class and each booking followed it: telling them "someone
        // gave back a seat" once per participant would report their own action back to them as news.
        if (payload.ReasonCode == FlowOS.Modules.Booking.Domain.Entities.BookingCancellationReasons.ClassCancelled)
            return;

        // #7486 — the host's own merge of two clients cancelled the duplicate: telling them «someone gave back a seat» would report their own action back to them as news.
        if (payload.ReasonCode == FlowOS.Modules.Booking.Domain.Entities.BookingCancellationReasons.MergeDuplicate)
            return;

        // #8674 — the account merge cancelled a person's duplicate seat: nobody gave a seat back, and the person still holds the class.
        if (payload.ReasonCode == FlowOS.Modules.Booking.Domain.Entities.BookingCancellationReasons.AccountMergeDuplicate)
            return;

        // #12188 (D52-X65) — the space cancelled one booking from the class roster: the host did it herself, so it is not news to her.
        if (payload.ReasonCode == FlowOS.Modules.Booking.Domain.Entities.BookingCancellationReasons.CancelledBySpace)
            return;

        // #7328 — a walk-in admission that failed after its booking: the host is the one who just tried to admit them and was
        // told so on the spot; the withdrawn booking is not news.
        if (payload.ReasonCode == FlowOS.Modules.Booking.Domain.Entities.BookingCancellationReasons.WalkInAdmissionFailed)
            return;

        var tenantId = new TenantId(payload.TenantId.Value);

        var resolved = await _recipients
            .ResolveAsync(tenantId, new ScheduleSlotId(payload.SlotId.Value), cancellationToken)
            .ConfigureAwait(false);

        if (resolved is null)
        {
            _logger.LogWarning(
                "No notifiable host actor for cancelled booking {BookingId} on tenant {TenantId} — studio has " +
                "no linked instructor and no Host-role account. Not retried.",
                payload.BookingId.Value, tenantId.Value);
            return;
        }

        var templateKey = TemplateKeyFor(payload.ReasonCode);
        var recipient = RecipientRef.ForActor(resolved.Value.ActorId.Value).ToString();

        // #4139 — the destination, from the branch that resolved this recipient. Same rule as the booking
        // sibling, and shared through the same resolver so the two cannot answer it differently.
        var target = NotificationTarget.ForBookingHost(resolved.Value.Kind, payload.SlotId.Value);

        // #3893 — ask which channels can actually reach this person BEFORE writing a row. A channel they
        // never connected produced a request that could only fail, three retries deep, on every single
        // notification. Email is never filtered out, so a host who has connected nothing still hears.
        var channels = await _reachability
            .FilterAsync(Channels, tenantId, resolved.Value.ActorId, cancellationToken)
            .ConfigureAwait(false);

        // #3890 — same read shape as the booking-created sibling: the client and class name, from data
        // already reachable through this event's own payload and the slot BookingHostRecipientResolver
        // already joined through. Either can come back null; a missing Name/ClassName makes the resolvers
        // degrade to the static text rather than leaking a raw placeholder.
        var client = await _clients
            .FindAsync(new ClientId(payload.ClientId.Value), tenantId, cancellationToken)
            .ConfigureAwait(false);
        var slot = await _slots
            .FindAsync(new ScheduleSlotId(payload.SlotId.Value), tenantId, cancellationToken)
            .ConfigureAwait(false);
        var parameters = BookingHostNotifiedNotificationHandler.BuildParameters(client, slot, target);

        // Same idempotency/rejection shape as the booking sibling: delivery is at-least-once, a replay
        // collides with the row the first attempt wrote (unique on tenant/recipient/correlation/channel/
        // template) and is refused by the database rather than raced here; any other domain rejection is
        // permanent for this event on this channel and must not be retried forever.
        // D52-X25 — someone left the class (or an unpaid hold lapsed): the leader or the host of the space is told by push too, when they have a device.
        await _push.RequestAsync(
            tenantId, templateKey, resolved.Value.Kind is BookingHostRecipientKind.LinkedInstructor ? EventRelation.Leads : EventRelation.Hosts, resolved.Value.ActorId,
            payload.BookingId.Value.ToString(), HostPushRequester.WithoutPersonNames(parameters), message.WasRequeued, cancellationToken).ConfigureAwait(false);

        foreach (var channel in channels)
        {
            try
            {
                await _requestNotification.HandleAsync(
                    new RequestNotificationCommand(
                        tenantId,
                        channel,
                        templateKey,
                        recipient,
                        payload.BookingId.Value.ToString(),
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
                    templateKey, channel, message.Id, ex.Message);
            }
        }
    }

    public static string TemplateKeyFor(string reasonCode) =>
        LapseReasonCodes.Contains(reasonCode) ? SeatReleasedTemplateKey : CancelledTemplateKey;

    // The event's own shape, as JSON. Value objects serialise as { "Value": "<guid>" }; ReasonCode is a
    // plain string on the event.
    private sealed record BookingCancelledPayload(
        GuidValue? TenantId,
        GuidValue BookingId,
        GuidValue ClientId,
        GuidValue SlotId,
        DateTimeOffset OccurredAtUtc,
        string ReasonCode,
        BookingSubjectPayload? Subject = null);

    private sealed record BookingSubjectPayload(FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind Kind, Guid Id);

    private sealed record GuidValue(Guid Value);
}
