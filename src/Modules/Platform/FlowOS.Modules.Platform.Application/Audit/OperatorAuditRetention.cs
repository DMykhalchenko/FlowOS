// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Audit;

/// <summary>
/// How long an operator audit entry is kept: 24 months, rolling (ADR-0022 §4; data-retention.md "Audit logs").
/// An owner ruling, not a legal norm — a different requirement changes this one constant and nothing else.
/// </summary>
public static class OperatorAuditRetention
{
    public static readonly TimeSpan Period = TimeSpan.FromDays(730);
}
