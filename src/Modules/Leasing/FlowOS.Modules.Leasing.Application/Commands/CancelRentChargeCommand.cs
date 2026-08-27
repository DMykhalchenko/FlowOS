// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.RentCharges;

namespace FlowOS.Modules.Leasing.Application.Commands;

// The occurrence never happened, so nothing was ever owed. Distinct from Waive: a waiver forgives a
// real debt and keeps what was given up visible, a cancellation says the debt never arose.
public sealed record CancelRentChargeCommand(TenantId LandlordTenantId, RentChargeId RentChargeId, string ReasonCode);

public sealed class CancelRentChargeHandler
{
    private readonly IRentChargeRepository _charges;
    private readonly TimeProvider _clock;

    public CancelRentChargeHandler(IRentChargeRepository charges, TimeProvider clock)
    {
        _charges = charges;
        _clock = clock;
    }

    public async Task HandleAsync(CancelRentChargeCommand command, CancellationToken cancellationToken)
    {
        var charge = await _charges.FindAsync(command.LandlordTenantId, command.RentChargeId, cancellationToken)
            ?? throw new InvalidOperationException("rent_charge.not_found");

        charge.Cancel(command.ReasonCode, _clock.GetUtcNow());
        await _charges.SaveChangesAsync(cancellationToken);
    }
}
