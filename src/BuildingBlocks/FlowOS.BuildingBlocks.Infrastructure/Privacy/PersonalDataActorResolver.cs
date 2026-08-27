// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Privacy;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.BuildingBlocks.Infrastructure.Privacy;

/// <summary>Attaches projected records to the account they belong to.</summary>
/// <remarks>
/// <para>The interceptor writes a record naming the CLIENT it concerns, because resolving the account
/// needs a query and a query inside <c>SaveChanges</c> runs on a context that is mid-save (#4618). This
/// is the pass that finishes the job, out of band, where a query is ordinary.</para>
///
/// <para>Everything worth asserting is here rather than in the worker that ticks it, on the reasoning
/// <c>OutboxDrainer</c> states next door: a worker whose behaviour can only be observed by waiting for
/// its timer is a worker nobody actually checks.</para>
/// </remarks>
public sealed class PersonalDataActorResolver
{
    private readonly OutboxDbContext _db;
    private readonly IPersonalDataSubjectResolver _subjects;
    private readonly TimeProvider _clock;

    public PersonalDataActorResolver(OutboxDbContext db, IPersonalDataSubjectResolver subjects, TimeProvider clock)
    {
        _db = db;
        _subjects = subjects;
        _clock = clock;
    }

    public async Task<int> ResolveAsync(int batchSize, CancellationToken cancellationToken)
    {
        // Least-recently-attempted first, nulls before everything. Ordering by id instead would let the
        // oldest never-resolvable rows — a client who simply never signed up — hold the front of every
        // batch forever, so nothing written afterwards would ever be looked at. That failure is silent:
        // the pass keeps running, reports no error, and quietly stops catching up.
        var pending = await _db.PersonalDataRecords
            .Where(r => r.ActorId == null
                     && r.SubjectKind == PersonalDataSubjectKind.Client
                     && r.SubjectTenantId != null)
            .OrderBy(r => r.ActorResolutionAttemptedAtUtc == null ? 0 : 1)
            .ThenBy(r => r.ActorResolutionAttemptedAtUtc)
            .ThenBy(r => r.Id)
            .Take(batchSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (pending.Count == 0)
        {
            return 0;
        }

        var now = _clock.GetUtcNow();
        var resolved = 0;

        // One question per client, however many records that client left behind — a person with two
        // hundred bookings is still one lookup.
        foreach (var group in pending.GroupBy(r => (Tenant: r.SubjectTenantId!.Value, r.SubjectId)))
        {
            var actorId = await _subjects
                .ResolveClientAsync(group.Key.Tenant, group.Key.SubjectId, cancellationToken)
                .ConfigureAwait(false);

            foreach (var record in group)
            {
                // Stamped whether or not an account was found, which is the whole point of the stamp.
                record.RecordResolutionAttempt(now);

                if (actorId is not null)
                {
                    record.ResolveActor(actorId.Value);
                    resolved++;
                }
            }
        }

        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return resolved;
    }
}
