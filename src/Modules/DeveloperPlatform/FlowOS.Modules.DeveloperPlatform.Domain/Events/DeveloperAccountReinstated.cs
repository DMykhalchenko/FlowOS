// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;

namespace FlowOS.Modules.DeveloperPlatform.Domain.Events;

public sealed record DeveloperAccountReinstated(DeveloperAccountId AccountId, PlatformActorId ActorId, PlatformActorId? OperatorId, string? Reason, DateTimeOffset OccurredAt);
