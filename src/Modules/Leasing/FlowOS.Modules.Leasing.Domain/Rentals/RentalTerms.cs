// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.Events;

namespace FlowOS.Modules.Leasing.Domain.Rentals;

// What a studio asks for renting out its hall, by the hour (DEC-228 items 2 and 4, D16-R2, D18-EV).
//
// Hourly only, deliberately: no revenue share and no mixed model (DEC-228). Rent is RECORDED, never moved
// (DEC-096) — nothing here touches a payment rail.
//
// Keyed by the LANDLORD's TenantId and an optional opaque HallId: one row with no hall is the studio's
// default, one row with a hall overrides it for that hall (D16-R2). HallId is Scheduling's id carried as a
// bare Guid, never that module's type.
//
// The terms are read at two moments and are a SNAPSHOT at both: the price when a request is confirmed
// (#7337 — a later change must not reprice it), and the free-cancel window when a class is cancelled. A studio with NO terms has no window: the domain carries no default (DEC-362 B-1);
// the 24 hours the premises wizard offers is a pre-fill the host saves explicitly.
public sealed class RentalTerms : ITenantOwned, IHasDomainEvents
{
    // 17:00 until the host sets another hour (D19 §2a, owner ruling 2026-10-12).
    public static readonly TimeOnly DefaultEveningFrom = new(17, 0);

    // A month. A longer free window would make "late" unreachable for any class booked a normal way ahead.
    public const int MaxFreeCancelHours = 24 * 30;

    public const int MaxFreeForTeachers = 200;

    private readonly List<object> _domainEvents = [];
    private List<Guid> _freeFor = [];

    public RentalTermsId Id { get; private set; }
    public TenantId TenantId { get; private set; }

    // Null = the studio's default for every hall without a row of its own.
    public Guid? HallId { get; private set; }

    public long HourPriceKopecks { get; private set; }
    public long EveningPriceKopecks { get; private set; }

    // The local hour from which EveningPriceKopecks applies; whole minutes, so 00:00-23:59 by construction.
    public TimeOnly EveningFrom { get; private set; }

    public ConfirmationMode Confirmation { get; private set; }
    public int FreeCancelHours { get; private set; }

    // PlatformActorIds of the teachers who rent for nothing («Безкоштовно для»).
    public IReadOnlyList<Guid> FreeForActorIds => _freeFor;

    // «Години для оренди» (DEC-362 B-2). A studio that has not stated them offers nothing: a request outside them is refused.
    public RentalHours Hours { get; private set; }

    public bool IsRentable { get; private set; }

