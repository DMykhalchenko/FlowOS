using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Notifications.Application.Queries;

public sealed record GetUnreadNotificationCountByRecipientQuery(TenantId TenantId, IReadOnlyCollection<string> RecipientRefs);

public sealed class GetUnreadNotificationCountByRecipientQueryHandler
{
    private readonly INotificationRepository _repository;

    public GetUnreadNotificationCountByRecipientQueryHandler(INotificationRepository repository) => _repository = repository;

    public Task<int> HandleAsync(GetUnreadNotificationCountByRecipientQuery query, CancellationToken cancellationToken)
        => _repository.GetUnreadCountByRecipientRefsAsync(query.TenantId, query.RecipientRefs, cancellationToken);
}
