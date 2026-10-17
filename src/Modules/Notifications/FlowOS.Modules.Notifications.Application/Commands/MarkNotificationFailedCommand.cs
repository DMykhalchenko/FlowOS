// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Commands;

public sealed record MarkNotificationFailedCommand(
    NotificationId Id,
    TenantId? TenantId,
    string AttemptKey,
    string FailureCode,
    DateTimeOffset FailedAtUtc,
    bool WillRetry);

public sealed class MarkNotificationFailedHandler
{
    private readonly INotificationRepository _repository;

    public MarkNotificationFailedHandler(INotificationRepository repository) => _repository = repository;

    public async Task<bool> HandleAsync(MarkNotificationFailedCommand command, CancellationToken cancellationToken)
    {
        var notification = await _repository.FindAsync(command.Id, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Notification.NotFound);

        var changed = notification.MarkFailed(command.AttemptKey, command.FailureCode, command.FailedAtUtc, command.WillRetry);
        if (changed)
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return changed;
    }
}
