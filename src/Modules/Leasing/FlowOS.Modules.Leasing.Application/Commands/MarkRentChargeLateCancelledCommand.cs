// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.RentCharges;

namespace FlowOS.Modules.Leasing.Application.Commands;

// The rental was cancelled after its free-cancel window: the charge stays Due and records that it was late (D18-LC, DEC-237). The
// instant is the cancellation's own, taken from the event, so a redelivery stamps the same moment rather than the time it was drained.
public sealed record MarkRentChargeLateCancelledCommand(
    TenantId LandlordTenantId, RentChargeId RentChargeId, string ReasonCode, DateTimeOffset CancelledAtUtc);

public sealed class MarkRentChargeLateCancelledHandler
{
    private readonly IRentChargeRepository _charges;

    public MarkRentChargeLateCancelledHandler(IRentChargeRepository charges) => _charges = charges;

    public async Task HandleAsync(MarkRentChargeLateCancelledCommand command, CancellationToken cancellationToken)
    {
        var charge = await _charges.FindAsync(command.LandlordTenantId, command.RentChargeId, cancellationToken)
            ?? throw new InvalidOperationException("rent_charge.not_found");

        charge.MarkLateCancelled(command.ReasonCode, command.CancelledAtUtc);
        await _charges.SaveChangesAsync(cancellationToken);
    }
}
