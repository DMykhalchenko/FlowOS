// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Trust;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;

namespace FlowOS.Modules.Practitioner.Application.Commands;

// Replaces RecordActCommand (D3). The caller supplies no delta/multiplier; the handler resolves
// base_delta from governed config by actType and forces neutral M = 1.0.
//
// No production endpoint maps this command in M6 — the trust ledger only *receives* acts; M7 emits
// them (blueprint §1). The handler is reachable from tests until that wiring lands.
public sealed record AppendActEntryCommand(
    PlatformActorId Actor,
    TrustActType ActType,
    TrustSubjectRef Signaller,
    IReadOnlyList<TrustSubjectRef> Subjects,
    WeightConfigVersion WeightVersion,
    // DEC-050 (the tag; its glow half is DEC-077's) — optional per-discipline tag (name only); null for non-discipline acts.
    string? DisciplineName = null,
    // DEC-041 — optional role/edge-kind of the originating act; null until M7 emits role-tagged acts.
    ActRole? Role = null,
    TrustEdgeKind? EdgeKind = null);

public sealed class AppendActEntryHandler
{
    // DEC-053 — these three stay in TrustActType (additive-only, ordinal-persisted) but are inert
    // until M7 emits them as recorded facts (DEC-044/DEC-023). Rejected here explicitly, independent
    // of weights.neutral-v1.json, so a future config edit that prices one of them cannot silently
    // activate it in the M6 neutral phase (variant A was rejected for exactly that failure mode).
    private static readonly IReadOnlySet<TrustActType> NeutralPhaseInertActTypes = new HashSet<TrustActType>
    {
        TrustActType.LateCancellation,
        TrustActType.NoShow,
        TrustActType.ModuleAbandonedWithoutNotice,
    };

    private readonly ITrustLedgerRepository _repository;
    private readonly ITrustWeightConfig _weights;

    public AppendActEntryHandler(ITrustLedgerRepository repository, ITrustWeightConfig weights)
    {
        _repository = repository;
        _weights = weights;
    }

    public async Task<TrustLedgerSummaryDto> HandleAsync(
        AppendActEntryCommand command,
        CancellationToken cancellationToken)
    {
        var ledger = await _repository.FindByActorAsync(command.Actor, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("trust.ledger_not_found");

        if (NeutralPhaseInertActTypes.Contains(command.ActType))
            throw new InvalidOperationException("trust.act_type_not_in_neutral_phase");

        // DEC-024/DEC-027 — base_delta comes from governed config, never the caller.
        if (!_weights.TryResolveBaseDelta(command.WeightVersion, command.ActType, out var baseDelta))
            throw new InvalidOperationException("trust.weight_not_configured_for_act");

        ledger.AppendActEntry(
            command.ActType,
            baseDelta,
            TrustMultiplier.Neutral(),
            command.Signaller,
            command.Subjects,
            command.WeightVersion,
            command.DisciplineName,
            command.Role,
            command.EdgeKind);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TrustLedgerSummaryDto.From(ledger, ledger.EntryCount);
    }
}
