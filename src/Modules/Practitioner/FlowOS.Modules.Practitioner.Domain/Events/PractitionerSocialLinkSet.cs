// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Domain.Events;

// #5514 — raised when a network's link is set or replaced. Clearing raises nothing, the same asymmetry
// Bio/Location already have on this aggregate: the fact worth publishing is "this practitioner now
// publishes an account there", and removal is the absence of it.
public sealed record PractitionerSocialLinkSet(
    PlatformActorId ActorId,
    PractitionerProfileId ProfileId,
    SocialNetwork Network,
    DateTimeOffset OccurredAt);
