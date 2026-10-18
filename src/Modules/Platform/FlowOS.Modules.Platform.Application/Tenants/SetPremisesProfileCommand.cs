// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Tenants;

namespace FlowOS.Modules.Platform.Application.Tenants;

// DEC-229 item 1 — the premises wizard's step 1 («Ваше приміщення»): the kind and the operating mode of the space.
// Replaces both values; the city and the slug already live on the tenant and are not touched here.
public sealed record SetPremisesProfileCommand(TenantId TenantId, PremisesKind Kind, OperatingMode Mode);

public sealed class SetPremisesProfileHandler
{
    private readonly ITenantRepository _repository;

    public SetPremisesProfileHandler(ITenantRepository repository) => _repository = repository;

    public async Task HandleAsync(SetPremisesProfileCommand command, CancellationToken cancellationToken)
    {
        var tenant = await _repository.FindAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("tenant.not_found");

        tenant.SetPremisesProfile(command.Kind, command.Mode);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
