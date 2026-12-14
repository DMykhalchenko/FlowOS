// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;

namespace FlowOS.Modules.DeveloperPlatform.Domain.Events;

public sealed record AppMisconductRevocationDecided(AppMisconductOutcomeId OutcomeId, AppRegistrationId AppId, DateTimeOffset OccurredAt);
