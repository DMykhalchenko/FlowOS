// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Commands;

// «Прочитано» for ONE notification — the per-item sibling of MarkNotificationsReadByRecipientCommand
// (#2864). Recipient-scoped for the same reason as the mark-all it complements (#2673): a person can only
// mark read a notification addressed to them, and the id is filtered together with the recipient-ref set
// so an id that is not theirs (or was already read) touches nothing.
public sealed record MarkNotificationReadByRecipientCommand(
    NotificationId Id, IReadOnlyCollection<string> RecipientRefs, DateTimeOffset ReadAtUtc);

public sealed class MarkNotificationReadByRecipientHandler
{
    private readonly INotificationRepository _repository;

    public MarkNotificationReadByRecipientHandler(INotificationRepository repository) => _repository = repository;

    // True when a previously-unread notification the recipient owns was marked read.
    public async Task<bool> HandleAsync(MarkNotificationReadByRecipientCommand command, CancellationToken cancellationToken)
        => await _repository.MarkReadByIdForRecipientRefsAsync(
            command.Id, command.RecipientRefs, command.ReadAtUtc, cancellationToken).ConfigureAwait(false) > 0;
}
