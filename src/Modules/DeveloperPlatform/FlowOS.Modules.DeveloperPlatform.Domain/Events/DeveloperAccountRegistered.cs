// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;

namespace FlowOS.Modules.DeveloperPlatform.Domain.Events;

public sealed record DeveloperAccountRegistered(DeveloperAccountId AccountId, PlatformActorId ActorId, DateTimeOffset OccurredAt);
