// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Notifications.Application.Queries;

// The read behind the «Сповіщення» feed cell (#2514, epic #2473): every notification requested in
// [From, To], ANY status, newest first. Status must not be filtered here — it is what places a row on the
// cell's axis (requested above «зараз», sent/failed below), so filtering would throw away the fact the
// cell is built on. Replaces GetPendingNotificationsQuery as the UI read: that one is unbounded (no page
// args at all), which is right for the delivery sweep and wrong for a screen.
public sealed record GetTenantNotificationsInWindowQuery(TenantId TenantId, DateTimeOffset From, DateTimeOffset To);

public sealed class GetTenantNotificationsInWindowQueryHandler
{
    private readonly INotificationRepository _repository;

    public GetTenantNotificationsInWindowQueryHandler(INotificationRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<NotificationDto>> HandleAsync(
        GetTenantNotificationsInWindowQuery query, CancellationToken cancellationToken)
    {
        var notifications = await _repository
            .GetInWindowAsync(query.TenantId, query.From, query.To, cancellationToken)
            .ConfigureAwait(false);

        return notifications.Select(NotificationDto.From).ToList();
    }
}
