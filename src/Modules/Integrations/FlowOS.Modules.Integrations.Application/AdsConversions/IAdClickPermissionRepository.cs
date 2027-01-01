// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Domain.AdsConversions;

namespace FlowOS.Modules.Integrations.Application.AdsConversions;

public interface IAdClickPermissionRepository
{
    // An expired row is returned too: the caller asks IsCurrent.
    Task<AdClickPermission?> FindAsync(AdsRecipient recipient, Guid visitorKey, CancellationToken cancellationToken);
    // What this browser has allowed and what is still in force, for the visitor to see and take back.
    Task<IReadOnlyList<AdClickPermission>> ListCurrentAsync(Guid visitorKey, DateTimeOffset now, CancellationToken cancellationToken);
    void Add(AdClickPermission permission);
    void Remove(AdClickPermission permission);
    // Every visitor's row of one recipient: nothing of them will be sent any more. Saved at once.
    Task DeleteAllForAsync(AdsRecipient recipient, CancellationToken cancellationToken);
    // Only the permission that was read: one the visitor has given anew since then stays. Saved at once.
    Task DeleteUsedAsync(AdClickPermission permission, CancellationToken cancellationToken);
    Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
