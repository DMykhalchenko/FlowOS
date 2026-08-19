// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;

namespace FlowOS.Modules.Practitioner.Application.Queries;

// IncludeOwnerView (#4030) — set ONLY when ActorId came from the caller's own claims. It gates the
// unfloored SignedSum onto the response (DEC-079, invariant 7). It is not a convenience default because
// this handler is genuinely called across actors: TrustReflectionClient resolves the SUBJECT's ledger
// from the signalling student's circuit, and that path must not be able to read the subject's debt.
public sealed record GetTrustLedgerQuery(PlatformActorId ActorId, bool IncludeOwnerView = false);

public sealed class GetTrustLedgerHandler
{
    private readonly ITrustLedgerRepository _repository;

    public GetTrustLedgerHandler(ITrustLedgerRepository repository)
        => _repository = repository;

    public async Task<TrustLedgerSummaryDto?> HandleAsync(
        GetTrustLedgerQuery query,
        CancellationToken cancellationToken)
    {
        var ledger = await _repository.FindByActorAsync(query.ActorId, cancellationToken)
            .ConfigureAwait(false);

        if (ledger is null)
            return null;

        return query.IncludeOwnerView
            ? TrustLedgerSummaryDto.ForOwner(ledger, ledger.EntryCount)
            : TrustLedgerSummaryDto.From(ledger, ledger.EntryCount);
    }
}
