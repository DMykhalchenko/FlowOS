// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Events;

// DEC-422 item 7 (D52-V4). Carries the CHOICE, never a phone or an e-mail: this event feeds the transactional outbox.
public sealed record StudentContactOfferOpened(
    PlatformActorId ActorId,
    StudentProfileId ProfileId,
    bool OpensPhone,
    bool OpensEmail,
    DateTimeOffset OccurredAt);
