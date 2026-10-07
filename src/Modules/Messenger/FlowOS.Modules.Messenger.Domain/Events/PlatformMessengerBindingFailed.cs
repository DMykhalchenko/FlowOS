// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Domain.Entities;

namespace FlowOS.Modules.Messenger.Domain.Events;

public sealed record PlatformMessengerBindingFailed(
    Guid BindingId,
    PlatformActorId ActorId,
    MessengerSurface Surface,
    string FailureCode,
    DateTimeOffset OccurredAtUtc);
