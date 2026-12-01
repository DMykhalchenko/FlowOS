// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Events;

// D52-X7c: the one-time offer was not answered for thirty days and counts as declined. Carries no contact value: this event feeds the transactional outbox.
public sealed record StudentContactOfferExpired(
    PlatformActorId ActorId,
    StudentProfileId ProfileId,
    DateTimeOffset OccurredAt);
