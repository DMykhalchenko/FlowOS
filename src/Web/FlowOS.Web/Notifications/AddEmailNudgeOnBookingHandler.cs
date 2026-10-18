// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Notifications;

// DEC-133 (#5894) — a phone-keyed account (DEC-116 (ruling 3 is DEC-117's)) books without an email, by owner ruling 2026-09-18,
// and is then asked to add one, with a link to where it is edited. BookingCreated is the trigger because
// it is the one event every booking path raises; the person behind it is the CRM client's linked actor.
//
// In-app only, filed like the first-run nudges: under TenantId.Platform (a person, not a studio, is asked),
// with one constant correlation, so the in-app unique index makes it ONE reminder per person — not one per
// booking, which for a regular would be a nag on every class. A person who adds an email is never asked.
public sealed class AddEmailNudgeOnBookingHandler : IOutboxEventHandler
{
    private const string Correlation = "add-email";

    private readonly IClientRepository _clients;
    private readonly UserManager<FlowOSUser> _users;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly ILogger<AddEmailNudgeOnBookingHandler> _logger;

    public AddEmailNudgeOnBookingHandler(
        IClientRepository clients,
        UserManager<FlowOSUser> users,
        RequestNotificationHandler requestNotification,
        ILogger<AddEmailNudgeOnBookingHandler> logger)
    {
        _clients = clients;
        _users = users;
        _requestNotification = requestNotification;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Booking.Domain.Events.BookingCreated).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<BookingCreatedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.booking_created_unreadable");

        // A venue-less booking is booked by the actor directly and never went through a CRM client, so it
        // carries no client to follow here (#4952).
        if (payload.TenantId is null || payload.ClientId is null)
            return;

        var client = await _clients
            .FindAsync(new ClientId(payload.ClientId.Value), new TenantId(payload.TenantId.Value), cancellationToken)
            .ConfigureAwait(false);
        if (client?.LinkedActorId is not { } actorId)
            return;

        var user = await _users.FindByIdAsync(actorId.Value.ToString()).ConfigureAwait(false);
        if (user is null || !string.IsNullOrWhiteSpace(user.Email))
            return;

        try
        {
            await _requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    TenantId.Platform,
                    NotificationChannel.InApp,
                    NudgeTemplateKeys.StudentAddEmail,
                    RecipientRef.ForActor(actorId.Value).ToString(),
                    Correlation),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
        {
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            _logger.LogWarning(
                "Domain refused the add-email nudge for outbox message {OutboxId}: {Code}. Not retried.",
                message.Id, ex.Message);
        }
    }

    private sealed record BookingCreatedPayload(
        GuidValue? TenantId,
        GuidValue BookingId,
        GuidValue? ClientId,
        DateTimeOffset OccurredAtUtc);

    private sealed record GuidValue(Guid Value);
}
