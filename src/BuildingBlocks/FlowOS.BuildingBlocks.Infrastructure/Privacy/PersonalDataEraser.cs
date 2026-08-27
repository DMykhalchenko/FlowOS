// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.BuildingBlocks.Infrastructure.Privacy;

/// <summary>Carries out the standing erasure instructions the interceptor recorded.</summary>
/// <remarks>
/// The projection is a second copy of personal data, so an aggregate scrubbing its own fields leaves
/// this one untouched (#4618). This is what closes that — late by design, never lost, because the
/// instruction was written in the erasing transaction itself.
/// </remarks>
public sealed class PersonalDataEraser
{
    private readonly OutboxDbContext _db;
    private readonly TimeProvider _clock;

    public PersonalDataEraser(OutboxDbContext db, TimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<int> EraseAsync(int batchSize, CancellationToken cancellationToken)
    {
        var pending = await _db.Set<PersonalDataErasure>()
            .Where(e => e.CompletedAtUtc == null)
            .OrderBy(e => e.RequestedAtUtc)
            .ThenBy(e => e.Id)
            .Take(batchSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (pending.Count == 0)
        {
            return 0;
        }

        var now = _clock.GetUtcNow();
        var removed = 0;

        foreach (var instruction in pending)
        {
            // Matched on the SUBJECT the event named, never on the resolved actor. A record projected
            // before the client was linked has no actor, and one projected after has one; matching on
            // the account would leave the first kind behind, which is precisely the data an erasure is
            // about.
            var count = await _db.PersonalDataRecords
                .Where(r => r.SubjectKind == instruction.SubjectKind
                         && r.SubjectId == instruction.SubjectId
                         && r.SubjectTenantId == instruction.SubjectTenantId)
                .ExecuteDeleteAsync(cancellationToken)
                .ConfigureAwait(false);

            instruction.Complete(count, now);
            removed += count;
        }

        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return removed;
    }
}
