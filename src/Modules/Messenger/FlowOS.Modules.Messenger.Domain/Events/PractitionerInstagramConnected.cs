// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Messenger.Domain.Events;

public sealed record PractitionerInstagramConnected(
    Guid ConnectionId,
    PlatformActorId ActorId,
    string Username,
    DateTimeOffset OccurredAtUtc);
