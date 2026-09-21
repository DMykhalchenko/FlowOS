// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Audit;

namespace FlowOS.Modules.Platform.Application.Audit;

public interface IOperatorAuditRepository
{
    /// <summary>Stages <paramref name="entry"/> in the current unit of work WITHOUT saving — the caller's
    /// own <c>SaveChangesAsync</c> commits it in the same transaction as the change it records.</summary>
    void Add(OperatorAuditEntry entry);

    Task SaveChangesAsync(CancellationToken cancellationToken);

    Task<bool> ExistsForSourceEventAsync(Guid sourceEventId, CancellationToken cancellationToken);

    /// <summary>Newest first. Returns at most <paramref name="take"/> rows.</summary>
    Task<IReadOnlyList<OperatorAuditEntry>> ListAsync(
        OperatorAuditFilter filter, int skip, int take, CancellationToken cancellationToken);

    /// <summary>The retention sweep's delete — the ONLY delete path of the trail (ADR-0022 §1).</summary>
    Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);
}
