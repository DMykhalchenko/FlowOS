// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;

namespace FlowOS.Modules.DeveloperPlatform.Domain.Events;

// The reason stays on the version row (AppVersion.RejectionReason).
public sealed record AppSubmissionRejected(AppRegistrationId AppId, PlatformActorId ActorId, int Version, PlatformActorId OperatorId, string Reason, DateTimeOffset OccurredAt);
