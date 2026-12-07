// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Modules.Leasing.Domain.Rentals;

namespace FlowOS.Modules.Leasing.Application.Commands;

// The teacher's answer to a host's «Запропонувати зал» (D52-X63b, #12320). TeacherActorId comes from the signed-in session, never from a field: the offer is found by it.
// StudioTimeZoneId is the offering host's zone: the offer's days and time are on the host's own clock.
public sealed record BookHallSeekOfferCommand(PlatformActorId TeacherActorId, Guid OfferId, string StudioTimeZoneId);

public sealed record DeclineHallSeekOfferCommand(PlatformActorId TeacherActorId, Guid OfferId);

// «Забронювати»: ONE rental per occurrence, ALL OR NONE (owner decision 7 Dec). Every occurrence is confirmed at once — the host made the offer for exactly this window, so
// there is no second confirmation whatever the hall's mode says — inside one unit of work: the first occurrence that cannot be confirmed (outside the hours, taken, past, over the
// plan's limit) throws, nothing is saved, and the hall lock is handed back. The offer is booked, the request is answered and the other offers to it are closed in that same save.
public sealed class BookHallSeekOfferHandler
{
    private readonly IHallSeekOfferRepository _offers;
    private readonly IHallSeekRepository _seeks;
    private readonly IHallRentalRequestRepository _requests;
    private readonly IRentalTermsRepository _terms;
    private readonly IHostLeaseRepository _leases;
    private readonly IHallWindowAvailability _availability;
    private readonly IStudioHallDirectory _directory;
    private readonly IPlanQuotaQuery _quota;
    private readonly TimeProvider _clock;

    public BookHallSeekOfferHandler(
        IHallSeekOfferRepository offers,
        IHallSeekRepository seeks,
        IHallRentalRequestRepository requests,
        IRentalTermsRepository terms,
        IHostLeaseRepository leases,
        IHallWindowAvailability availability,
        IStudioHallDirectory directory,
        IPlanQuotaQuery quota,
        TimeProvider clock)
    {
        _offers = offers;
        _seeks = seeks;
        _requests = requests;
        _terms = terms;
        _leases = leases;
        _availability = availability;
        _directory = directory;
        _quota = quota;
        _clock = clock;
    }

    // The number of rentals confirmed.
    public async Task<int> HandleAsync(BookHallSeekOfferCommand command, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var offer = await _offers.FindForTeacherAsync(command.TeacherActorId, HallSeekOfferId.From(command.OfferId), cancellationToken).ConfigureAwait(false);
        if (offer is not { Status: HallSeekOfferStatus.Offered })
            throw new InvalidOperationException(DomainErrorCodes.HallSeekOffer.NotOffered);

        // Tracked and found by the teacher: it is changed below, and another person's request is not found.
        var seek = await _seeks.FindAsync(command.TeacherActorId, offer.RequestId, cancellationToken).ConfigureAwait(false);
        if (seek is null || !seek.IsOpenAt(now))
            throw new InvalidOperationException(DomainErrorCodes.HallSeek.NotOpen);

        var zone = TimeZoneInfo.FindSystemTimeZoneById(command.StudioTimeZoneId);
        var occurrences = offer.Occurrences();

        try
        {
            var terms = await _terms.ResolveAsync(offer.TenantId, offer.HallId, cancellationToken).ConfigureAwait(false);
            if (terms is not { IsRentable: true })
                throw new InvalidOperationException("hall_rental.hall_not_rentable");

            var minutes = (int)offer.Duration;
            foreach (var date in occurrences)
            {
                var start = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(offer.StartTime), zone), TimeSpan.Zero);
                var end = start.AddMinutes(minutes);
                if (!terms.Hours.Covers(start, end, zone))
                    throw new InvalidOperationException(DomainErrorCodes.HallRental.WindowOutsideRentableHours);

                // The teacher saw QuotedKopecks (the dearest occurrence) and is booked at the terms in force now (D18-C1): a host who raised the price since the offer does not get a series the teacher never saw.
                if (terms.PriceOf(start, end, zone) > offer.QuotedKopecks)
                    throw new InvalidOperationException(DomainErrorCodes.HallSeekOffer.PriceRaised);

                var rental = HallRentalRequest.Request(
                    offer.TenantId, command.TeacherActorId, offer.HallId, start, end, terms.FreeCancelHours, now, zone, terms.MinimumMinutes);
                await _requests.AddAsync(rental, cancellationToken).ConfigureAwait(false);
                try
                {
                    await HallRentalConfirmation
                        .ConfirmAsync(rental, _requests, _terms, _leases, _availability, _directory, _quota, now, zone, cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (InvalidOperationException ex) when (ex.Message is DomainErrorCodes.HallRental.WindowTaken or "schedule.hall_unavailable")
                {
                    throw new HallSeekWindowTakenException(date);
                }
            }

            offer.Book(now);
            seek.Book(now);
            foreach (var other in await _offers.ListLiveForRequestAsync(offer.RequestId, cancellationToken).ConfigureAwait(false))
                if (other.Id != offer.Id)
                    other.Close(now);
        }
        catch
        {
            await _requests.ReleaseHallLockAsync(CancellationToken.None).ConfigureAwait(false);
            throw;
        }

        // The rental repository owns the transaction the hall lock opened, and every aggregate above is tracked by the same context: one save, one commit.
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return occurrences.Count;
    }
}

// «Не підходить»: the offer ends, the request stays open for other halls.
public sealed class DeclineHallSeekOfferHandler
{
    private readonly IHallSeekOfferRepository _offers;
    private readonly TimeProvider _clock;

    public DeclineHallSeekOfferHandler(IHallSeekOfferRepository offers, TimeProvider clock)
    {
        _offers = offers;
        _clock = clock;
    }

    public async Task HandleAsync(DeclineHallSeekOfferCommand command, CancellationToken cancellationToken)
    {
        var offer = await _offers.FindForTeacherAsync(command.TeacherActorId, HallSeekOfferId.From(command.OfferId), cancellationToken).ConfigureAwait(false);
        if (offer is null)
            throw new InvalidOperationException(DomainErrorCodes.HallSeekOffer.NotOffered);

        offer.Decline(_clock.GetUtcNow());
        await _offers.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
