// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;

namespace FlowOS.Modules.Leasing.Application.Commands;

// RequesterActorId must come from the signed-in session, never from a request field. HallId is a raw Guid for the reason ProposeHostLeaseCommand's is. The studio's zone reads «past» and the six-month horizon on
// the studio's calendar days and prices the evening threshold on the hall's wall clock; null reads UTC.
public sealed record RequestHallRentalCommand(
    TenantId LandlordTenantId,
    PlatformActorId RequesterActorId,
    Guid HallId,
    DateTimeOffset WindowStartUtc,
    DateTimeOffset WindowEndUtc,
    string? StudioTimeZoneId = null);

public sealed class RequestHallRentalHandler
{
    private readonly IHallRentalRequestRepository _requests;
    private readonly IRentalTermsRepository _terms;
    private readonly IHostLeaseRepository _leases;
    private readonly IHallWindowAvailability _availability;
    private readonly IStudioHallDirectory _directory;
    private readonly IPlanQuotaQuery _quota;
    private readonly IHallRentalRequesterGate _requesters;
    private readonly TimeProvider _clock;

    public RequestHallRentalHandler(
        IHallRentalRequestRepository requests,
        IRentalTermsRepository terms,
        IHostLeaseRepository leases,
        IHallWindowAvailability availability,
        IStudioHallDirectory directory,
        IPlanQuotaQuery quota,
        IHallRentalRequesterGate requesters,
        TimeProvider clock)
    {
        _requests = requests;
        _terms = terms;
        _leases = leases;
        _availability = availability;
        _directory = directory;
        _quota = quota;
        _requesters = requesters;
        _clock = clock;
    }

    // A hall can be asked for only when its terms say it is for rent (IsRentable); the window must be free of the studio's own
    // classes and of another CONFIRMED request. Under Auto confirmation the request is confirmed in the same unit of work, so
    // the teacher gets an answer at once and the host gets no item to act on; under Manual it stays Pending for the host.
    public async Task<HallRentalRequest> HandleAsync(RequestHallRentalCommand command, CancellationToken cancellationToken)
    {
        // The doors come before the hall is locked or any row is read: a person who may not ask learns nothing about the hall.
        await _requesters.EnsureMayRequestAsync(command.RequesterActorId, command.LandlordTenantId, cancellationToken).ConfigureAwait(false);

        var now = _clock.GetUtcNow();
        var zone = command.StudioTimeZoneId is null ? null : TimeZoneInfo.FindSystemTimeZoneById(command.StudioTimeZoneId);

        HallRentalRequest request;

        // #10203 — a refusal never saves, so the transaction the hall lock opened must be handed back here. A repeat answered with the
        // existing request returns without a write and hands it back too.
        try
        {
            // The same decision as a confirmation: serialise it with every other decision about this hall (LockHallAsync).
            await _requests.LockHallAsync(command.LandlordTenantId, command.HallId, cancellationToken).ConfigureAwait(false);

            // One live request per (hall, window, requester): asking again — the sheet closed and reopened — answers with the request already
            // there, Pending or Confirmed, and files no second row and no second action item (#8008, owner ruling 2026-10-18). Asked first, so a
            // host who has since switched the hall off or changed its hours does not turn a repeat into a different refusal.
            var existing = await _requests
                .FindActiveAsync(command.LandlordTenantId, command.HallId, command.RequesterActorId, command.WindowStartUtc, command.WindowEndUtc, cancellationToken)
                .ConfigureAwait(false);
            if (existing is not null)
            {
                await _requests.ReleaseHallLockAsync(CancellationToken.None).ConfigureAwait(false);
                return existing;
            }

            var terms = await _terms.ResolveAsync(command.LandlordTenantId, command.HallId, cancellationToken).ConfigureAwait(false);
            if (terms is not { IsRentable: true })
                throw new InvalidOperationException("hall_rental.hall_not_rentable");

            // The studio lets the hall only inside its «Години для оренди» (DEC-362 B-2), on the studio's own clock. Asked before anything else
            // about the window, so a request nobody could ever confirm says so at the door.
            if (!terms.Hours.Covers(command.WindowStartUtc, command.WindowEndUtc, zone ?? TimeZoneInfo.Utc))
                throw new InvalidOperationException(DomainErrorCodes.HallRental.WindowOutsideRentableHours);

            // A hall beyond the plan's rentable-halls limit takes no new request (#7342): a lowered quota stops new use and keeps what was
            // already confirmed. Asked after the terms say it is for rent, so a hall that is not for rent still says so.
            await RentableHallQuota
                .EnsureHallIsWithinQuotaAsync(command.LandlordTenantId, command.HallId, _terms, _directory, _quota, cancellationToken)
                .ConfigureAwait(false);

            request = HallRentalRequest.Request(
                command.LandlordTenantId, command.RequesterActorId, command.HallId,
                command.WindowStartUtc, command.WindowEndUtc, terms.FreeCancelHours, now, zone, terms.MinimumMinutes);

            await _availability
                .EnsureFreeAsync(command.LandlordTenantId, command.HallId, command.WindowStartUtc, command.WindowEndUtc, cancellationToken)
                .ConfigureAwait(false);

            var taken = await _requests
                .ListConfirmedOverlappingAsync(
                    command.LandlordTenantId, command.HallId, command.WindowStartUtc, command.WindowEndUtc, null, cancellationToken)
                .ConfigureAwait(false);

            if (taken.Count > 0)
                throw new InvalidOperationException("hall_rental.window_taken");

            await _requests.AddAsync(request, cancellationToken).ConfigureAwait(false);

            if (terms.Confirmation == ConfirmationMode.Auto)
                await HallRentalConfirmation
                    .ConfirmAsync(request, _requests, _terms, _leases, _availability, _directory, _quota, now, zone, cancellationToken)
                    .ConfigureAwait(false);
        }
        catch
        {
            await _requests.ReleaseHallLockAsync(CancellationToken.None).ConfigureAwait(false);
            throw;
        }

        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return request;
    }
}