    // When this hall (or the studio's default) was last turned for rent; null while it is not. The plan quota (#7342) keeps the
    // halls that were offered FIRST when a lowered limit no longer covers them all, so the moment IsRentable turned on is state,
    // not something to reconstruct: UpdatedAt moves on every save and cannot say it.
    public DateTimeOffset? RentableSince { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private RentalTerms() { }

    public static RentalTerms Create(
        TenantId landlordTenantId,
        Guid? hallId,
        long hourPriceKopecks,
        long eveningPriceKopecks,
        TimeOnly eveningFrom,
        ConfirmationMode confirmation,
        int freeCancelHours,
        IEnumerable<Guid> freeForActorIds,
        RentalHours hours,
        bool isRentable,
        DateTimeOffset now)
    {
        if (hallId == Guid.Empty)
            throw new InvalidOperationException("rental_terms.hall_id_invalid");

        var terms = new RentalTerms
        {
            Id = RentalTermsId.New(),
            TenantId = landlordTenantId,
            HallId = hallId,
        };

        terms.Apply(
            hourPriceKopecks, eveningPriceKopecks, eveningFrom, confirmation, freeCancelHours, freeForActorIds, hours, isRentable, now);

        return terms;
    }

    // The host's whole form is saved at once, so this replaces every field rather than patching one.
    public void Update(
        long hourPriceKopecks,
        long eveningPriceKopecks,
        TimeOnly eveningFrom,
        ConfirmationMode confirmation,
        int freeCancelHours,
        IEnumerable<Guid> freeForActorIds,
        RentalHours hours,
        bool isRentable,
        DateTimeOffset now)
        => Apply(
            hourPriceKopecks, eveningPriceKopecks, eveningFrom, confirmation, freeCancelHours, freeForActorIds, hours, isRentable, now);

    public bool IsFreeFor(Guid teacherActorId) => _freeFor.Contains(teacherActorId);

    // Cancelling AT the boundary is still free: "earlier than 24 h before the start" would otherwise leave
    // the exact instant undefined for a teacher who cancels on the minute.
    public bool IsFreeToCancel(DateTimeOffset classStartUtc, DateTimeOffset cancelledAtUtc)
        => IsCancellationFree(FreeCancelHours, classStartUtc, cancelledAtUtc);

    // The rule on a bare number: a rental applies the window it SNAPSHOT at the request (DEC-362 B-4), not the terms in force now.
    public static bool IsCancellationFree(int freeCancelHours, DateTimeOffset classStartUtc, DateTimeOffset cancelledAtUtc)
        => cancelledAtUtc <= classStartUtc - TimeSpan.FromHours(freeCancelHours);

    // The rent for the window [startUtc, endUtc), in kopecks. Each minute is priced at the hour rate before
    // EveningFrom and at the evening rate from it, on the LOCAL clock of the hall: the threshold is a wall-clock
    // hour, so pricing it in UTC would shift it by the studio's offset, and by an hour twice a year.
    // Priced per minute so a window crossing the threshold, midnight or a DST change needs no special case;
    // the sum is rounded once, half up, at the end.
    public long PriceOf(DateTimeOffset startUtc, DateTimeOffset endUtc, TimeZoneInfo hallTimeZone)
    {
        if (endUtc <= startUtc)
            throw new InvalidOperationException("rental_terms.window_empty");

        long perMinuteNumerator = 0;

        for (var minute = startUtc; minute < endUtc; minute = minute.AddMinutes(1))
        {
            var local = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(minute, hallTimeZone).DateTime);
            perMinuteNumerator += local >= EveningFrom ? EveningPriceKopecks : HourPriceKopecks;
        }

        return (perMinuteNumerator + 30) / 60;
    }

    private void Apply(
        long hourPriceKopecks,
        long eveningPriceKopecks,
        TimeOnly eveningFrom,
        ConfirmationMode confirmation,
        int freeCancelHours,
        IEnumerable<Guid> freeForActorIds,
        RentalHours hours,
        bool isRentable,
        DateTimeOffset now)
    {
        if (hourPriceKopecks < 0 || eveningPriceKopecks < 0)
            throw new InvalidOperationException("rental_terms.price_negative");

        // A hall offered for rent must say what it costs; a zero is a free hall, which is stated by listing
        // teachers or by a lease rate, not by an unpriced rentable hall that would raise no charge.
        if (isRentable && hourPriceKopecks == 0)
            throw new InvalidOperationException("rental_terms.rentable_needs_hour_price");

        if (eveningFrom.Ticks % TimeSpan.TicksPerMinute != 0)
            throw new InvalidOperationException("rental_terms.evening_from_invalid");

        if (!Enum.IsDefined(confirmation))
            throw new InvalidOperationException("rental_terms.confirmation_invalid");

        if (freeCancelHours is < 0 or > MaxFreeCancelHours)
            throw new InvalidOperationException("rental_terms.free_cancel_hours_out_of_range");

        var freeFor = freeForActorIds.Distinct().ToList();
        if (freeFor.Contains(Guid.Empty))
            throw new InvalidOperationException("rental_terms.free_for_actor_invalid");
        if (freeFor.Count > MaxFreeForTeachers)
            throw new InvalidOperationException("rental_terms.free_for_too_many");

        HourPriceKopecks = hourPriceKopecks;
        EveningPriceKopecks = eveningPriceKopecks;
        EveningFrom = eveningFrom;
        Confirmation = confirmation;
        FreeCancelHours = freeCancelHours;
        _freeFor = freeFor;
        Hours = hours;
        RentableSince = isRentable ? RentableSince ?? now : null;
        IsRentable = isRentable;
        UpdatedAt = now;

        _domainEvents.Add(new RentalTermsSet(Id, TenantId, HallId, IsRentable, now));
    }
}
