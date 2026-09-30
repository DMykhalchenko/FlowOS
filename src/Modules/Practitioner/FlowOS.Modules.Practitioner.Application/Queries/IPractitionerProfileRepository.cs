// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public interface IPractitionerProfileRepository
{
    Task<PractitionerProfile?> FindAsync(PractitionerProfileId id, CancellationToken cancellationToken);
    Task<PractitionerProfile?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    // #5229 — takes the parsed value, not a raw string. The EF implementation used to call
    // PractitionerSlug.From INSIDE the query predicate, so a malformed slug threw there and EF re-wrapped
    // it as its own "LINQ parameter expression" InvalidOperationException — not a domain error code, and
    // on the anonymous /p/{slug} route not even an error the visitor caused. #5228 fixed two callers by
    // parsing first and left the trap; a third and fourth caller then walked into it. The type is the fix:
    // a caller cannot reach this method without having decided what a malformed slug means to it.
    Task<PractitionerProfile?> FindBySlugAsync(PractitionerSlug slug, CancellationToken cancellationToken);
    Task<IReadOnlyList<PractitionerProfile>> GetByDisciplineAsync(string disciplineName, int skip, int take, CancellationToken cancellationToken);
    Task<IReadOnlyList<PractitionerProfile>> SearchAsync(
        IReadOnlyList<string>? disciplineNames, string? elementCluster, int skip, int take,
        CancellationToken cancellationToken, IReadOnlyList<PractitionerProfileId>? profileIdAllowList = null,
        string? nameContains = null);
    // #3966 — batch lookup by actor id, for a caller that already knows WHO (from a class roster) rather
    // than WHAT (a declared discipline). Discover's fallback path needs this: a slot's own discipline tag
    // is authoritative, so the teacher of a matching slot belongs in the cell even when their profile has
    // not declared that discipline.
    Task<IReadOnlyList<PractitionerProfile>> GetByActorIdsAsync(IReadOnlyList<PlatformActorId> actorIds, CancellationToken cancellationToken);
    // #3726 — every publicly visible profile, for /sitemap.xml. It exists so that "a practitioner is
    // public" is not spelled out a third time: `/p/{slug}` hides anything that is not Active
    // (GetPublicProfileBySlugQuery) and the directory filters the same way, but the sitemap had NO
    // status predicate at all and so advertised Draft, Suspended and Deleted profiles at URLs the page
    // itself refuses to render. Keep this rule in step with the two above; a caller outside the module
    // cannot be trusted to restate it, which is exactly how it came to be missing.
    //
    // Two columns, not aggregates: SearchAsync materialises whole profiles including JSONB disciplines,
    // which is the right shape for a directory row and the wrong one for building a URL.
    Task<IReadOnlyList<PublicPractitionerRef>> ListPublicProfilesAsync(CancellationToken cancellationToken);

    Task AddAsync(PractitionerProfile profile, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
