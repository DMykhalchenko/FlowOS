using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Notifications.Application.Queries;

// #1964 — the personal "my notifications" surface. RecipientRefs carries every ref scheme that
// identifies the current actor (e.g. "actor:<guid>" and a linked "client:<guid>"), not TenantId
// alone, so a student/teacher without tenant-admin context sees only their own notifications.
public sealed record GetNotificationsByRecipientQuery(TenantId TenantId, IReadOnlyCollection<string> RecipientRefs);

public sealed class GetNotificationsByRecipientQueryHandler
{
    private readonly INotificationRepository _repository;

    public GetNotificationsByRecipientQueryHandler(INotificationRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<NotificationDto>> HandleAsync(
        GetNotificationsByRecipientQuery query, CancellationToken cancellationToken)
    {
        var notifications = await _repository
            .GetByRecipientRefsAsync(query.TenantId, query.RecipientRefs, cancellationToken)
            .ConfigureAwait(false);
        return notifications.Select(NotificationDto.From).ToList();
    }
}
