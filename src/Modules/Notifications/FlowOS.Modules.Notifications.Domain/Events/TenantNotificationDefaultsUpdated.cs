// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Notifications.Domain.Events;

// A studio set its tenant-level notification defaults (#2863, channel axis #2895). Carries the TenantId it
// governs — unlike the per-person preference events, this one is tenant-scoped by its very nature.
public sealed record TenantNotificationDefaultsUpdated(
    TenantId TenantId,
    bool OperationalEnabled,
    bool EmailEnabledByDefault,
    bool TelegramEnabledByDefault);
