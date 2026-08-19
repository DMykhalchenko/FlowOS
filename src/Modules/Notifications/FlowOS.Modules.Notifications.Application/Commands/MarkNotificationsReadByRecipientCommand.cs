// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Queries;

namespace FlowOS.Modules.Notifications.Application.Commands;

// «Прочитано все». Tenant-unscoped for the same reason as the reads it acknowledges — see
// GetNotificationsByRecipientQuery (#2673). It marks read exactly what the page listed: a person cannot
// dismiss a notification that was never theirs, because the refs are theirs.
public sealed record MarkNotificationsReadByRecipientCommand(
    IReadOnlyCollection<string> RecipientRefs, DateTimeOffset ReadAtUtc);

public sealed class MarkNotificationsReadByRecipientHandler
{
    private readonly INotificationRepository _repository;

    public MarkNotificationsReadByRecipientHandler(INotificationRepository repository) => _repository = repository;

    public Task HandleAsync(MarkNotificationsReadByRecipientCommand command, CancellationToken cancellationToken)
        => _repository.MarkReadByRecipientRefsAsync(
            command.RecipientRefs, command.ReadAtUtc, cancellationToken);
}
