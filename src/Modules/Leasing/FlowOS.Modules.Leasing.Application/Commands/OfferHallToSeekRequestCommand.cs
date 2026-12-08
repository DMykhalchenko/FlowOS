// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Modules.Leasing.Domain.Rentals;

namespace FlowOS.Modules.Leasing.Application.Commands;

// «Запропонувати зал» (D52-X63b, #12320): the host answers a teacher's request with one of its halls and the window it names. HostCitySlug is the
// catalogue city of the host's space, resolved by the caller from the space's address (Leasing cannot read it); the caller also checked the hall's size
// against the people and the price against the ceiling, which the host's list already shows. What Leasing owns is checked here: the request is open,
// it is the host's city, the hall is the host's and for rent, and every occurrence of the series is a window a rental could be made for.
public sealed record OfferHallToSeekRequestCommand(
    TenantId HostTenantId,
    string HostCitySlug,
    Guid RequestId,
    Guid HallId,
    HallSeekDays Days,
    TimeOnly StartTime,
    DateOnly FirstDate,
    DateOnly UntilDate,
    string StudioTimeZoneId);

public sealed class OfferHallToSeekRequestHandler
{
    private readonly IHallSeekRepository _requests;
    private readonly IHallSeekOfferRepository _offers;
    private readonly IRentalTermsRepository _terms;
    private readonly IStudioHallDirectory _directory;
    private readonly IHallWindowAvailability _availability;
    private readonly TimeProvider _clock;

    public OfferHallToSeekRequestHandler(
        IHallSeekRepository requests,
        IHallSeekOfferRepository offers,
        IRentalTermsRepository terms,
        IStudioHallDirectory directory,
        IHallWindowAvailability availability,
        TimeProvider clock)
    {
        _requests = requests;
        _offers = offers;
        _terms = terms;
        _directory = directory;
        _availability = availability;
        _clock = clock;
    }

    public async Task<Guid> HandleAsync(OfferHallToSeekRequestCommand command, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();

        var request = await _requests.FindByIdAsync(HallSeekRequestId.From(command.RequestId), cancellationToken).ConfigureAwait(false);
        if (request is null || !request.IsOpenAt(now))
            throw new InvalidOperationException(DomainErrorCodes.HallSeek.NotOpen);

        if (!string.Equals(request.CitySlug, command.HostCitySlug, StringComparison.Ordinal))
            throw new InvalidOperationException(DomainErrorCodes.HallSeekOffer.CityMismatch);

        if (command.Days == HallSeekDays.None || (command.Days & ~request.WhenDays) != 0)
            throw new InvalidOperationException(DomainErrorCodes.HallSeekOffer.DaysNotAsked);

        var halls = await _directory.ListHallIdsAsync(command.HostTenantId, cancellationToken).ConfigureAwait(false);
        var terms = await _terms.ResolveAsync(command.HostTenantId, command.HallId, cancellationToken).ConfigureAwait(false);
        if (!halls.Contains(command.HallId) || terms is not { IsRentable: true })
            throw new InvalidOperationException(DomainErrorCodes.HallRental.HallNotRentable);

        if (await _offers.FindLiveAsync(command.HostTenantId, request.Id, command.HallId, cancellationToken).ConfigureAwait(false) is not null)
            throw new InvalidOperationException(DomainErrorCodes.HallSeekOffer.AlreadyOffered);

        var zone = TimeZoneInfo.FindSystemTimeZoneById(command.StudioTimeZoneId);
        var draft = HallSeekOffer.Offer(
            command.HostTenantId, request.Id, request.TeacherActorId, command.HallId, command.Days, command.StartTime, request.Duration,
            command.FirstDate, command.UntilDate, 0, now);

        // Every occurrence must be a window a rental could be made for NOW: the real rental rules (past, six months, the grid, the host's minimum) are
        // asked by building the request itself, the rentable hours and the hall's own classes and rentals are asked here. The dearest occurrence is the
        // quote — the evening and the weekend are other tariffs.
        long quote = 0;
        var length = TimeSpan.FromMinutes((int)request.Duration);
        foreach (var date in draft.Occurrences())
        {
            var startUtc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(command.StartTime), zone), TimeSpan.Zero);
            var endUtc = startUtc + length;

            HallRentalRequest.Request(
                command.HostTenantId, request.TeacherActorId, command.HallId, startUtc, endUtc, terms.FreeCancelHours, now, zone, terms.MinimumMinutes);

