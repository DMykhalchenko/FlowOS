// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Domain.Events;

// #7486 / DEC-277 item 5 — the host merged two clients of one space: RetiredClientId is now a tombstone that points at
// SurvivorClientId, and every row another module holds for the retired client has to move to the survivor. The
// consumers that do that are the next layers of the stack; this event is what they subscribe to. It carries ids only —
// no PII — and the retired actor, so a reader that finds its rows through the actor (INV-REL-004) can still do it.
public sealed record ClientsMerged(
    TenantId TenantId,
    ClientId SurvivorClientId,
    ClientId RetiredClientId,
    DateTimeOffset OccurredAtUtc,
    PlatformActorId? RetiredLinkedActorId) : IErasesPersonalData
{
    // The retired record is scrubbed like an erased one, so the personal-data projection's copy of it is removed in the
    // same transaction (#4618). The survivor's projection is untouched.
    public PersonalDataSubject ErasedSubject => PersonalDataSubject.Client(TenantId, RetiredClientId.Value);
}
