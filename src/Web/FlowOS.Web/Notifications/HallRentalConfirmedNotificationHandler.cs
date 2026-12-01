// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Leasing.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Web.Feed;
using FlowOS.Web.Localization;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Notifications;

// #11645 — tells the teacher that the hall rental they ASKED for is confirmed, with its window and the price taken at confirmation (D18-C1). Until now the only thing a confirmation told them was the offer notification of the
// lease it creates («вам пропонують кімнату … прийняти чи відхилити», "безкоштовно"), which was wrong in every part: nobody proposed anything, there is nothing to answer, and the price is on the request, not on the lease.
// Its destination is the event wizard with the rented hall and time (D52-X45). «Інфо», in the app only: the teacher asked for this, so there is no mail to send to someone who is not in the product. Correlated on the request, so a redelivery collides with the row the first attempt wrote.
internal sealed class HallRentalConfirmedNotificationHandler(
    RequestNotificationHandler requestNotification,
    ITenantRepository tenants,
    StudioTime studioTime,
    ILogger<HallRentalConfirmedNotificationHandler> logger) : IOutboxEventHandler
{
    public const string TemplateKey = "lease.rental_confirmed";

    // Where the notification leads when it cannot create the class any more (D52-X45): the rented spaces of the teacher.
    public static readonly string SpacesRoute = $"/me/feed?group={FeedGroupPolicy.StudioRelationsId}&view={FeedGroupPolicy.ViewLeases}";

    public string EventType => typeof(HallRentalConfirmed).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var confirmed = JsonSerializer.Deserialize<HallRentalConfirmed>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        var tenant = await tenants.FindAsync(confirmed.TenantId, cancellationToken).ConfigureAwait(false);
        var parameters = BuildParameters(tenant?.Name, confirmed);

        try
        {
            await requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    confirmed.TenantId, NotificationChannel.InApp, TemplateKey, $"actor:{confirmed.RequesterActorId.Value}", confirmed.RequestId.Value.ToString(), parameters,
                    IsRequeue: message.WasRequeued),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
        {
            // At-least-once delivery replaying an event already handled: the teacher has the row.
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            logger.LogWarning("Domain refused the {TemplateKey} notification for outbox message {OutboxId}: {Code}. Not retried.", TemplateKey, message.Id, ex.Message);
        }
    }

    // Formatted at request time in the product culture and the STUDIO's clock, as HostLeaseProposedNotificationHandler does and for the same reasons: this runs in the outbox drain worker, which has neither a request culture nor a zone.
    private IReadOnlyDictionary<string, string> BuildParameters(string? studioName, HallRentalConfirmed confirmed)
    {
        using var _ = NotificationCulture.Render();

        var from = studioTime.ToDisplay(confirmed.WindowStartUtc);
        var to = studioTime.ToDisplay(confirmed.WindowEndUtc);
        var parameters = new Dictionary<string, string>
        {
            ["Window"] = from.Date == to.Date ? $"{from:dd.MM.yyyy HH:mm}–{to:HH:mm}" : $"{from:dd.MM.yyyy HH:mm} – {to:dd.MM.yyyy HH:mm}",
            ["Price"] = confirmed.PriceKopecks == 0 ? AdminText.Get("State.HostLease.Free") : AdminMoneyDisplay.Format(confirmed.PriceKopecks),
            // D52-X45 — the class of the rented time. Whether it can still be made is asked when the notification is opened.
            [NotificationParameterKeys.TargetRoute] = HallRentalPrefill.Href(
                confirmed.TenantId.Value, confirmed.HallId, confirmed.WindowStartUtc, (int)(confirmed.WindowEndUtc - confirmed.WindowStartUtc).TotalMinutes),
        };

        // Absent rather than blank when the space no longer resolves: the body falls back to its parameter-free text instead of a sentence with a hole.
        if (!string.IsNullOrWhiteSpace(studioName))
            parameters["Name"] = studioName;

        return parameters;
    }
}
