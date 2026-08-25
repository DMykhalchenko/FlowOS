// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Feeds;

namespace FlowOS.Modules.Practitioner.Domain.Events;

public sealed record PractitionerFeedTokenRotated(
    PlatformActorId ActorId,
    PractitionerFeedTokenId FeedTokenId,
    FeedKind Kind,
    DateTimeOffset OccurredAt);
