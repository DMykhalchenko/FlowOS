// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.TrustLedger;

// Invariant §6 — immutable ledger: entries are append-only, never updated or deleted.
// sealed record enforces immutability at the type level. Subjects/Signaller are opaque
// TrustSubjectRef (DEC-022/DEC-029 A) — no person-joinable key is persisted on the entry.
public sealed record TrustLedgerEntry(
    TrustLedgerEntryId Id,
    TrustActType ActType,
    decimal BaseDelta,
    decimal Multiplier,
    IReadOnlyList<TrustSubjectRef> Subjects,
    TrustSubjectRef Signaller,
    DateTimeOffset OccurredAt,
    // DEC-027 forward-only weighting — the config version that priced this entry is frozen here,
    // so historical entries are provably never re-priced when multipliers later activate.
    WeightConfigVersion WeightVersion,
    // DEC-050 (the tag; its glow half is DEC-077's) — optional per-discipline tag (name only; the DisciplineElement cluster is resolved at
    // read time since the discipline→cluster mapping is still open). Drives the per-discipline "glow"
    // repetition channel. Null for non-discipline acts (e.g. Poruka, module acts). Forward-only
    // additive field — does not re-price or mutate existing entries (§6).
    string? DisciplineName = null,
    // DEC-041 / act-and-presence §6–7 — the role the subject held in the originating act and the
    // nature-matched edge kind. Non-PII, forward-only, nullable (null until M7 emits role-tagged
    // acts). The per-role projection groups by these; the single ledger is never split.
    ActRole? Role = null,
    TrustEdgeKind? EdgeKind = null)
{
    // A single entry's contribution may be negative (TrustDelta) — the §5 non-negative floor is
    // applied only when deltas are aggregated into a balance, never per entry (see TrustLedger.Balance).
    public decimal EffectiveDelta => BaseDelta * Multiplier;
}
