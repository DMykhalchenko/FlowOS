// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Audit;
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

        _db.TrialPolicyChangeAudits.Add(TrialPolicyChangeAudit.From(entry));
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
