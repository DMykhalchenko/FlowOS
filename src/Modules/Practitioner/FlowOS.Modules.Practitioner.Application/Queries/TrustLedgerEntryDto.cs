// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Domain.TrustLedger;

namespace FlowOS.Modules.Practitioner.Application.Queries;

// §7 — owner-only view of raw ledger entries; never returned on public endpoints.
public sealed record TrustLedgerEntryDto(
    Guid Id,
    string ActType,
    decimal EffectiveDelta,
    DateTimeOffset OccurredAt)
{
    public static TrustLedgerEntryDto From(TrustLedgerEntry entry) =>
        new(entry.Id.Value, entry.ActType.ToString(), entry.EffectiveDelta, entry.OccurredAt);
}
