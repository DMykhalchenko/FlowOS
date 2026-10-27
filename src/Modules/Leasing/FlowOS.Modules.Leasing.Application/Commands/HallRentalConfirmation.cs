// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.Rentals;

namespace FlowOS.Modules.Leasing.Application.Commands;

// Confirming a request is the same act whether the studio does it by hand or the hall's terms do it at once (Auto), so it
// is one piece of code: re-check the window against what has happened since the request was made, price it from the
// terms in force NOW (the snapshot, D18-C1), create the lease for the window, and record both on the request. The caller
// owns the transaction (one SaveChanges), so the request and its lease are written together or not at all.
internal static class HallRentalConfirmation
{
    public static async Task ConfirmAsync(
        HallRentalRequest request,
        IHallRentalRequestRepository requests,
        IRentalTermsRepository terms,
        IHostLeaseRepository leases,
        IHallWindowAvailability availability,
        IStudioHallDirectory directory,
        IPlanQuotaQuery quota,
        DateTimeOffset now,
        TimeZoneInfo? studioZone,
        CancellationToken cancellationToken)
    {
        var hallTerms = await terms.ResolveAsync(request.TenantId, request.HallId, cancellationToken).ConfigureAwait(false);
        if (hallTerms is not { IsRentable: true })
            throw new InvalidOperationException("hall_rental.hall_not_rentable");

        // A hall beyond the plan's rentable-halls limit takes no new confirmation (#7342); what was already confirmed is untouched.
        await RentableHallQuota
            .EnsureHallIsWithinQuotaAsync(request.TenantId, request.HallId, terms, directory, quota, cancellationToken)
            .ConfigureAwait(false);

        // The lock comes FIRST, before the availability read: that read asks Scheduling for the classes of the window, and a class
        // being created at this moment holds the same lock (BuildingBlocks HallWindowLock), so this decision waits and then sees it.
        await requests.LockHallAsync(request.TenantId, request.HallId, cancellationToken).ConfigureAwait(false);

        await availability
            .EnsureFreeAsync(request.TenantId, request.HallId, request.WindowStartUtc, request.WindowEndUtc, cancellationToken)
            .ConfigureAwait(false);

        // The overlap read below and the write that follows must be one decision about this hall (see LockHallAsync).

        var taken = await requests
            .ListConfirmedOverlappingAsync(
                request.TenantId, request.HallId, request.WindowStartUtc, request.WindowEndUtc, request.Id, cancellationToken)
            .ConfigureAwait(false);

        if (taken.Count > 0)
            throw new InvalidOperationException("hall_rental.window_taken");

        var price = hallTerms.PriceOf(request.WindowStartUtc, request.WindowEndUtc, studioZone ?? TimeZoneInfo.Utc);

        var lease = HostLease.GrantForRental(
            request.TenantId, request.RequesterActorId, request.HallId, request.WindowStartUtc, request.WindowEndUtc, now, studioZone);

        await leases.AddAsync(lease, cancellationToken).ConfigureAwait(false);
        request.Confirm(price, lease.Id, now);
    }
}
