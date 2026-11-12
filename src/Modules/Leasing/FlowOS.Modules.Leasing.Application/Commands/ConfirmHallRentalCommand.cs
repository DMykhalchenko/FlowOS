// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;

namespace FlowOS.Modules.Leasing.Application.Commands;

// Only the LANDLORD confirms: the row is tenant-owned by the studio, so the tenant scope is that enforcement and the
// application layer must not offer this to the requester (the rule Settle follows on RentCharge).
public sealed record ConfirmHallRentalCommand(TenantId LandlordTenantId, HallRentalRequestId RequestId, string? StudioTimeZoneId = null);

public sealed class ConfirmHallRentalHandler
{
    private readonly IHallRentalRequestRepository _requests;
    private readonly IRentalTermsRepository _terms;
    private readonly IHostLeaseRepository _leases;
    private readonly IHallWindowAvailability _availability;
    private readonly IStudioHallDirectory _directory;
    private readonly IPlanQuotaQuery _quota;
    private readonly TimeProvider _clock;

    public ConfirmHallRentalHandler(
        IHallRentalRequestRepository requests,
        IRentalTermsRepository terms,
        IHostLeaseRepository leases,
        IHallWindowAvailability availability,
        IStudioHallDirectory directory,
        IPlanQuotaQuery quota,
        TimeProvider clock)
    {
        _requests = requests;
        _terms = terms;
        _leases = leases;
        _availability = availability;
        _directory = directory;
        _quota = quota;
        _clock = clock;
    }

    public async Task HandleAsync(ConfirmHallRentalCommand command, CancellationToken cancellationToken)
    {
        var request = await _requests.FindAsync(command.LandlordTenantId, command.RequestId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("hall_rental.not_found");

        var zone = command.StudioTimeZoneId is null ? null : TimeZoneInfo.FindSystemTimeZoneById(command.StudioTimeZoneId);

        // #10203 — a refusal never saves, so the transaction the hall lock opened must be handed back here.
        try
        {
            await HallRentalConfirmation
                .ConfirmAsync(request, _requests, _terms, _leases, _availability, _directory, _quota, _clock.GetUtcNow(), zone, cancellationToken)
                .ConfigureAwait(false);
        }
        catch
        {
            await _requests.ReleaseHallLockAsync(CancellationToken.None).ConfigureAwait(false);
            throw;
        }

        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
