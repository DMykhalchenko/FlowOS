// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.RentCharges;

namespace FlowOS.Modules.Leasing.Application.Commands;

// The landlord attests the rent arrived. The command takes the LANDLORD's TenantId and not the
// caller's: this is the only party entitled to settle (DEC-096), so the tenant that owns the row is the
// tenant that must be asking. A payer-side "I paid" belongs nowhere in this state machine.
public sealed record SettleRentChargeCommand(TenantId LandlordTenantId, RentChargeId RentChargeId);

public sealed class SettleRentChargeHandler
{
    private readonly IRentChargeRepository _charges;
    private readonly TimeProvider _clock;

    public SettleRentChargeHandler(IRentChargeRepository charges, TimeProvider clock)
    {
        _charges = charges;
        _clock = clock;
    }

    public async Task HandleAsync(SettleRentChargeCommand command, CancellationToken cancellationToken)
    {
        var charge = await _charges.FindAsync(command.LandlordTenantId, command.RentChargeId, cancellationToken)
            ?? throw new InvalidOperationException("rent_charge.not_found");

        charge.Settle(_clock.GetUtcNow());
        await _charges.SaveChangesAsync(cancellationToken);
    }
}
