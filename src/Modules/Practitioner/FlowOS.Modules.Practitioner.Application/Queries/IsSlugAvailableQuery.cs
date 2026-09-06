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
        // Unlike GetPublicProfileBySlugHandler this does NOT filter by status: a Draft or Suspended
        // profile still owns its slug, so a handle held by one is taken, not free.
        var existing = await _profiles.FindBySlugAsync(query.Slug, cancellationToken).ConfigureAwait(false);
        return existing is null || existing.Id == query.ExcludingProfileId;
    }
}
