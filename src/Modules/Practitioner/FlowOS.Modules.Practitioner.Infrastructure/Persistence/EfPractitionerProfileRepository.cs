// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

internal sealed class EfPractitionerProfileRepository : IPractitionerProfileRepository
{
    private readonly PractitionerDbContext _db;
    private readonly IInternalActorDirectory _internalActors;

    public EfPractitionerProfileRepository(PractitionerDbContext db, IInternalActorDirectory internalActors)
    {
        _db = db;
        _internalActors = internalActors;
    }

    // #5423 — the platform's own accounts carry ordinary profiles, so every LIST read here has to exclude
    // them; a service account is not a practitioner anyone can book.
    //
    // The exclusion lives at the repository rather than in each handler because there are four list reads
    // and they do not share a caller — the directory, the sitemap, the feed's discipline rows and its
    // undeclared-teacher fallback each arrive by their own route. A rule enforced at four call sites is a
    // rule that holds until the fifth is written.
    //
    // The single-profile reads (FindAsync/FindByActorAsync/FindBySlugAsync) are deliberately NOT filtered:
    // they answer "who is this", asked by something that already holds the identifier — an operator
    // opening the moderation route, or the account itself. Blanking those would hide the account from the
    // very surfaces used to manage it.
    private async Task<IReadOnlyList<PlatformActorId>> InternalActorsAsync(CancellationToken cancellationToken)
        => [.. await _internalActors.GetInternalActorIdsAsync(cancellationToken).ConfigureAwait(false)];

    public Task<PractitionerProfile?> FindAsync(PractitionerProfileId id, CancellationToken cancellationToken)
        => _db.PractitionerProfiles.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public Task<PractitionerProfile?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => _db.PractitionerProfiles.FirstOrDefaultAsync(p => p.ActorId == actorId, cancellationToken);

    public Task<PractitionerProfile?> FindBySlugAsync(PractitionerSlug slug, CancellationToken cancellationToken)
        => _db.PractitionerProfiles.FirstOrDefaultAsync(p => p.Slug == slug, cancellationToken);

    // Disciplines is stored as JSONB, and EF Core cannot translate a predicate over a JSONB-owned
    // collection — exactly the limitation SearchAsync below already documents and works around. This
    // method did NOT, so it threw "The LINQ expression 'd => d.Name == @disciplineName' could not be
    // translated" on every call. It had one caller, an HTTP endpoint nothing in the UI reached, so the
    // query had never actually run against a database: the first surface to use it (#2519's Discover)
    // is what surfaced it. Same fix as SearchAsync — filter in memory, after the DB does what it can.
    public async Task<IReadOnlyList<PractitionerProfile>> GetByDisciplineAsync(
        string disciplineName, int skip, int take, CancellationToken cancellationToken)
    {
        var internalActors = await InternalActorsAsync(cancellationToken).ConfigureAwait(false);

        var profiles = await _db.PractitionerProfiles
            .Where(p => !internalActors.Contains(p.ActorId))
            .OrderBy(p => p.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. profiles
            .Where(p => p.Disciplines.Any(d => string.Equals(d.Name, disciplineName, StringComparison.OrdinalIgnoreCase)))
            .Skip(skip)
            .Take(take)];
    }

