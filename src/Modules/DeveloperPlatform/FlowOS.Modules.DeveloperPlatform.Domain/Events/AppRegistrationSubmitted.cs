// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;

namespace FlowOS.Modules.DeveloperPlatform.Domain.Events;

public sealed record AppRegistrationSubmitted(AppRegistrationId AppId, PlatformActorId ActorId, int Version, DateTimeOffset OccurredAt);
