// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Enums;

namespace FlowOS.Modules.Integrations.Domain.Events;

public sealed record SpaceAlarmSourceChanged(
    TenantId TenantId,
    SpaceAlarmSourceMode Mode,
    string Actor,
    DateTimeOffset OccurredAt);