    // #3966 — unlike Slug/Disciplines above, ActorId has no JSONB or owned-type limitation to work
    // around: it is a plain scalar column (converter, not JSONB), so the provider translates
    // actorIds.Contains(p.ActorId) into SQL directly, same as ContentPageRepository's
    // candidateTenantIds.Contains(p.TenantId). Active-only, same rule ListPublicProfilesAsync and
    // SearchAsync already apply — this is the ONE caller (Discover's undeclared-teacher fallback) that
    // resolves a profile by actor id without the caller already knowing it is public, so the filter has
    // to live here rather than be trusted of every caller.
    public async Task<IReadOnlyList<PractitionerProfile>> GetByActorIdsAsync(
        IReadOnlyList<PlatformActorId> actorIds, CancellationToken cancellationToken)
    {
        if (actorIds.Count == 0) return [];

        var internalActors = await InternalActorsAsync(cancellationToken).ConfigureAwait(false);

        return await _db.PractitionerProfiles
            .Where(p => actorIds.Contains(p.ActorId)
                        && !internalActors.Contains(p.ActorId)
                        && p.Status == PractitionerStatus.Active)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<PublicPractitionerRef>> ListPublicProfilesAsync(CancellationToken cancellationToken)
    {
        // `Slug` is a value object mapped by a CONVERTER, so `p.Slug.Value` cannot be translated and the
        // provider throws — the defect that made /sitemap.xml answer 500 for as long as #3658 lasted.
        // The property itself IS the column and projects fine; `.Value` is read in memory afterwards.
        // `Status` has no converter, so that half of the predicate runs in SQL.
        var internalActors = await InternalActorsAsync(cancellationToken).ConfigureAwait(false);

        var rows = await _db.PractitionerProfiles
            .Where(p => p.Status == PractitionerStatus.Active && !internalActors.Contains(p.ActorId))
            .Select(p => new { p.ActorId, p.Slug })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows
            .Where(row => !string.IsNullOrWhiteSpace(row.Slug.Value))
            .Select(row => new PublicPractitionerRef(row.ActorId, row.Slug.Value))
            .ToList();
    }

    public async Task<IReadOnlyList<PractitionerProfile>> SearchAsync(
        IReadOnlyList<string>? disciplineNames,
        string? elementCluster,
        int skip,
        int take,
        CancellationToken cancellationToken,
        IReadOnlyList<PractitionerProfileId>? profileIdAllowList = null,
        string? nameContains = null)
    {
        // #3888 — the caller is expected to short-circuit before calling when it already knows the
        // allow-list is empty (see SearchPractitionersQuery), but an empty list here still means "match
        // nothing" rather than "no filter" — Contains() on an empty list is correctly always false.
        if (profileIdAllowList is { Count: 0 })
            return [];


        // Disciplines is stored as JSONB — EF Core cannot translate .Contains() on a
        // captured IReadOnlyList inside a JSONB-owned collection query. Load active
        // profiles first, then apply discipline/element filters in memory.
        var internalActors = await InternalActorsAsync(cancellationToken).ConfigureAwait(false);

        var active = await _db.PractitionerProfiles
            .Where(p => p.Status == PractitionerStatus.Active && !internalActors.Contains(p.ActorId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        IEnumerable<PractitionerProfile> filtered = active;

        if (profileIdAllowList is { Count: > 0 })
            filtered = filtered.Where(p => profileIdAllowList.Contains(p.Id));

        if (disciplineNames is { Count: > 0 })
            filtered = filtered.Where(p => p.Disciplines.Any(d => !d.IsOwn && disciplineNames.Contains(d.Name)));

        if (!string.IsNullOrWhiteSpace(elementCluster)
            && Enum.TryParse<DisciplineElement>(elementCluster, ignoreCase: true, out var element))
        {
            filtered = filtered.Where(p => p.Disciplines.Any(d => !d.IsOwn && d.Element == element));
        }

        // #6675 — name search, in memory beside the discipline filter (profiles are already materialised
        // above); ordinal-ignore-case, so a Cyrillic name matches without a culture-dependent collation.
        if (!string.IsNullOrWhiteSpace(nameContains))
        {
            var needle = nameContains.Trim();
            filtered = filtered.Where(p => p.DisplayName.Contains(needle, StringComparison.OrdinalIgnoreCase));
        }

        return filtered
            .OrderBy(p => p.Id.Value)
            .Skip(skip)
            .Take(take)
            .ToList();
    }

    public Task AddAsync(PractitionerProfile profile, CancellationToken cancellationToken)
    {
        _db.PractitionerProfiles.Add(profile);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
