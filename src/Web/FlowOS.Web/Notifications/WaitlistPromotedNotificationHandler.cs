// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.Logging;
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Geo;
using FlowOS.Web.Localization;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Notifications;

// #2559 — tells the person the queue moved for them.
//
// It is a SEPARATE handler from the promotion itself, and deliberately so. The promotion answers
// "a seat freed up"; this answers "you were promoted". Folding both into one reaction would mean a
// failure to send made the promotion look like it never happened — and the drain would retry, and
// promote the NEXT person too. One event, one consequence: that is what the log is for.
//
// The seat is not held (owner ruling 2026-07-12) — whoever books first takes it — so this message is
// the whole of what the person gets. Without it the promotion is a status line in a feed cell that
// they learn about only by opening the app, and the freed seat goes empty anyway, which is exactly
// the defect being fixed. NOTE: it can only reach someone who has bound Telegram, and today the app
// never asks anyone to (#2570). That half is filed, not assumed.
public sealed class WaitlistPromotedNotificationHandler : IOutboxEventHandler
{
    private readonly RequestNotificationHandler _requestNotification;
    private readonly StudioTime _studioTime;
    private readonly IScheduleSlotRepository _slots;
    private readonly ITenantRepository _tenants;
    private readonly ILogger<WaitlistPromotedNotificationHandler> _logger;

    public WaitlistPromotedNotificationHandler(
        RequestNotificationHandler requestNotification,
        StudioTime studioTime,
        IScheduleSlotRepository slots,
        ITenantRepository tenants,
        ILogger<WaitlistPromotedNotificationHandler> logger)
    {
        _requestNotification = requestNotification;
        _studioTime = studioTime;
        _slots = slots;
        _tenants = tenants;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Booking.Domain.Events.WaitlistPromoted).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<WaitlistPromotedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.waitlist_promoted_unreadable");

        // #4143 — the hold window, as the recipient will read it. Formatted here rather than carried as an
        // invariant timestamp: every other string this notification's copy is built from (Subject, Body)
        // resolves against the culture it is RENDERED in, so a value formatted any other way would be the
        // one string in the message that disagreed with its own language.
        //
        // #4681 — and that is why it cannot be CurrentUICulture. This runs in the outbox drain worker, which
        // has no request culture, so the ambient one is the host process's — English on a container that
        // ships no LANG. The dispatch workers now render in the product default; this matches them.
        // The residual gap is one string wide and named: a Telegram binding whose LanguageCode is `en` gets
        // Ukrainian-copy substitution here, because a parameter is built before we know which channel and
        // which recipient language will render it. #1015 (a persisted per-user language) is what closes it.
        var parameters = new Dictionary<string, string>
        {
            // #6345 — the class whose seat freed up, where the booking is made; without it the card fell
            // through to the "waitlist" catch-all and opened the feed.
            [NotificationParameterKeys.TargetRoute] = NotificationTarget.ForEvent(payload.SlotId.Value),
            ["DeadlineAt"] = _studioTime.ToDisplay(payload.PromotionExpiresAtUtc).ToString("d MMMM, HH:mm", NotificationCulture.Of()),
        };

        // DEC-338 (#7627) — «Маршрут»: a map search for the space's address, only for a class held in a hall (an online class has none).
        var routeUrl = await RouteUrlAsync(payload, cancellationToken);
        if (routeUrl is not null)
            parameters[TelegramNotificationDispatchWorker.RouteUrlParameter] = routeUrl;

        try
        {
            await _requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    new TenantId(payload.TenantId.Value),
                    NotificationChannel.Telegram,
                    TelegramTemplateKeys.WaitlistPromoted,
                    payload.SubjectKind == FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind.PlatformActor
                        ? $"actor:{payload.ClientId.Value}"
                        : $"client:{payload.ClientId.Value}",
                    payload.EntryId.Value.ToString(),
                    parameters,
                    IsRequeue: message.WasRequeued),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
        {
            // At-least-once delivery replaying an event that was already fully handled. The person has
            // the message; saying nothing is correct, and letting this bubble would make the drain
            // retry forever. The correlation key is the waitlist entry's own id, so a replay collides
            // with the row the first attempt wrote and is refused by the DATABASE, not by a check that
            // races with itself.
        }
        // #2708 — ANY OTHER DOMAIN REJECTION IS PERMANENT FOR THIS EVENT.
        //
        // A rejection is the domain saying no, and it will say no again: the channel is not configured, the
        // recipient names nobody, a rule refuses this notification. Letting it bubble makes the drain retry
        // an event that can never succeed — forever — and one poisoned message then sits at the head of an
        // ordered queue. So it is swallowed, and LOGGED: silence is what made the class invisible in the
        // first place (#2648, #2705). A non-domain fault (a NullReference, a broken DB) still bubbles, and
        // must: that one is a bug, and a retry can genuinely fix it.
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            _logger.LogWarning(
                "Domain refused the waitlist.promoted notification for outbox message {OutboxId}: {Code}. "
                + "Not retried — a rejection does not become acceptance.",
                message.Id, ex.Message);
        }
    }

    private async Task<string?> RouteUrlAsync(WaitlistPromotedPayload payload, CancellationToken cancellationToken)
    {
        var tenantId = new TenantId(payload.TenantId.Value);
        var slot = await _slots.FindAsync(new ScheduleSlotId(payload.SlotId.Value), tenantId, cancellationToken).ConfigureAwait(false);
        if (slot?.HallId is null)
            return null;

        var tenant = await _tenants.FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var address = SpaceAddress.Line(tenant?.StreetAddress, tenant?.AddressLocality, null);
        return string.IsNullOrWhiteSpace(address)
            ? null
            : "https://www.google.com/maps/search/?api=1&query=" + Uri.EscapeDataString(address);
    }

    // The event's own shape, as JSON. Value objects serialise as { "Value": "<guid>" }.
    private sealed record WaitlistPromotedPayload(
        GuidValue TenantId,
        GuidValue EntryId,
        GuidValue ClientId,
        GuidValue SlotId,
        DateTimeOffset OccurredAtUtc,
        DateTimeOffset PromotionExpiresAtUtc,
        FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind SubjectKind = FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind.Client);

    private sealed record GuidValue(Guid Value);
}
