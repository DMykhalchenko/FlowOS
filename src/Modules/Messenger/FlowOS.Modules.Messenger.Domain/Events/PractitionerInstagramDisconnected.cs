// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Messenger.Domain.Events;

public sealed record PractitionerInstagramDisconnected(
    Guid ConnectionId,
    PlatformActorId ActorId,
    DateTimeOffset OccurredAtUtc);
