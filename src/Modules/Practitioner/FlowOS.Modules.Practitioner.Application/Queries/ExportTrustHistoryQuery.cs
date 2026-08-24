// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;

namespace FlowOS.Modules.Practitioner.Application.Queries;

// DEC-089 — self-service portable trust-history export. Self-only (invariant 3/7, DEC-035): the
// caller must be the actor themselves, same contract as GetTrustLedgerQuery/GetTrustByRoleQuery — this
// handler trusts the ActorId it is given, and the boundary is enforced by whoever resolves it from the
// caller's own claims before constructing this query (TrustReflectionClient's cross-actor path never
// constructs one). Platform signing is a separate, deferred task (DEC-089); this handler produces the
// unsigned payload only.
public sealed record ExportTrustHistoryQuery(PlatformActorId ActorId);

public sealed class ExportTrustHistoryHandler
{
    private readonly ITrustLedgerRepository _repository;

    public ExportTrustHistoryHandler(ITrustLedgerRepository repository)
        => _repository = repository;

    public async Task<TrustHistoryExportDto?> HandleAsync(
        ExportTrustHistoryQuery query,
        CancellationToken cancellationToken)
    {
        var ledger = await _repository.FindByActorAsync(query.ActorId, cancellationToken)
            .ConfigureAwait(false);

        if (ledger is null)
            return null;

        return new TrustHistoryExportDto(
            ActorRef: TrustSubjectRef.From(ledger.ActorId).Opaque,
            ExportedAt: DateTimeOffset.UtcNow,
            EntryCount: ledger.EntryCount,
            SignedSum: ledger.SignedSum,
            Balance: ledger.Balance,
            ByActType: Rollup(ledger.Entries, e => e.ActType.ToString()),
            ByWeightVersion: Rollup(ledger.Entries, e => e.WeightVersion.Value),
            ByDiscipline: Rollup(
                ledger.Entries.Where(e => e.DisciplineName is not null),
                e => e.DisciplineName!));
    }

    // Never raw entries — one row per distinct key, signed sum + count only (§7, DEC-089).
    private static IReadOnlyList<TrustHistoryRollup> Rollup(
        IEnumerable<TrustLedgerEntry> entries, Func<TrustLedgerEntry, string> key) =>
        entries
            .GroupBy(key)
            .Select(g => new TrustHistoryRollup(g.Key, g.Sum(e => e.EffectiveDelta), g.Count()))
            .OrderBy(r => r.Key, StringComparer.Ordinal)
            .ToList();
}
