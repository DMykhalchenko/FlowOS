// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Tenants;

namespace FlowOS.Modules.Platform.Application.Tenants;

// DEC-229 item 1 — what kind of premises a space is and how it works (rent, own schedule, both). «Додати зал» of the premises wizard shows both READ-ONLY: they belong
// to the space (#7343), and a hall added to it does not choose them again.
public sealed record PremisesProfileDto(PremisesKind Kind, OperatingMode Mode);

public sealed record GetPremisesProfileQuery(TenantId TenantId);

public sealed class GetPremisesProfileHandler
{
    private readonly ITenantRepository _repository;

    public GetPremisesProfileHandler(ITenantRepository repository) => _repository = repository;

    // An unknown tenant is a typed refusal, not a default: a wizard that showed «Студія · Оренда» for a space it could not find would state a profile nobody set.
    public async Task<PremisesProfileDto> HandleAsync(GetPremisesProfileQuery query, CancellationToken cancellationToken)
    {
        var tenant = await _repository.FindAsync(query.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("tenant.not_found");

        return new PremisesProfileDto(tenant.PremisesKind, tenant.OperatingMode);
    }
}
