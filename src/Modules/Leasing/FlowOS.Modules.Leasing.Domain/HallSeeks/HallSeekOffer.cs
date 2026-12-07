// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.Events;

namespace FlowOS.Modules.Leasing.Domain.HallSeeks;

// «Запропонувати зал» (D52-X63b, #12320): a host's answer to a teacher's HallSeekRequest — ONE of its halls, on the days and at the time
// the host names, from a first date to an end date, at the price quoted when it was made. The host is the owner (ITenantOwned): the offer is
// the host's act and its data; the teacher is only named so the teacher's side can find it. Its four events (made, booked, declined, closed) are
// consumed by the teacher's action item (Web, ActionItemOutboxHandler): made opens the row, the other three close it.
//
// «Одразу — ви пропонуєте саме це вікно»: the offer IS the window. Booking it confirms a rental for every occurrence at once, so
// it takes no second confirmation from the host, whatever the hall's confirmation mode says.
public sealed class HallSeekOffer : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    // A series is a day or two a week for as long as a rental may reach (six months); the cap keeps «all or none» a bounded piece of work.
    public const int MaxOccurrences = 60;

    private const HallSeekDays AllDays = HallSeekDays.Monday | HallSeekDays.Tuesday | HallSeekDays.Wednesday | HallSeekDays.Thursday
        | HallSeekDays.Friday | HallSeekDays.Saturday | HallSeekDays.Sunday;

    public HallSeekOfferId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public HallSeekRequestId RequestId { get; private set; }
    public PlatformActorId TeacherActorId { get; private set; }

    // Opaque: Scheduling's HallId as a bare Guid, never that module's type (the same discipline HostLease.HallId keeps).
    public Guid HallId { get; private set; }

    public HallSeekDays Days { get; private set; }
    public TimeOnly StartTime { get; private set; }
    public HallSeekDuration Duration { get; private set; }

    // On the host's own calendar. One date to the same date is a single occasion.
    public DateOnly FirstDate { get; private set; }
    public DateOnly UntilDate { get; private set; }

    // What one occurrence cost when the offer was made — what the teacher is shown. The rent itself is priced from the terms in force when it is booked.
    public long QuotedKopecks { get; private set; }

    public HallSeekOfferStatus Status { get; private set; }
    public DateTimeOffset OfferedAtUtc { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    private HallSeekOffer() { }

    public static HallSeekOffer Offer(
        TenantId tenantId,
        HallSeekRequestId requestId,
        PlatformActorId teacherActorId,
        Guid hallId,
        HallSeekDays days,
        TimeOnly startTime,
        HallSeekDuration duration,
        DateOnly firstDate,
        DateOnly untilDate,
        long quotedKopecks,
        DateTimeOffset now)
    {
        if (hallId == Guid.Empty)
            throw new InvalidOperationException("hall_seek_offer.hall_required");

        if (days == HallSeekDays.None || (days & ~AllDays) != 0)
            throw new InvalidOperationException("hall_seek_offer.days_required");

        if (!Enum.IsDefined(duration))
            throw new InvalidOperationException("hall_seek.duration_invalid");

        if (untilDate < firstDate)
            throw new InvalidOperationException("hall_seek_offer.until_before_first");

        if (quotedKopecks < 0)
            throw new InvalidOperationException("hall_seek_offer.price_invalid");

        var offer = new HallSeekOffer
        {
            Id = HallSeekOfferId.New(),
            TenantId = tenantId,
            RequestId = requestId,
            TeacherActorId = teacherActorId,
            HallId = hallId,
            Days = days,
            StartTime = startTime,
            Duration = duration,
            FirstDate = firstDate,
            UntilDate = untilDate,
            QuotedKopecks = quotedKopecks,
            Status = HallSeekOfferStatus.Offered,
            OfferedAtUtc = now,
        };

        var count = offer.Occurrences().Count;
        if (count is 0 or > MaxOccurrences)
            throw new InvalidOperationException("hall_seek_offer.occurrences_invalid");

        offer._domainEvents.Add(new HallSeekOfferMade(offer.Id, requestId, teacherActorId, now));
        return offer;
    }

    // The teacher's answer. Booked: the rent of every occurrence was confirmed in the same unit of work (the application layer does that); Declined: the teacher
    // wants nothing of it, and the request stays open for other halls; Closed: the request was booked through another offer or has ended.
    public void Book(DateTimeOffset now)
    {
        Answer(HallSeekOfferStatus.Booked);
        _domainEvents.Add(new HallSeekOfferBooked(Id, RequestId, TeacherActorId, now));
    }

    public void Decline(DateTimeOffset now)
    {
        Answer(HallSeekOfferStatus.Declined);
        _domainEvents.Add(new HallSeekOfferDeclined(Id, RequestId, TeacherActorId, now));
    }

    public void Close(DateTimeOffset now)
    {
        Answer(HallSeekOfferStatus.Closed);
        _domainEvents.Add(new HallSeekOfferClosed(Id, RequestId, TeacherActorId, now));
    }

    private void Answer(HallSeekOfferStatus answer)
    {
        if (Status != HallSeekOfferStatus.Offered)
            throw new InvalidOperationException("hall_seek_offer.not_offered");

        Status = answer;
    }

    // Every date of the series on one of the offered days, first to last. A range that holds none of them is empty, and Offer refuses it.
    public IReadOnlyList<DateOnly> Occurrences()
    {
        var dates = new List<DateOnly>();
        for (var date = FirstDate; date <= UntilDate && dates.Count <= MaxOccurrences; date = date.AddDays(1))
            if ((Days & DayOf(date)) != 0)
                dates.Add(date);

        return dates;
    }

    private static HallSeekDays DayOf(DateOnly date) => date.DayOfWeek switch
    {
        DayOfWeek.Monday => HallSeekDays.Monday,
        DayOfWeek.Tuesday => HallSeekDays.Tuesday,
        DayOfWeek.Wednesday => HallSeekDays.Wednesday,
        DayOfWeek.Thursday => HallSeekDays.Thursday,
        DayOfWeek.Friday => HallSeekDays.Friday,
        DayOfWeek.Saturday => HallSeekDays.Saturday,
        _ => HallSeekDays.Sunday,
    };
}
