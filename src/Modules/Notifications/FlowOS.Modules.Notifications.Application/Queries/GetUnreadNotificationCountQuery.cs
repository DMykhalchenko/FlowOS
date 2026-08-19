// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Notifications.Application.Queries;

public sealed record GetUnreadNotificationCountQuery(TenantId TenantId);

public sealed class GetUnreadNotificationCountQueryHandler
{
    private readonly INotificationRepository _repository;

    public GetUnreadNotificationCountQueryHandler(INotificationRepository repository) => _repository = repository;

    public Task<int> HandleAsync(GetUnreadNotificationCountQuery query, CancellationToken cancellationToken)
        => _repository.GetUnreadCountAsync(query.TenantId, cancellationToken);
}
