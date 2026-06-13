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
    WeightConfigVersion WeightVersion)
{
    // Invariant §5 — non-negative: effective delta is always >= 0.
    public decimal EffectiveDelta => Math.Max(0m, BaseDelta * Multiplier);
}
