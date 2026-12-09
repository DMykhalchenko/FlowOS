// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Domain.Events;

namespace FlowOS.Modules.Leasing.Domain.HallSeeks;

// «Шукаю», kind 3 (D52-X63b, TRC-INTEREST-001, #12320): a teacher who found no hall leaves a request, and hosts with halls for rent in
// that city see it. The OWNER is the teacher — a person, not a studio — so it is IPlatformOwned: it carries a PlatformActorId and no
// TenantId, not even under another name (PlatformScopeInvariantTests). A host's answer is a separate, tenant-owned aggregate (layer 3).
//
// «At most one active request per teacher» spans several rows, so the aggregate cannot hold it: the command asks first and a partial
// unique index is the second half (the SessionInterestRequest and TeacherSeekRequest precedent). Whether the city and district slugs
// are in the catalogue and whether a need is in the space-amenities catalogue are the command's questions; their shape is held here.
public sealed class HallSeekRequest : IPlatformOwned, IHasDomainEvents
{
    public const int MaxDisciplineLength = 64;
    public const int MaxNeeds = 8;
    public const int MaxNeedLength = 64;
    public const int MaxPeople = 200;

    // How long a request stays open (D52-X63b), counted from when it was sent; «Продовжити» counts another 30 days from then.
    public static readonly TimeSpan ExpiresAfter = TimeSpan.FromDays(30);

    private readonly List<object> _domainEvents = [];
    private List<string> _needs = [];

    public HallSeekRequestId Id { get; private set; }
    public PlatformActorId ActorId => TeacherActorId;
    public PlatformActorId TeacherActorId { get; private set; }

    public HallSeekDays WhenDays { get; private set; }
    public HallSeekPartsOfDay WhenParts { get; private set; }
    public TimeOnly? WhenTime { get; private set; }
    public HallSeekWhen When => new(WhenDays, WhenParts, WhenTime);

    public string CitySlug { get; private set; } = string.Empty;
    public string? DistrictSlug { get; private set; }
    public HallSeekPlace Place => new(CitySlug, DistrictSlug);

    public HallSeekDuration Duration { get; private set; }
    public HallSeekArrangement Arrangement { get; private set; }

    // «До якої ціни за годину»: null is no ceiling. Kopecks, like every price in Leasing.
    public long? MaxHourPriceKopecks { get; private set; }
    public int People { get; private set; }

    // «Що важливо»: keys of the space-amenities catalogue (килимки, душ, укриття, світло), shown to the host and never matched.
    public IReadOnlyList<string> Needs => _needs;

    // Optional; a key of the discipline catalogue.
    public string? Discipline { get; private set; }

