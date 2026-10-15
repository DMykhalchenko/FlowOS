// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Audit;
using FlowOS.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Payments.Infrastructure.Persistence;

public sealed class TrialPolicyChangeAuditWriter : ITrialPolicyChangeAuditWriter
{
    private readonly PaymentsDbContext _db;

    public TrialPolicyChangeAuditWriter(PaymentsDbContext db) => _db = db;

    public async Task RecordAsync(TrialPolicyChangeAuditEntry entry, CancellationToken cancellationToken)
    {
        // At-least-once delivery: a replay of the same outbox message must not write a second row. The
        // check makes the common replay a no-op; the unique index on SourceOutboxMessageId is the
        // race-safe backstop.
        var alreadyRecorded = await _db.TrialPolicyChangeAudits
            .AnyAsync(a => a.SourceOutboxMessageId == entry.SourceOutboxMessageId, cancellationToken)
            .ConfigureAwait(false);
        if (alreadyRecorded)
            return;

        var row = TrialPolicyChangeAudit.From(entry);
        _db.TrialPolicyChangeAudits.Add(row);
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            // #7756 — the backstop the comment above names is the unique index; when it fires, a concurrent delivery
            // of this same message already recorded the row, which is the outcome this method exists to produce.
            // Detached so a shared context does not try to insert the loser again.
            _db.Entry(row).State = EntityState.Detached;
        }
    }
}
