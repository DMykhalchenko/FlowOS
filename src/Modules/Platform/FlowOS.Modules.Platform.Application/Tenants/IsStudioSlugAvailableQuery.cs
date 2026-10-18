// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Application.Tenants;

// DEC-229 item 1 — step 2 of the premises wizard shows «вільна ✓» for the address page. ADVISORY, like the
// practitioner's handle check (#5129): `Tenant.ChangeSlug` and `ix_tenants_slug` still decide, so a slug claimed
// between this answer and the save fails there. The caller's own current slug reads as available, not as a
// collision with itself.
public sealed record IsStudioSlugAvailableQuery(string Slug, TenantId ExcludingTenantId);

public sealed class IsStudioSlugAvailableHandler
{
    private readonly ITenantRepository _repository;

    public IsStudioSlugAvailableHandler(ITenantRepository repository) => _repository = repository;

    public async Task<bool> HandleAsync(IsStudioSlugAvailableQuery query, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query.Slug))
            throw new InvalidOperationException("tenant.slug_required");

        var existing = await _repository.FindBySlugAsync(query.Slug.Trim().ToLowerInvariant(), cancellationToken).ConfigureAwait(false);
        return existing is null || existing.Id == query.ExcludingTenantId;
    }
}
