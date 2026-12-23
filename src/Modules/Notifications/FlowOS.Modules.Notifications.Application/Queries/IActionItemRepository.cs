// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.ActionItems;

namespace FlowOS.Modules.Notifications.Application.Queries;

public interface IActionItemRepository
{
    // False when an item for the same (tenant, recipient, type, subject) already exists: the event was
    // redelivered, or a concurrent delivery committed first. The caller treats that as success.
    Task<bool> TryAddAsync(ActionItem item, CancellationToken cancellationToken);

    // The key is the whole uniqueness key, with a NULL tenant for a person with no studio.
    Task<ActionItem?> FindAsync(
        TenantId? tenantId, string recipientRef, ActionItemType type, ActionItemSubjectKind subjectKind, Guid subjectId,
        CancellationToken cancellationToken);

    // The open items of these recipients that are visible at `now`, in the order the list shows them: by deadline
    // (an item with none last), then by the start of the class (none last), then by creation. No special case for
    // any type — the rule is general, a payment reminder obeys it too.
    Task<IReadOnlyList<ActionItem>> GetOpenVisibleAsync(
        IReadOnlyCollection<string> recipientRefs, DateTimeOffset now, CancellationToken cancellationToken);

    // The closed items, newest closing first — the informational rows of the inbox.
    Task<IReadOnlyList<ActionItem>> GetClosedAsync(
        IReadOnlyCollection<string> recipientRefs, int take, CancellationToken cancellationToken);

    // Every OPEN item of this type about this subject, whoever it is addressed to: one resolution event closes
    // the item of each recipient. With a recipient, only that one's — for a subject several people can hold at once (a
    // freed seat offered to more than one client). Tracked, so the caller closes them and saves.
    Task<IReadOnlyList<ActionItem>> GetOpenBySubjectAsync(
        ActionItemType type, ActionItemSubjectKind subjectKind, Guid subjectId, string? recipientRef, CancellationToken cancellationToken);

    // The subject ids of every OPEN item of this type and subject kind, whoever it is addressed to — ids only, untracked: the caller decides which of
    // them to close and closes each through ResolveActionItemsHandler. A clock-driven sweep cannot ask the subject's own module "which of you are over".
    Task<IReadOnlyList<Guid>> GetOpenSubjectIdsAsync(
        ActionItemType type, ActionItemSubjectKind subjectKind, CancellationToken cancellationToken);

    // Every item of these types that is addressed to a space, of every tenant, open or closed, visible yet or not. Tracked: the caller decides which of them to remove.
    Task<IReadOnlyList<ActionItem>> GetForSpacesAsync(IReadOnlyCollection<ActionItemType> types, CancellationToken cancellationToken);

    // Open items whose deadline has passed, oldest deadline first. Tracked.
    // Open items of these types whose deadline falls in (from, to], oldest deadline first (#10483).
    Task<IReadOnlyList<ActionItem>> GetOpenWithDeadlineBetweenAsync(
        IReadOnlyCollection<ActionItemType> types, DateTimeOffset from, DateTimeOffset to, int take, CancellationToken cancellationToken);

    Task<IReadOnlyList<ActionItem>> GetDueForExpiryAsync(DateTimeOffset now, int take, CancellationToken cancellationToken);

    // Every item addressed to this recipient, in every tenant and in none, whatever its status. Tracked: the account merge moves or
    // removes them and saves.
    Task<IReadOnlyList<ActionItem>> GetByRecipientAcrossTenantsAsync(string recipientRef, CancellationToken cancellationToken);

    Task RemoveAsync(ActionItem item, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
