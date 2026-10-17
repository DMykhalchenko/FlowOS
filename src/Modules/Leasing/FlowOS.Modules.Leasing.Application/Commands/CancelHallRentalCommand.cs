// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.Rentals;

namespace FlowOS.Modules.Leasing.Application.Commands;

// Either party cancels. When it is the REQUESTER the command names the acting actor and the handler refuses a request that is
// not theirs. `By` and `CallerActorId` must be derived by the caller from the session and the studio membership, NEVER taken from a request
// field: a caller that passes `Landlord` for a teacher skips the actor check, and the tenant scope is the studio side's only enforcement. The row is tenant-owned by the studio, so tenant scope alone cannot say «the teacher who asked» (the check
// AcceptHostLease makes for its grantee). The studio's side needs no actor: the tenant is that enforcement.
public sealed record CancelHallRentalCommand(
    TenantId LandlordTenantId,
    HallRentalRequestId RequestId,
    RentalParty By,
    PlatformActorId? CallerActorId = null,
    string ReasonCode = "cancelled");

public sealed class CancelHallRentalHandler
{
    private readonly IHallRentalRequestRepository _requests;
    private readonly IHostLeaseRepository _leases;
    private readonly TimeProvider _clock;

    public CancelHallRentalHandler(IHallRentalRequestRepository requests, IHostLeaseRepository leases, TimeProvider clock)
    {
        _requests = requests;
        _leases = leases;
        _clock = clock;
    }

    // Cancelling a CONFIRMED rental ends the lease it created, so the teacher can no longer create a class in the window. What
    // happens to a class already created inside it (cancel or move online, D18-T2) is the operation of #7389, composed in Web
    // BEFORE this is called (DEC-236: the class first, then HallRentalCancelled).
    public async Task HandleAsync(CancelHallRentalCommand command, CancellationToken cancellationToken)
    {
        var request = await _requests.FindAsync(command.LandlordTenantId, command.RequestId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("hall_rental.not_found");

        if (command.By == RentalParty.Requester && command.CallerActorId != request.RequesterActorId)
            throw new InvalidOperationException("hall_rental.not_the_requester");

        var now = _clock.GetUtcNow();
        var leaseId = request.HostLeaseId;
        request.Cancel(command.By, command.ReasonCode, now);

        if (leaseId is { } id)
        {
            var lease = await _leases.FindAsync(command.LandlordTenantId, id, cancellationToken).ConfigureAwait(false);
            if (lease is { Status: HostLeaseStatus.Active })
                lease.End("rental_cancelled", now);
        }

        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
