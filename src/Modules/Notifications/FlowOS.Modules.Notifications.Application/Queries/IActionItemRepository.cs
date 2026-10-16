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

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