            if (!terms.Hours.Covers(startUtc, endUtc, zone))
                throw new InvalidOperationException(DomainErrorCodes.HallRental.WindowOutsideRentableHours);

            await _availability.EnsureFreeAsync(command.HostTenantId, command.HallId, startUtc, endUtc, cancellationToken).ConfigureAwait(false);
            quote = Math.Max(quote, terms.PriceOf(startUtc, endUtc, zone));
        }

        var offer = HallSeekOffer.Offer(
            command.HostTenantId, request.Id, request.TeacherActorId, command.HallId, command.Days, command.StartTime, request.Duration,
            command.FirstDate, command.UntilDate, quote, now);

        await _offers.AddAsync(offer, cancellationToken).ConfigureAwait(false);
        await _offers.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return offer.Id.Value;
    }
}

// The host's live offers to a set of requests: what the list marks «запропоновано» and what a re-opened sheet shows.
public sealed record ListHallSeekOffersForHostQuery(TenantId HostTenantId, IReadOnlyCollection<Guid> RequestIds);

public sealed record HallSeekOfferForHostDto(
    Guid Id, Guid RequestId, Guid HallId, HallSeekDays Days, TimeOnly StartTime, DateOnly FirstDate, DateOnly UntilDate, long QuotedKopecks);

public sealed class ListHallSeekOffersForHostHandler
{
    private readonly IHallSeekOfferRepository _offers;

    public ListHallSeekOffersForHostHandler(IHallSeekOfferRepository offers) => _offers = offers;

    public async Task<IReadOnlyList<HallSeekOfferForHostDto>> HandleAsync(ListHallSeekOffersForHostQuery query, CancellationToken cancellationToken)
    {
        var offers = await _offers
            .ListLiveAsync(query.HostTenantId, query.RequestIds.Select(HallSeekRequestId.From).ToList(), cancellationToken)
            .ConfigureAwait(false);
        return offers
            .Select(o => new HallSeekOfferForHostDto(o.Id.Value, o.RequestId.Value, o.HallId, o.Days, o.StartTime, o.FirstDate, o.UntilDate, o.QuotedKopecks))
            .ToList();
    }
}

// The requests this host made an offer to that the teacher declined (D52-X63t): the host's list answers each with a quiet line, never a push. A declined offer does not close the request.
public sealed class ListDeclinedHallSeekRequestsForHostHandler
{
    private readonly IHallSeekOfferRepository _offers;

    public ListDeclinedHallSeekRequestsForHostHandler(IHallSeekOfferRepository offers) => _offers = offers;

    public async Task<IReadOnlySet<Guid>> HandleAsync(ListHallSeekOffersForHostQuery query, CancellationToken cancellationToken)
    {
        var offers = await _offers
            .ListDeclinedAsync(query.HostTenantId, query.RequestIds.Select(HallSeekRequestId.From).ToList(), cancellationToken)
            .ConfigureAwait(false);
        return offers.Select(o => o.RequestId.Value).ToHashSet();
    }
}

// One line per request this host offered a hall to and the teacher fulfilled elsewhere (D52-X63t): the host's list says so quietly, never by a push.
public sealed record ListHallSeeksClosedElsewhereQuery(TenantId HostTenantId);

public sealed record HallSeekClosedElsewhereDto(Guid RequestId, PlatformActorId Teacher, HallSeekDays Days, TimeOnly StartTime);

public sealed class ListHallSeeksClosedElsewhereHandler
{
    private readonly IHallSeekOfferRepository _offers;
    private readonly TimeProvider _clock;

    public ListHallSeeksClosedElsewhereHandler(IHallSeekOfferRepository offers, TimeProvider clock)
    {
        _offers = offers;
        _clock = clock;
    }

    public async Task<IReadOnlyList<HallSeekClosedElsewhereDto>> HandleAsync(ListHallSeeksClosedElsewhereQuery query, CancellationToken cancellationToken)
    {
        var offers = await _offers.ListClosedElsewhereAsync(query.HostTenantId, _clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        return offers
            .GroupBy(o => o.RequestId)
            .Select(g => g.First())
            .Select(o => new HallSeekClosedElsewhereDto(o.RequestId.Value, o.TeacherActorId, o.Days, o.StartTime))
            .ToList();
    }
}
