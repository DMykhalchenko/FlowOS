// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Events;

// DEC-153 piece 1 — carries the CHOICE only, never the disclosed phone/email value: this event feeds
// the transactional outbox (ADR-0015), and a value that need not be there is a value that leaked
// further than the consent it recorded.
public sealed record StudentTeacherContactDisclosureSet(
    PlatformActorId ActorId,
    StudentProfileId ProfileId,
    TeacherContactDisclosureKind Kind,
    DateTimeOffset OccurredAt);
