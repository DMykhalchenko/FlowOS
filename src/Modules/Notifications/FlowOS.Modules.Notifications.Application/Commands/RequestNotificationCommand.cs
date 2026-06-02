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
}
