// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;

namespace FlowOS.Modules.DeveloperPlatform.Domain.Events;

public sealed record AppMisconductClosedWithoutRevoke(
    AppMisconductOutcomeId OutcomeId, AppRegistrationId AppId, AppMisconductDecision Decision, PlatformActorId OperatorId, string Reason,
    DateTimeOffset OccurredAt);
