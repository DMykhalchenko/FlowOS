using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Commands;

public sealed record RequestNotificationCommand(
    TenantId TenantId,
    NotificationChannel Channel,
    string TemplateKey,
    string RecipientRef,
    string CorrelationKey,
    bool ChannelConfigured,
    bool DuplicateRequest);

public sealed class RequestNotificationHandler
{
    private readonly INotificationRepository _repository;

    public RequestNotificationHandler(INotificationRepository repository) => _repository = repository;

    public async Task<NotificationDto> HandleAsync(RequestNotificationCommand command, CancellationToken cancellationToken)
    {
        // Telegram delivery resolves RecipientRef via a "client:<guid>" lookup — reject an unroutable
        // ref immediately rather than letting it silently fail in the background dispatcher after retries.
        if (command.Channel == NotificationChannel.Telegram && !IsValidClientRef(command.RecipientRef))
            throw new InvalidOperationException(DomainErrorCodes.Notification.InvalidRecipientRef);

        var notification = NotificationRequest.Create(
            command.TenantId,
            command.Channel,
            command.TemplateKey,
            command.RecipientRef,
            command.CorrelationKey,
            command.ChannelConfigured,
            command.DuplicateRequest);

        await _repository.AddAsync(notification, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return NotificationDto.From(notification);
    }

    private static bool IsValidClientRef(string recipientRef)
    {
        var parts = recipientRef.Split(':', 2);
        return parts.Length == 2 && parts[0] == "client" && Guid.TryParse(parts[1], out _);
    }
}
