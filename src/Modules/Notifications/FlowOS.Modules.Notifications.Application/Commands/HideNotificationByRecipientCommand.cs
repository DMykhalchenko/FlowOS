// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Commands;

// «Сховати» for ONE notification (D15-W6, #8762 layer 11) — recipient-scoped like the per-item read: the id is filtered together with the recipient-ref set, so an id that is not
// the person's touches nothing.
public sealed record HideNotificationByRecipientCommand(
    NotificationId Id, IReadOnlyCollection<string> RecipientRefs, DateTimeOffset HiddenAtUtc);

public sealed class HideNotificationByRecipientHandler
{
    private readonly INotificationRepository _repository;

    public HideNotificationByRecipientHandler(INotificationRepository repository) => _repository = repository;

    // True when a notification the recipient owns was hidden by this call.
    public async Task<bool> HandleAsync(HideNotificationByRecipientCommand command, CancellationToken cancellationToken)
        => await _repository.HideByIdForRecipientRefsAsync(
            command.Id, command.RecipientRefs, command.HiddenAtUtc, cancellationToken).ConfigureAwait(false) > 0;
}
