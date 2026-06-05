using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Practitioner.Domain.TrustLedger;

// Invariant §6 — immutable ledger: entries are append-only, never updated or deleted.
// sealed record enforces immutability at the type level.
public sealed record TrustLedgerEntry(
    TrustLedgerEntryId Id,
    TrustActType ActType,
    decimal BaseDelta,
    decimal Multiplier,
    IReadOnlyList<PlatformActorId> Participants,
    PlatformActorId Signaller,
    DateTimeOffset OccurredAt)
{
    // Invariant §5 — non-negative: effective delta is always >= 0.
    public decimal EffectiveDelta => Math.Max(0m, BaseDelta * Multiplier);
}
