// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Practitioner.Application.PlatformAdmin;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Practitioner.Infrastructure.PlatformAdmin;

public sealed class PlatformAdminPractitionerRepository : IPlatformAdminPractitionerRepository
{
    private readonly PractitionerDbContext _db;
    private readonly IInternalActorDirectory _internalActors;

    public PlatformAdminPractitionerRepository(PractitionerDbContext db, IInternalActorDirectory internalActors)
    {
        _db = db;
        _internalActors = internalActors;
    }

    public async Task<PractitionerPage> ListAsync(string? term, int skip, int take, CancellationToken cancellationToken)
    {
        // Slug is a value object mapped by a CONVERTER, so a predicate on it cannot be translated (the
        // sitemap's 500, #3658); the column itself projects fine and `.Value` is read afterwards. Filtering,
        // ordering and paging therefore run over three narrow columns in memory — the set of profiles is
        // small, and the page that leaves this method is capped at 50.
        var rows = await _db.PractitionerProfiles.AsNoTracking()
            .Select(p => new { p.Id, p.ActorId, p.DisplayName, p.Slug, p.Status, p.Disciplines })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var internalActors = (await _internalActors.GetInternalActorIdsAsync(cancellationToken).ConfigureAwait(false)).ToHashSet();

        // #11449 — an operator's list of a teacher's own disciplines reads by name: a discipline keeps no added-at to read instead.
        var all = rows
            .Select(r => new PractitionerListItem(r.Id.Value, r.ActorId.Value, r.DisplayName, r.Slug.Value, r.Status, internalActors.Contains(r.ActorId),
                r.Disciplines.Where(d => d.IsOwn).OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).Select(d => new OperatorOwnDiscipline(d.Name, d.Category)).ToList()))
            .ToList();

        var matches = term is null
            ? all
            : all.Where(i => i.DisplayName.Contains(term, StringComparison.CurrentCultureIgnoreCase)
                             || i.Slug.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();

        var page = matches
            .OrderBy(i => Rank(i.Status))
            .ThenBy(i => i.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(i => i.Id)
            .Skip(skip).Take(take)
            .ToList();

        return new PractitionerPage(page, matches.Count, all.GroupBy(i => i.Status).ToDictionary(g => g.Key, g => g.Count()));
    }

    // The order the directory groups in — suspended first because it means somebody decided something.
    private static int Rank(PractitionerStatus status) => status switch
    {
        PractitionerStatus.Suspended => 0,
        PractitionerStatus.Active => 1,
        PractitionerStatus.Draft => 2,
        _ => 3,
    };
}
