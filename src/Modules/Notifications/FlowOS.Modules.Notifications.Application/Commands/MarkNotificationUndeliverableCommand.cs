// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Commands;

public sealed record MarkNotificationUndeliverableCommand(
    NotificationId Id,
    TenantId? TenantId,
    string AttemptKey,
    string ReasonCode,
    DateTimeOffset OccurredAtUtc);

public sealed class MarkNotificationUndeliverableHandler
{
    private readonly INotificationRepository _repository;

    public MarkNotificationUndeliverableHandler(INotificationRepository repository) => _repository = repository;

    public async Task<bool> HandleAsync(MarkNotificationUndeliverableCommand command, CancellationToken cancellationToken)
    {
        var notification = await _repository.FindAsync(command.Id, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Notification.NotFound);

        var changed = notification.MarkUndeliverable(command.AttemptKey, command.ReasonCode, command.OccurredAtUtc);
        if (changed)
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return changed;
    }
}
