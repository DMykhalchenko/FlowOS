// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;

namespace FlowOS.Modules.DeveloperPlatform.Application.Accounts;

public interface IDeveloperAccountRepository
{
    Task<DeveloperAccount?> FindAsync(DeveloperAccountId id, CancellationToken cancellationToken);
    Task<DeveloperAccount?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    /// <summary>Every developer, the unverified first, newest registration first.</summary>
    Task<IReadOnlyList<DeveloperAccount>> ListAsync(CancellationToken cancellationToken);
    void Add(DeveloperAccount account);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
