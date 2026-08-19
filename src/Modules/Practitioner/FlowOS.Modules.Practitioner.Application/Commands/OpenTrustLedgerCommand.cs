// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;

namespace FlowOS.Modules.Practitioner.Application.Commands;

public sealed record OpenTrustLedgerCommand(PlatformActorId ActorId);

public sealed class OpenTrustLedgerHandler
{
    private readonly ITrustLedgerRepository _repository;

    public OpenTrustLedgerHandler(ITrustLedgerRepository repository)
        => _repository = repository;

    public async Task<TrustLedgerSummaryDto> HandleAsync(
        OpenTrustLedgerCommand command,
        CancellationToken cancellationToken)
    {
        var existing = await _repository.FindByActorAsync(command.ActorId, cancellationToken)
            .ConfigureAwait(false);

        if (existing is not null)
            throw new InvalidOperationException("trust.ledger_already_exists");

        var ledger = TrustLedger.Open(command.ActorId);

        await _repository.AddAsync(ledger, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TrustLedgerSummaryDto.From(ledger, ledger.EntryCount);
    }
}
