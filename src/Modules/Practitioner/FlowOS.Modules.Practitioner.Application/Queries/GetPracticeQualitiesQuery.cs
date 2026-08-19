// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public sealed record GetPracticeQualitiesQuery(PlatformActorId ActorId);

// DEC-037 — saturation/glow are self-or-participant-only; never included in public API responses.
public sealed record PracticeQualitiesDto(IReadOnlyList<DisciplineQualityDto> Disciplines);

public sealed record DisciplineQualityDto(
    string DisciplineName,
    int SaturationStep,
    int GlowStep,
    bool HasPartialBalance);

public sealed class GetPracticeQualitiesHandler
{
    private readonly ITrustLedgerRepository _repository;

    public GetPracticeQualitiesHandler(ITrustLedgerRepository repository)
        => _repository = repository;

    public async Task<PracticeQualitiesDto?> HandleAsync(
        GetPracticeQualitiesQuery query, CancellationToken ct)
    {
        var ledger = await _repository.FindByActorAsync(query.ActorId, ct).ConfigureAwait(false);
        if (ledger is null)
            return null;

        var qualities = PracticeQualitiesDeriver.Derive(ledger.Entries);
        return new PracticeQualitiesDto(
            qualities
                .Select(q => new DisciplineQualityDto(q.DisciplineName, q.SaturationStep, q.GlowStep, q.HasPartialBalance))
                .ToList());
    }
}
