// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Commands;

// #6257 — «Прочитано» for a SET of notifications: every one counted on a feed cell («Прочитати все»), or
// every one about a row the reader just opened. Recipient-scoped like its single-id sibling
// (MarkNotificationReadByRecipientCommand): ids that are not the recipient's touch nothing.
public sealed record MarkNotificationsReadByIdsForRecipientCommand(
    IReadOnlyCollection<NotificationId> Ids, IReadOnlyCollection<string> RecipientRefs, DateTimeOffset ReadAtUtc);

public sealed class MarkNotificationsReadByIdsForRecipientHandler
{
    private readonly INotificationReadStateRepository _repository;

    public MarkNotificationsReadByIdsForRecipientHandler(INotificationReadStateRepository repository) => _repository = repository;

    public Task<int> HandleAsync(MarkNotificationsReadByIdsForRecipientCommand command, CancellationToken cancellationToken)
        => command.Ids.Count == 0
            ? Task.FromResult(0)
            : _repository.MarkReadByIdsForRecipientRefsAsync(command.Ids, command.RecipientRefs, command.ReadAtUtc, cancellationToken);
}
