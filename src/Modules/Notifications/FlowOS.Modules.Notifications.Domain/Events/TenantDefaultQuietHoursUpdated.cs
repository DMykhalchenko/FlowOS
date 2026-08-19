// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Notifications.Domain.Events;

// A studio set its tenant-level DEFAULT quiet-hours window (#2896) — inherited by recipients who set no
// personal quiet hours. Tenant-scoped by nature; carries the window parts, validated on the aggregate.
public sealed record TenantDefaultQuietHoursUpdated(
    TenantId TenantId,
    bool Enabled,
    TimeOnly Start,
    TimeOnly End,
    string TimeZoneId);
