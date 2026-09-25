// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Application.Queries;

// #6257 — the unread notifications of the given templates addressed to the recipient, as refs. The feed
// places each one on a cell and counts them there; this module knows nothing about cells.
public sealed record GetUnreadNotificationRefsByRecipientQuery(
    IReadOnlyCollection<string> RecipientRefs, IReadOnlyCollection<string> TemplateKeys);

public sealed class GetUnreadNotificationRefsByRecipientQueryHandler
{
    private readonly INotificationReadStateRepository _repository;

    public GetUnreadNotificationRefsByRecipientQueryHandler(INotificationReadStateRepository repository) => _repository = repository;

    public Task<IReadOnlyList<UnreadNotificationRef>> HandleAsync(
        GetUnreadNotificationRefsByRecipientQuery query, CancellationToken cancellationToken)
        => _repository.GetUnreadByRecipientRefsAsync(query.RecipientRefs, query.TemplateKeys, cancellationToken);
}
