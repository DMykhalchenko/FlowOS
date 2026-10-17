// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;

namespace FlowOS.Modules.Leasing.Application.Commands;

public sealed record DeclineHallRentalCommand(TenantId LandlordTenantId, HallRentalRequestId RequestId, string ReasonCode = "declined");

public sealed class DeclineHallRentalHandler
{
    private readonly IHallRentalRequestRepository _requests;
    private readonly TimeProvider _clock;

    public DeclineHallRentalHandler(IHallRentalRequestRepository requests, TimeProvider clock)
    {
        _requests = requests;
        _clock = clock;
    }

    public async Task HandleAsync(DeclineHallRentalCommand command, CancellationToken cancellationToken)
    {
        var request = await _requests.FindAsync(command.LandlordTenantId, command.RequestId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("hall_rental.not_found");

        request.Decline(command.ReasonCode, _clock.GetUtcNow());
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
