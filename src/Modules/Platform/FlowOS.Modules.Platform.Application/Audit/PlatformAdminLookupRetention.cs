// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Audit;

/// <summary>
/// How long a lookup audit row is kept. 12 months, rolling — an owner ruling (2026-09-21, #5879), not a
/// legal norm: a different requirement changes this one constant and nothing else.
/// </summary>
public static class PlatformAdminLookupRetention
{
    public static readonly TimeSpan Period = TimeSpan.FromDays(365);
}
