// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Notifications.Application.Queries;

public sealed record GetPendingNotificationsQuery(TenantId TenantId);

public sealed class GetPendingNotificationsQueryHandler
{
    private readonly INotificationRepository _repository;

    public GetPendingNotificationsQueryHandler(INotificationRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<NotificationDto>> HandleAsync(
        GetPendingNotificationsQuery query, CancellationToken cancellationToken)
    {
        var notifications = await _repository.GetPendingAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        return notifications.Select(NotificationDto.From).ToList();
    }
}
