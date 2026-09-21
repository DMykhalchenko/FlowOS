// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Audit;

/// <summary>
/// How long a lookup audit row is kept. 24 months, rolling — an owner ruling (2026-09-21, #5963; data-retention.md audit logs), not a
/// legal norm: a different requirement changes this one constant and nothing else.
/// </summary>
public static class PlatformAdminLookupRetention
{
    public static readonly TimeSpan Period = TimeSpan.FromDays(730);
}
