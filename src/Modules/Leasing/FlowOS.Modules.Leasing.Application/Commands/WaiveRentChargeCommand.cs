// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.RentCharges;

namespace FlowOS.Modules.Leasing.Application.Commands;

// The landlord forgives the charge — the 100% case of a discount (DEC-096), which is why it is a
// transition on the charge and not a separate exempt state on the relationship.
public sealed record WaiveRentChargeCommand(TenantId LandlordTenantId, RentChargeId RentChargeId, string ReasonCode);

public sealed class WaiveRentChargeHandler
{
    private readonly IRentChargeRepository _charges;
    private readonly TimeProvider _clock;

    public WaiveRentChargeHandler(IRentChargeRepository charges, TimeProvider clock)
    {
        _charges = charges;
        _clock = clock;
    }

    public async Task HandleAsync(WaiveRentChargeCommand command, CancellationToken cancellationToken)
    {
        var charge = await _charges.FindAsync(command.LandlordTenantId, command.RentChargeId, cancellationToken)
            ?? throw new InvalidOperationException("rent_charge.not_found");

        charge.Waive(command.ReasonCode, _clock.GetUtcNow());
        await _charges.SaveChangesAsync(cancellationToken);
    }
}
