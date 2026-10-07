// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Domain.Entities;

namespace FlowOS.Modules.Messenger.Domain.Events;

public sealed record PlatformMessengerBindingActivated(
    Guid BindingId,
    PlatformActorId ActorId,
    MessengerSurface Surface,
    DateTimeOffset OccurredAtUtc);
