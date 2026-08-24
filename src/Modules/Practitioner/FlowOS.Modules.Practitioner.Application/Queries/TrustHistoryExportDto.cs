// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Application.Queries;

// DEC-089 — a self-service, non-stage portable rollup of the actor's own trust history. Never a raw
// entry dump: a raw entry carries a second, non-consenting actor's TrustSubjectRef (invariant 2,
// shared-act model), so only aggregated rollups are exposed here, same §7 boundary as
// TrustLedgerSummaryDto/RoleTrustBreakdown. Self-only — see ExportTrustHistoryQuery.
//
// ActorRef is the opaque TrustSubjectRef.Opaque value, not PlatformActorId, deliberately (DEC-089 Open
// Q1): the export format must not hard-assume TrustSubjectRef.Opaque == PlatformActorId.Value stays
// permanently true, so a future derived-pseudonym identity scheme changes how the Guid is computed
// without changing this shape.
public sealed record TrustHistoryExportDto(
    Guid ActorRef,
    DateTimeOffset ExportedAt,
    int EntryCount,
    decimal SignedSum,
    decimal Balance,
    IReadOnlyList<TrustHistoryRollup> ByActType,
    IReadOnlyList<TrustHistoryRollup> ByWeightVersion,
    IReadOnlyList<TrustHistoryRollup> ByDiscipline);

// One aggregated group — never a raw entry. Key is the group's stringified dimension value
// (TrustActType name, WeightConfigVersion value, or DisciplineName).
public sealed record TrustHistoryRollup(string Key, decimal Trust, int ActCount);
