// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Attendance.Application.Queries;

/// <summary>
/// DEC-390 (#9161) — tells a person that the conductor or the studio owner changed their mark on a class that had already
/// been closed. Only the corrections of a sealed roster call it: marking people before the close is ordinary work and is
/// never announced (owner 2026-10-31, «при каждом добавлении/удалении не стоит слать, только для прошедших событий»).
/// Called after the correction is durable and best-effort, like <see cref="IClassClosedNotificationPort"/>: a failed letter
/// never undoes a correction.
/// </summary>
public interface IRosterCorrectionNotificationPort
{
    Task NotifyAsync(TenantId? tenantId, Guid occurrenceId, Guid actorId, RosterCorrectionKind kind, CancellationToken cancellationToken);
}

public enum RosterCorrectionKind
{
    Added = 0,
    Removed = 1,
}
