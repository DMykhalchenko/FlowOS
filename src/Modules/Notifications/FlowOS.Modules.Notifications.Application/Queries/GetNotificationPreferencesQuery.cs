// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Notifications.Application.Queries;

public sealed record GetNotificationPreferencesQuery(TenantId TenantId, string RecipientId);

public sealed class GetNotificationPreferencesQueryHandler
{
    private readonly INotificationPreferenceRepository _repository;

    public GetNotificationPreferencesQueryHandler(INotificationPreferenceRepository repository)
        => _repository = repository;

    public async Task<IReadOnlyList<NotificationPreferenceDto>> HandleAsync(
        GetNotificationPreferencesQuery query, CancellationToken cancellationToken)
    {
        var preferences = await _repository.GetByRecipientAsync(
            query.TenantId, query.RecipientId, cancellationToken).ConfigureAwait(false);

        return preferences.Select(NotificationPreferenceDto.From).ToList();
    }
}
