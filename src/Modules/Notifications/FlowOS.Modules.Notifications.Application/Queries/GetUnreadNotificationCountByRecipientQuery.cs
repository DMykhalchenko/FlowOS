// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Application.Queries;

// The bell's badge. Tenant-unscoped for the same reason as its sibling read — see
// GetNotificationsByRecipientQuery (#2673).
public sealed record GetUnreadNotificationCountByRecipientQuery(IReadOnlyCollection<string> RecipientRefs);

public sealed class GetUnreadNotificationCountByRecipientQueryHandler
{
    private readonly INotificationRepository _repository;

    public GetUnreadNotificationCountByRecipientQueryHandler(INotificationRepository repository) => _repository = repository;

    public Task<int> HandleAsync(GetUnreadNotificationCountByRecipientQuery query, CancellationToken cancellationToken)
        => _repository.GetUnreadCountByRecipientRefsAsync(query.RecipientRefs, cancellationToken);
}
