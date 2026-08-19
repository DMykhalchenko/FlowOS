// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;

namespace FlowOS.Modules.Practitioner.Domain.Events;

// Replaces ActRecorded (D3). Raised only as a consequence of a participant-initiated append
// (invariant 3 — the system is not an actor). Carries the ledger owner's actor, the entry's
// TrustDelta, and the WeightConfigVersion it was priced under — never another party's
// TrustSubjectRef (privacy, invariant 7).
public sealed record ActEntryAppended(
    TrustLedgerId LedgerId,
    TrustLedgerEntryId EntryId,
    PlatformActorId Actor,
    TrustDelta EffectiveDelta,
    WeightConfigVersion WeightVersion,
    DateTimeOffset OccurredAt);
