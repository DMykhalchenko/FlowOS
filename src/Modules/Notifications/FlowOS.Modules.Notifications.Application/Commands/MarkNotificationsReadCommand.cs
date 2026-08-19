// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;

namespace FlowOS.Modules.Notifications.Application.Commands;

public sealed record MarkNotificationsReadCommand(TenantId TenantId, DateTimeOffset ReadAtUtc);

public sealed class MarkNotificationsReadHandler
{
    private readonly INotificationRepository _repository;

    public MarkNotificationsReadHandler(INotificationRepository repository) => _repository = repository;

    public Task HandleAsync(MarkNotificationsReadCommand command, CancellationToken cancellationToken)
        => _repository.MarkAllReadAsync(command.TenantId, command.ReadAtUtc, cancellationToken);
}
