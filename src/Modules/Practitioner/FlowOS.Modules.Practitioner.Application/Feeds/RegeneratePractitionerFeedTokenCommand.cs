// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Practitioner.Application.Feeds;

public sealed record RegeneratePractitionerFeedTokenCommand(PlatformActorId ActorId, FeedKind Kind);
