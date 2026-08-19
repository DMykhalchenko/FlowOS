// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public interface ITrustLedgerRepository
{
    Task<TrustLedger?> FindAsync(TrustLedgerId id, CancellationToken cancellationToken);
    Task<TrustLedger?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task AddAsync(TrustLedger ledger, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
