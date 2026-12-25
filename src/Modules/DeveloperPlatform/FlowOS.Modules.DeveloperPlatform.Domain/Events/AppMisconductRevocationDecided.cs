// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;

namespace FlowOS.Modules.DeveloperPlatform.Domain.Events;

public sealed record AppMisconductRevocationDecided(
    AppMisconductOutcomeId OutcomeId, AppRegistrationId AppId, PlatformActorId OperatorId, string Reason, DateTimeOffset OccurredAt);
