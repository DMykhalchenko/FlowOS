// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Events;

// DEC-391 — carries the CHOICE for one channel, never the phone or e-mail itself: this event feeds the transactional
// outbox (ADR-0015), and a value that need not be there is a value that leaked further than the consent it recorded.
public sealed record StudentContactSharingSet(
    PlatformActorId ActorId,
    StudentProfileId ProfileId,
    TeacherContactDisclosureKind Channel,
    bool Shared,
    DateTimeOffset OccurredAt,
    // D52-X7b: true when the SPACES' flag of the channel changed, not the teachers'.
    bool ForSpaces = false);
