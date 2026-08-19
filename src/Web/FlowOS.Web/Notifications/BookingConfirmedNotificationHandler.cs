// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.Logging;
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Web.Notifications;

// The first notification in FlowOS to travel by EVENT rather than by hand (ADR-0015, #2550).
//
// It replaces the call that used to sit inside EventDetailClient.RegisterAsync, wrapped in a try/catch
// that logged its own failure and moved on. That call could lose the message with no trace: if the
// process died between the booking's commit and the notification request, the student was booked and
// never told, and nothing recorded that anything was owed. BookingCreated is committed in the
// booking's own transaction, so the debt now survives the crash that used to erase it.
//
// It lives in the Web layer because Web is the composition root: Booking must not reference
// Notifications (AGENTS.md), and until the projection layer exists this is where two modules are
// allowed to meet (#1904).
public sealed class BookingConfirmedNotificationHandler : IOutboxEventHandler
{
    private readonly RequestNotificationHandler _requestNotification;
    private readonly ILogger<BookingConfirmedNotificationHandler> _logger;

    public BookingConfirmedNotificationHandler(
        RequestNotificationHandler requestNotification,
        ILogger<BookingConfirmedNotificationHandler> logger)
    {
        _requestNotification = requestNotification;
        _logger = logger;
    }

    public string EventType => "FlowOS.Modules.Booking.Domain.Events.BookingCreated";

    // Email is the always-works channel (#3671 — PO decision): it needs no binding, so it is requested
    // unconditionally. Telegram is requested alongside it when the client has an active binding, but is
    // no longer the only path — a tenant with no Telegram bot configured previously left the client with
    // zero working channels and no way to find out.
    private static readonly NotificationChannel[] Channels = [NotificationChannel.Email, NotificationChannel.Telegram];

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<BookingCreatedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.booking_created_unreadable");

        // Delivery is at-least-once, so this handler WILL sometimes see the same event twice — a
        // crash between the send and the stamp is enough. Idempotency is not added here: it already
        // exists, in the place that can actually enforce it. RequestNotificationHandler keys on
        // (tenant, recipient, correlation, channel, template) behind a filtered unique index, and the
        // correlation key is the booking's own id — so a replay collides with the row the first
        // attempt wrote and is refused by the database, not by a check that races.
        //
        // Each channel is requested independently: one channel's domain rejection (e.g. Telegram with no
        // bot configured) must not prevent the other (Email) from being requested at all.
        foreach (var channel in Channels)
        {
            try
            {
                await _requestNotification.HandleAsync(
                    new RequestNotificationCommand(
                        new TenantId(payload.TenantId.Value),
                        channel,
                        "booking.confirmed",
                        $"client:{payload.ClientId.Value}",
                        payload.BookingId.Value.ToString()),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
            {
                // Exactly the replay case above. The student already has the message; saying nothing is
                // the correct outcome, and letting this bubble would make the drain retry an event that
                // has, in fact, been fully handled.
            }
            // #2708 — ANY OTHER DOMAIN REJECTION IS PERMANENT FOR THIS EVENT, FOR THIS CHANNEL.
            //
            // A rejection is the domain saying no, and it will say no again: the channel is not configured, the
            // recipient names nobody, a rule refuses this notification. Letting it bubble makes the drain retry
            // an event that can never succeed — forever — and one poisoned message then sits at the head of an
            // ordered queue. So it is swallowed, and LOGGED: silence is what made the class invisible in the
            // first place (#2648, #2705). A non-domain fault (a NullReference, a broken DB) still bubbles, and
            // must: that one is a bug, and a retry can genuinely fix it. Swallowing per-channel, rather than
            // for the whole loop, is what lets Telegram's rejection leave Email untouched.
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                _logger.LogWarning(
                    "Domain refused the booking.confirmed notification on channel {Channel} for outbox message {OutboxId}: {Code}. "
                    + "Not retried — a rejection does not become acceptance.",
                    channel, message.Id, ex.Message);
            }
        }
    }

    // The event's own shape, as JSON. Value objects serialise as { "Value": "<guid>" }.
    private sealed record BookingCreatedPayload(
        GuidValue TenantId,
        GuidValue BookingId,
        GuidValue ClientId,
        GuidValue SlotId,
        DateTimeOffset OccurredAtUtc);

    private sealed record GuidValue(Guid Value);
}
