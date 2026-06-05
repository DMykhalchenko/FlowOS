using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;

namespace FlowOS.Modules.Practitioner.Application.Commands;

public sealed record RecordActCommand(
    PlatformActorId ActorId,
    TrustActType ActType,
    decimal BaseDelta,
    decimal Multiplier,
    PlatformActorId Signaller,
    IReadOnlyList<PlatformActorId> Participants,
    TrustActWeights Weights);

public sealed class RecordActHandler
{
    private readonly ITrustLedgerRepository _repository;

    public RecordActHandler(ITrustLedgerRepository repository)
        => _repository = repository;

    public async Task<TrustLedgerSummaryDto> HandleAsync(
        RecordActCommand command,
        CancellationToken cancellationToken)
    {
        var ledger = await _repository.FindByActorAsync(command.ActorId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("trust.ledger_not_found");

        ledger.RecordAct(
            command.ActType,
            command.BaseDelta,
            command.Multiplier,
            command.Signaller,
            command.Participants,
            command.Weights);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TrustLedgerSummaryDto.From(ledger, ledger.EntryCount);
    }
}
