// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public sealed record GetTrustLedgerEntriesQuery(PlatformActorId ActorId);

public sealed class GetTrustLedgerEntriesHandler
{
    private readonly ITrustLedgerRepository _repository;

    public GetTrustLedgerEntriesHandler(ITrustLedgerRepository repository)
        => _repository = repository;

    public async Task<IReadOnlyList<TrustLedgerEntryDto>> HandleAsync(
        GetTrustLedgerEntriesQuery query,
        CancellationToken cancellationToken)
    {
        var ledger = await _repository.FindByActorAsync(query.ActorId, cancellationToken)
            .ConfigureAwait(false);

        if (ledger is null)
            return [];

        return ledger.Entries
            .OrderByDescending(e => e.OccurredAt)
            .Select(TrustLedgerEntryDto.From)
            .ToList();
    }
}
