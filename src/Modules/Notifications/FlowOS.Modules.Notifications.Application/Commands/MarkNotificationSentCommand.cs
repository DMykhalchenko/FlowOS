// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Commands;

public sealed record MarkNotificationSentCommand(
    NotificationId Id,
    TenantId? TenantId,
    string AttemptKey,
    string ProviderMessageId,
    DateTimeOffset DeliveredAtUtc);

public sealed class MarkNotificationSentHandler
{
    private readonly INotificationRepository _repository;

    public MarkNotificationSentHandler(INotificationRepository repository) => _repository = repository;

    public async Task<bool> HandleAsync(MarkNotificationSentCommand command, CancellationToken cancellationToken)
    {
        var notification = await _repository.FindAsync(command.Id, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Notification.NotFound);

        var changed = notification.MarkSent(command.AttemptKey, command.ProviderMessageId, command.DeliveredAtUtc);
        if (changed)
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return changed;
    }
}
