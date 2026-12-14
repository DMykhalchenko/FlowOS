// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;

namespace FlowOS.Modules.DeveloperPlatform.Domain.Events;

public sealed record DeveloperAccountSuspended(
    DeveloperAccountId AccountId,
    PlatformActorId ActorId,
    DeveloperSuspensionKind Kind,
    PlatformActorId? OperatorId,
    DateTimeOffset OccurredAt);
