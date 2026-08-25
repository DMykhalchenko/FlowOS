// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Practitioner.Application.Feeds;

public sealed record GetPractitionerFeedTokenForActorQuery(PlatformActorId ActorId, FeedKind Kind);

// SubscribeToken is only ever the CURRENT value — never any prior rotated-away token — and is null
// when no active row exists, so a caller cannot accidentally build a subscribe URL for a disabled feed.
public sealed record PractitionerFeedTokenStatusDto(bool IsActive, string? SubscribeToken, DateTimeOffset? IssuedAt, DateTimeOffset? RotatedAt);
