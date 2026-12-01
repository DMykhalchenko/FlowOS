// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

internal sealed class EfPractitionerProfileRepository : IPractitionerProfileRepository
{
    private readonly PractitionerDbContext _db;
    private readonly IInternalActorDirectory _internalActors;
    private readonly IPractitionerHiddenActors _hiddenActors;

    public EfPractitionerProfileRepository(PractitionerDbContext db, IInternalActorDirectory internalActors, IPractitionerHiddenActors hiddenActors)
    {
        _db = db;
        _internalActors = internalActors;
        _hiddenActors = hiddenActors;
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
    //
    // #9975, DEC-139 — the same four list reads also leave out whoever the operator hid from the catalogue (level Catalogue or above, the local projection), and they
    // return NOTHING while that projection has not been seeded: «not ready» hides everyone (item 8), because the opposite failure lists a hidden person. The direct link
    // is the single-profile read below, which keeps working for a hidden practitioner (item 4).
    private async Task<IReadOnlyList<PlatformActorId>> InternalActorsAsync(CancellationToken cancellationToken)
        => [.. await _internalActors.GetInternalActorIdsAsync(cancellationToken).ConfigureAwait(false)];

    private async Task<(bool Ready, IReadOnlyList<PlatformActorId> Excluded)> ExcludedFromListsAsync(CancellationToken cancellationToken)
    {
        var internalActors = await InternalActorsAsync(cancellationToken).ConfigureAwait(false);
        var hidden = await _hiddenActors.GetAsync(HidingLevels.Catalogue, cancellationToken).ConfigureAwait(false);
        return (hidden.Ready, [.. internalActors.Concat(hidden.Hidden).Distinct()]);
    }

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
        var (ready, internalActors) = await ExcludedFromListsAsync(cancellationToken).ConfigureAwait(false);
        if (!ready)
            return [];

        var profiles = await _db.PractitionerProfiles
            .Where(p => !internalActors.Contains(p.ActorId))
            // order-free: sorted below, in memory, after the filters that EF cannot translate and before Skip/Take (#11449)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. profiles
            .Where(p => !PractitionerSlug.LooksLikePhone(p.Slug.Value))
            .Where(p => p.Disciplines.Any(d => string.Equals(d.Name, disciplineName, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(p => p.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(p => p.Id.Value)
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

        // Not a public list: conversations, session interests, collaboration candidates and the leader invitation resolve people they already know through this, so it keeps the Active-only rule and the
        // service-account exclusion and nothing else. What a PUBLIC surface also leaves out (an operator's catalogue hide, a phone-shaped slug, an unseeded projection) is GetPractitionersByActorIdsQuery's
        // PublicOnly (#9975, #9974).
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
        var (ready, internalActors) = await ExcludedFromListsAsync(cancellationToken).ConfigureAwait(false);
        if (!ready)
            return [];

        var rows = await _db.PractitionerProfiles
            .Where(p => p.Status == PractitionerStatus.Active && !internalActors.Contains(p.ActorId))
            .Select(p => new { p.ActorId, p.Slug })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // #9974 — a phone-shaped slug is not a public profile address: it leaves the sitemap's content-page enumeration and IndexNow with it, not only the sitemap's own filter.
        return rows
            .Where(row => !string.IsNullOrWhiteSpace(row.Slug.Value) && !PractitionerSlug.LooksLikePhone(row.Slug.Value))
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
        var (ready, internalActors) = await ExcludedFromListsAsync(cancellationToken).ConfigureAwait(false);
        if (!ready)
            return [];

        var active = await _db.PractitionerProfiles
            .Where(p => p.Status == PractitionerStatus.Active && !internalActors.Contains(p.ActorId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // #9974 — left out of the catalogue and its search until the slug is changed: a card that cannot be opened is worse than none, and a link to a phone number is the leak.
        IEnumerable<PractitionerProfile> filtered = active.Where(p => p.IsLinkable);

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

        // #11449 — by the name the card shows, the id last: the order was the id, a Guid, so WHICH teachers a window of 24 held was arbitrary,
        // and the public JSON endpoint pages with Skip over this very sequence.
        return filtered
            .OrderBy(p => p.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(p => p.Id.Value)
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
