// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

internal sealed class EfTrustLedgerRepository : ITrustLedgerRepository
{
    private readonly PractitionerDbContext _db;

    public EfTrustLedgerRepository(PractitionerDbContext db) => _db = db;

    public Task<TrustLedger?> FindAsync(TrustLedgerId id, CancellationToken cancellationToken)
        => _db.TrustLedgers
            .Include("_entries")
            .FirstOrDefaultAsync(l => l.Id == id, cancellationToken);

    public Task<TrustLedger?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => _db.TrustLedgers
            .Include("_entries")
            .FirstOrDefaultAsync(l => l.ActorId == actorId, cancellationToken);

    public Task AddAsync(TrustLedger ledger, CancellationToken cancellationToken)
    {
        _db.TrustLedgers.Add(ledger);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
