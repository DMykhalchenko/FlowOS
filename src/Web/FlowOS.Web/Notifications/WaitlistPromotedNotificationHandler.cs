using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Telegram.Application;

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

    public WaitlistPromotedNotificationHandler(RequestNotificationHandler requestNotification) =>
        _requestNotification = requestNotification;

    public string EventType => "FlowOS.Modules.Booking.Domain.Events.WaitlistPromoted";

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<WaitlistPromotedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.waitlist_promoted_unreadable");

        try
        {
            await _requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    new TenantId(payload.TenantId.Value),
                    NotificationChannel.Telegram,
                    TelegramTemplateKeys.WaitlistPromoted,
                    $"client:{payload.ClientId.Value}",
                    payload.EntryId.Value.ToString()),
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
    }

    // The event's own shape, as JSON. Value objects serialise as { "Value": "<guid>" }.
    private sealed record WaitlistPromotedPayload(
        GuidValue TenantId,
        GuidValue EntryId,
        GuidValue ClientId,
        GuidValue SlotId,
        DateTimeOffset OccurredAtUtc);

    private sealed record GuidValue(Guid Value);
}