    public HallSeekStatus Status { get; private set; }
    public DateTimeOffset PublishedAtUtc { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public DateTimeOffset? ResolvedAtUtc { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    private HallSeekRequest() { }

    public static HallSeekRequest Publish(
        PlatformActorId teacherActorId,
        HallSeekWhen when,
        HallSeekPlace place,
        HallSeekDuration duration,
        HallSeekArrangement arrangement,
        long? maxHourPriceKopecks,
        int people,
        IReadOnlyList<string> needs,
        string? discipline,
        DateTimeOffset now)
    {
        when.Validate();

        var city = place.CitySlug.Trim();
        if (string.IsNullOrEmpty(city))
            throw new InvalidOperationException("hall_seek.city_required");

        if (!Enum.IsDefined(duration))
            throw new InvalidOperationException("hall_seek.duration_invalid");

        if (!Enum.IsDefined(arrangement))
            throw new InvalidOperationException("hall_seek.arrangement_unknown");

        if (maxHourPriceKopecks is <= 0)
            throw new InvalidOperationException("hall_seek.price_invalid");

        if (people is < 1 or > MaxPeople)
            throw new InvalidOperationException("hall_seek.people_invalid");

        var distinctNeeds = NormalizeNeeds(needs);

        var trimmedDiscipline = discipline?.Trim();
        if (trimmedDiscipline is { Length: 0 })
            trimmedDiscipline = null;
        if (trimmedDiscipline is { Length: > MaxDisciplineLength })
            throw new InvalidOperationException("hall_seek.discipline_invalid");

        var district = place.DistrictSlug?.Trim();

        var request = new HallSeekRequest
        {
            Id = HallSeekRequestId.New(),
            TeacherActorId = teacherActorId,
            WhenDays = when.Days,
            WhenParts = when.Parts,
            WhenTime = when.Time,
            CitySlug = city,
            DistrictSlug = string.IsNullOrEmpty(district) ? null : district,
            Duration = duration,
            Arrangement = arrangement,
            MaxHourPriceKopecks = maxHourPriceKopecks,
            People = people,
            _needs = distinctNeeds,
            Discipline = trimmedDiscipline,
            Status = HallSeekStatus.Open,
            PublishedAtUtc = now,
            ExpiresAtUtc = now + ExpiresAfter,
        };

        request._domainEvents.Add(new HallSeekRequestPublished(request.Id, teacherActorId, city, request.ExpiresAtUtc, now));
        return request;
    }

    private static List<string> NormalizeNeeds(IReadOnlyList<string> needs)
    {
        var distinct = needs
            .Select(n => n.Trim())
            .Where(n => n.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (distinct.Count > MaxNeeds || distinct.Any(n => n.Length > MaxNeedLength))
            throw new InvalidOperationException("hall_seek.needs_invalid");

        return distinct;
    }

    // «Продовжити»: another ExpiresAfter from now. Only an open request; one past its expiry is not revived — the teacher's new request
    // opens with the old one's fields (D52-X63t), which is the same Publish.
    public void Renew(DateTimeOffset now)
    {
        if (!IsOpenAt(now))
            throw new InvalidOperationException("hall_seek.not_open");

        ExpiresAtUtc = now + ExpiresAfter;
    }

    // A request past its ExpiresAtUtc that the sweep has not reached yet is no longer answerable.
    public bool IsOpenAt(DateTimeOffset now) => Status == HallSeekStatus.Open && now < ExpiresAtUtc;

    // The sweep asks this; the aggregate does not expire itself.
    public bool IsDue(DateTimeOffset now) => Status == HallSeekStatus.Open && now >= ExpiresAtUtc;

    public void Withdraw(DateTimeOffset now)
    {
        EnsureOpen();
        Resolve(HallSeekStatus.Withdrawn, now);
        _domainEvents.Add(new HallSeekRequestWithdrawn(Id, TeacherActorId, now));
    }

    // The teacher booked an offer made to it: the request is answered, and the teacher's one open request is free again.
    public void Book(DateTimeOffset now)
    {
        if (!IsOpenAt(now))
            throw new InvalidOperationException("hall_seek.not_open");

        Resolve(HallSeekStatus.Booked, now);
        _domainEvents.Add(new HallSeekRequestBooked(Id, TeacherActorId, now));
    }

    // Only a request past its ExpiresAtUtc can expire: a sweep running early must not close one a host can still answer.
    public void Expire(DateTimeOffset now)
    {
        EnsureOpen();
        if (now < ExpiresAtUtc)
            throw new InvalidOperationException("hall_seek.not_yet_expirable");

        Resolve(HallSeekStatus.Expired, now);
        _domainEvents.Add(new HallSeekRequestExpired(Id, TeacherActorId, now));
    }

    // D52-X63x (4): the freed window the teacher was told about has passed, so «зал підійшов» has nothing left to offer. Closes as Expired (the same ending the 30 days give), but only once that window is over.
    public void CloseWindowPassed(DateTimeOffset windowEndUtc, DateTimeOffset now)
    {
        EnsureOpen();
        if (now < windowEndUtc)
            throw new InvalidOperationException("hall_seek.not_yet_expirable");

        Resolve(HallSeekStatus.Expired, now);
        _domainEvents.Add(new HallSeekRequestExpired(Id, TeacherActorId, now));
    }

    // D52-X63x (4), #12476: the hall's owner refused the rental that had answered this request, so it is open again — for what is left of its own 30 days. A request that ran out meanwhile stays closed.
    public void Reopen(DateTimeOffset now)
    {
        if (Status != HallSeekStatus.Booked)
            throw new InvalidOperationException("hall_seek.not_booked");

        if (now >= ExpiresAtUtc)
            throw new InvalidOperationException("hall_seek.not_open");

        Status = HallSeekStatus.Open;
        ResolvedAtUtc = null;
    }

    private void Resolve(HallSeekStatus target, DateTimeOffset now)
    {
        Status = target;
        ResolvedAtUtc = now;
    }

    private void EnsureOpen()
    {
        if (Status != HallSeekStatus.Open)
            throw new InvalidOperationException("hall_seek.not_open");
    }
}
