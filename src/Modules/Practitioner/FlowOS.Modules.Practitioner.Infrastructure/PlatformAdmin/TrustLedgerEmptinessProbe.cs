// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Practitioner.Infrastructure.PlatformAdmin;

/// <summary>
/// #6078. Keyed by the aggregate's own <c>ActorId</c> — the ledger owner, not the per-entry
/// <c>TrustSubjectRef</c> signaller/subjects (Practitioner's own wrapper, invisible to the registry
/// coverage scan's member-type filter, same as Attendance's — not this probe's concern). Every actor who
/// has ever appended an act entry has a ledger row (<c>TrustLedger.Open</c> is called once, before the
/// first entry), so any row at all is real trust-ledger data for this person.
/// </summary>
public sealed class TrustLedgerEmptinessProbe : IEmptinessProbe
{
    private readonly PractitionerDbContext _db;

    public TrustLedgerEmptinessProbe(PractitionerDbContext db) => _db = db;

    public string SourceName => "Practitioner.TrustLedger";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.TrustLedgers
            .AnyAsync(l => l.ActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
