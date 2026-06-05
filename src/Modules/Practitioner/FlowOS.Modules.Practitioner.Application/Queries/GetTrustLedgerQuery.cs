using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public sealed record GetTrustLedgerQuery(PlatformActorId ActorId);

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

        return TrustLedgerSummaryDto.From(ledger, ledger.EntryCount);
    }
}
