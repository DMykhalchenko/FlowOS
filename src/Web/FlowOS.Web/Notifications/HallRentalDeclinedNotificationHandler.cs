// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Web.Localization;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Notifications;

// #13163 (board EventDetailRentalDeclined, D18-H7) — tells the teacher that the hall rental they ASKED for was refused. The mirror of HallRentalConfirmedNotificationHandler: «Інфо», in the app only, no mail, and no
// price (nothing was taken). The event carries no window, so it is read from the request; a request that cannot be read leaves the window out and the body falls back to its parameter-free text.
internal sealed class HallRentalDeclinedNotificationHandler(
    RequestNotificationHandler requestNotification,
    ITenantRepository tenants,
    IHallRentalRequestRepository requests,
    StudioTime studioTime,
    ILogger<HallRentalDeclinedNotificationHandler> logger) : IOutboxEventHandler
{
    public const string TemplateKey = "lease.rental_declined";

    // Where the notification leads: the search for another hall (board EventDetailRentalDeclined, main key «Знайти зал»).
    public const string FindHallRoute = "/practitioner/find-hall";

    public string EventType => typeof(HallRentalDeclined).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var declined = JsonSerializer.Deserialize<HallRentalDeclined>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        var tenant = await tenants.FindAsync(declined.TenantId, cancellationToken).ConfigureAwait(false);
        var request = await requests.FindAsync(declined.TenantId, declined.RequestId, cancellationToken).ConfigureAwait(false);
        var parameters = BuildParameters(tenant?.Name, request?.WindowStartUtc, request?.WindowEndUtc);

        try
        {
            await requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    declined.TenantId, NotificationChannel.InApp, TemplateKey, $"actor:{declined.RequesterActorId.Value}", declined.RequestId.Value.ToString(), parameters,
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

    // Formatted at request time in the product culture and the STUDIO's clock, as the confirmed one is, for the same reason: this runs in the outbox drain worker, which has no request culture.
    private Dictionary<string, string> BuildParameters(string? studioName, DateTimeOffset? windowStartUtc, DateTimeOffset? windowEndUtc)
    {
        using var _ = NotificationCulture.Render();

        var parameters = new Dictionary<string, string>
        {
            [NotificationParameterKeys.TargetRoute] = FindHallRoute,
        };

        if (!string.IsNullOrWhiteSpace(studioName))
            parameters["Name"] = studioName;

        if (windowStartUtc is { } start && windowEndUtc is { } end)
        {
            var from = studioTime.ToDisplay(start);
            var to = studioTime.ToDisplay(end);
            parameters["Window"] = from.Date == to.Date ? $"{from:dd.MM.yyyy HH:mm}–{to:HH:mm}" : $"{from:dd.MM.yyyy HH:mm} – {to:dd.MM.yyyy HH:mm}";
        }

        return parameters;
    }
}
