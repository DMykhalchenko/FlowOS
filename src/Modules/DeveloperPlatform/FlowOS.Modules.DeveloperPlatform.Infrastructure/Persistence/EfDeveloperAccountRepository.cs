// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Application.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.DeveloperPlatform.Infrastructure.Persistence;

internal sealed class EfDeveloperAccountRepository(DeveloperPlatformDbContext db) : IDeveloperAccountRepository
{
    public Task<DeveloperAccount?> FindAsync(DeveloperAccountId id, CancellationToken cancellationToken) =>
        db.DeveloperAccounts.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public Task<DeveloperAccount?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
        db.DeveloperAccounts.FirstOrDefaultAsync(a => a.ActorId == actorId, cancellationToken);

    public async Task<IReadOnlyList<DeveloperAccount>> ListAsync(CancellationToken cancellationToken) =>
        await db.DeveloperAccounts.AsNoTracking()
            .OrderBy(a => a.VerifiedAt != null)
            .ThenByDescending(a => a.RegisteredAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public void Add(DeveloperAccount account) => db.DeveloperAccounts.Add(account);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
