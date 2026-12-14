// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;

namespace FlowOS.Modules.DeveloperPlatform.Domain.Events;

public sealed record AppVisibilityChanged(AppRegistrationId AppId, PlatformActorId ActorId, AppVisibility Visibility, DateTimeOffset OccurredAt);
