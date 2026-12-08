// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence;

// #12147 layer 14 — the requests the public «Попит» counts: open, still alive, addressed to nobody, with a discipline and a «Коли».
public sealed class EfPublicDemandReader(RelationshipsDbContext db) : IPublicDemandReader
{
    public async Task<IReadOnlyList<OpenSeekRow>> GetOpenAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        var requests = await db.Set<SessionInterestRequest>()
            .AsNoTracking()
            .Where(r => r.Status == RequestStatus.Open && r.PractitionerId == null && r.ExpiresAtUtc > nowUtc
                        && r.Discipline != null && r.WhenDays != SeekDays.None)
            .OrderBy(r => r.RequestedAtUtc)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. requests.Select(r => new OpenSeekRow(
            r.StudentId.Value, r.Discipline!, r.Format, r.PlaceCitySlug, r.PlaceDistrictSlug, r.WhenDays, r.WhenParts, r.WhenTime, r.Level, r.RequestedAtUtc))];
    }

    public async Task<string?> GetLatestCityOfAsync(Guid student, CancellationToken cancellationToken)
    {
        var id = new PlatformActorId(student);
        return await db.Set<SessionInterestRequest>()
            .AsNoTracking()
            .Where(r => r.StudentId == id && r.PlaceCitySlug != null)
            .OrderByDescending(r => r.RequestedAtUtc)
            .Select(r => r.PlaceCitySlug)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
