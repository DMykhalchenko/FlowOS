// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Application.Queries;

// #5129 — the handle editor's pre-flight check. It is ADVISORY: SetSlugHandler runs the same
// uniqueness rule inside the write, so a slug claimed between this answer and the Save still fails
// there. Excluding the caller's own profile is what makes "unchanged" read as available rather than
// as a collision with itself.
public sealed record IsSlugAvailableQuery(string Slug, PractitionerProfileId ExcludingProfileId);

public sealed class IsSlugAvailableHandler
{
    private readonly IPractitionerProfileRepository _profiles;

    public IsSlugAvailableHandler(IPractitionerProfileRepository profiles)
        => _profiles = profiles;

    public async Task<bool> HandleAsync(IsSlugAvailableQuery query, CancellationToken cancellationToken)
    {
        // Parsed here for the same reason SetSlugHandler parses before its lookup: FindBySlugAsync's EF
        // implementation calls PractitionerSlug.From inside the predicate, so a malformed candidate would
        // throw an EF-wrapped exception rather than answer. A shape error is NOT "taken" — it throws the
        // domain code, and the caller renders it as the message it is.
        var slug = PractitionerSlug.From(query.Slug);

        // Unlike GetPublicProfileBySlugHandler this does NOT filter by status: a Draft or Suspended
        // profile still owns its slug, so a handle held by one is taken, not free.
        var existing = await _profiles.FindBySlugAsync(slug.Value, cancellationToken).ConfigureAwait(false);
        return existing is null || existing.Id == query.ExcludingProfileId;
    }
}
