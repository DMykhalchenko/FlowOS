// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

internal sealed class EfTeacherSignupReader : ITeacherSignupReader
{
    private readonly PractitionerDbContext _db;
    private readonly IInternalActorDirectory _internalActors;

    public EfTeacherSignupReader(PractitionerDbContext db, IInternalActorDirectory internalActors)
    {
        _db = db;
        _internalActors = internalActors;
    }

    public async Task<IReadOnlyList<TeacherSignup>> ListSignedUpSinceAsync(DateTimeOffset sinceUtc, CancellationToken cancellationToken)
    {
        var internalActors = (await _internalActors.GetInternalActorIdsAsync(cancellationToken).ConfigureAwait(false)).ToList();

        // The aggregate, not columns: «page ready» is IsLinkable, the one predicate (#9974) — Slug is converter-mapped and Status is not restated here. A window of weeks of sign-ups is small.
        var profiles = await _db.PractitionerProfiles
            .Where(p => p.CreatedAtUtc >= sinceUtc && !internalActors.Contains(p.ActorId))
            .OrderBy(p => p.CreatedAtUtc)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. profiles.Select(p => new TeacherSignup(p.ActorId, p.CreatedAtUtc, p.IsLinkable))];
    }
}
