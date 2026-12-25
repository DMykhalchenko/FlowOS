// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;

namespace FlowOS.Modules.DeveloperPlatform.Domain.Events;

public sealed record AppSubmissionApproved(AppRegistrationId AppId, PlatformActorId ActorId, int Version, PlatformActorId OperatorId, string Reason, DateTimeOffset OccurredAt);
