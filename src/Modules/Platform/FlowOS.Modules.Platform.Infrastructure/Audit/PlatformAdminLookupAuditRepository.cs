// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Audit;

internal sealed class PlatformAdminLookupAuditRepository : IPlatformAdminLookupAuditRepository
{
    private readonly PlatformDbContext _db;

    public PlatformAdminLookupAuditRepository(PlatformDbContext db) => _db = db;

    public async Task AddAsync(PlatformAdminLookupAudit audit, CancellationToken cancellationToken)
        => await _db.Set<PlatformAdminLookupAudit>().AddAsync(audit, cancellationToken).ConfigureAwait(false);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);

    public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
        => _db.Set<PlatformAdminLookupAudit>()
            .Where(a => a.OccurredAtUtc < cutoff)
            .ExecuteDeleteAsync(cancellationToken);
}
