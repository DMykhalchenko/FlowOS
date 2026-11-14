// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Integrations.Domain.Zoom;

// Never carry a token or a join link: both are credentials of a kind.
public sealed record ZoomConnected(PlatformActorId ActorId, ZoomConnectionId ConnectionId, ZoomPlan Plan, DateTimeOffset OccurredAt);

public sealed record ZoomDisconnected(PlatformActorId ActorId, ZoomConnectionId ConnectionId, DateTimeOffset OccurredAt);

public sealed record ZoomConnectionRevoked(PlatformActorId ActorId, ZoomConnectionId ConnectionId, DateTimeOffset OccurredAt);
