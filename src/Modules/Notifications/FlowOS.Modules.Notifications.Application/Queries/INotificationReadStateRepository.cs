// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Queries;

// #6257 — the read-state reads and writes a reader-side projection needs (the feed's cell counters), kept
// apart from INotificationRepository so the delivery-side fakes that implement that interface are not asked
// for methods they never use. Recipient-scoped exactly like the bell's own reads (#2673): the refs ARE the
// scope, and an id that is not the recipient's touches nothing.
public interface INotificationReadStateRepository
{
    // Only the given templates: the caller names the ones it can place, so a person who never clears the
    // bell does not drag every channel's row of every other kind through each read.
    Task<IReadOnlyList<UnreadNotificationRef>> GetUnreadByRecipientRefsAsync(
        IReadOnlyCollection<string> recipientRefs, IReadOnlyCollection<string> templateKeys, CancellationToken cancellationToken);

    // Returns the rows touched — a notification already read, or not the recipient's, is not counted.
    Task<int> MarkReadByIdsForRecipientRefsAsync(
        IReadOnlyCollection<NotificationId> ids, IReadOnlyCollection<string> recipientRefs,
        DateTimeOffset readAtUtc, CancellationToken cancellationToken);
}
