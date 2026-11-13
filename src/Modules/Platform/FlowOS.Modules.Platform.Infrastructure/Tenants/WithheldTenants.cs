// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Tenants;

// DEC-401 / #10222 — one predicate, read three ways: "a user of this tenant is a marked review account".
internal sealed class WithheldTenants : IWithheldTenants
{
    private readonly PlatformDbContext _db;

    public WithheldTenants(PlatformDbContext db) => _db = db;

    public async Task<IReadOnlySet<TenantId>> WithheldAmongAsync(
        IReadOnlyCollection<TenantId> candidateIds, CancellationToken cancellationToken)
    {
        if (candidateIds.Count == 0)
            return new HashSet<TenantId>();

        // The marked review accounts are a handful, so their studios are read whole and intersected with the candidates
        // here. `ids.Contains(u.TenantId.Value)` over a nullable value-converted key does not translate on Npgsql
        // (measured against the real provider, #10222 layer 4) — the in-memory provider accepts it, which is why this
        // is read the plain way and proved on a real database as well.
        var withheld = await _db.Users
            .AsNoTracking()
            .Where(u => u.ReviewAccountExpiresAt != null && u.TenantId != null)
            .Select(u => u.TenantId)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var candidates = candidateIds.ToHashSet();
        return withheld.Where(id => id is { } t && candidates.Contains(t)).Select(id => id!.Value).ToHashSet();
    }

    public Task<bool> IsWithheldAsync(TenantId tenantId, CancellationToken cancellationToken) =>
        _db.Users.AsNoTracking().AnyAsync(u => u.ReviewAccountExpiresAt != null && u.TenantId == tenantId, cancellationToken);

    public Task<bool> IsReviewAccountOfAsync(TenantId tenantId, Guid actorId, CancellationToken cancellationToken) =>
        _db.Users.AsNoTracking().AnyAsync(
            u => u.Id == actorId && u.ReviewAccountExpiresAt != null && u.TenantId == tenantId, cancellationToken);
}
