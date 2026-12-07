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
    // The evening is a window «Від – До», 18:00–22:00 until the host sets another (DEC-284 D28-E1; it replaced the single
    // threshold of 17:00 of D19 §2a). A pre-fill for the wizard, never a default the domain applies on its own.
    public static readonly TimeOnly DefaultEveningFrom = new(18, 0);
    public const int DefaultEveningToMinutes = 22 * 60;

    // A rental is bought and priced in steps of half an hour (DEC-284 D28-E2, K16): it starts and ends on :00 or :30 of the hall's
    // local clock and lasts a whole number of steps, at least one. A request off the grid is REFUSED, never rounded — rounding would
    // change the time and the sum the tenant agreed to.
    public const int StepMinutes = 30;

    // The shortest rental a host can ask for, in whole steps (DEC-284 D28-E2 said «one step»; DEC-379 makes the minimum the host's own setting).
    // 60 is the pre-fill a form offers for a hall that has no terms yet («Мінімум 1 год» on HallRules); a row that existed before the setting was
    // saved with the step, so it keeps refusing exactly what it refused. A day is the ceiling: a longer minimum would make the hall unrentable for a class.
    public const int DefaultMinimumMinutes = 60;
    public const int MaxMinimumMinutes = 24 * 60;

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

    // The evening window [EveningFrom, EveningToMinutes) on the hall's local day: the steps inside it are charged EveningPriceKopecks,
    // the rest HourPriceKopecks. Whole minutes; the window does not cross midnight (the same rule as «Години для оренди», B-2),
    // so To is at most 24:00, and 24:00 is how «до півночі» is said. It lies inside the hours offered on every day that has any.
    public TimeOnly EveningFrom { get; private set; }
    public int EveningToMinutes { get; private set; }

    // «Вихідні — увесь день за вечірнім» (DEC-284 D28-E3): on Saturday and Sunday of the hall's local calendar every step is charged
    // the evening price. No holidays — there is no calendar to consult.
    public bool WeekendAllDayEvening { get; private set; }

    public ConfirmationMode Confirmation { get; private set; }
    public int FreeCancelHours { get; private set; }

    // The shortest window a request may ask for (a whole number of steps, DEC-379). A request shorter than this is REFUSED, never rounded up: the window is
    // the time and the sum the teacher agreed to. Like the price and the free-cancel window it is read when a request is made.
    public int MinimumMinutes { get; private set; }

    // «Свій розклад має пріоритет» (D16-R6, DEC-380). On (the default, and what every row did before the setting): the studio's own class may be put
    // into a window that has been rented out — the rental is the one that gives way. Off: a CONFIRMED rental closes its window to the studio's own
    // classes, which are refused with `schedule.window_rented`. A teacher's own class inside the window they rented is never affected.
    public bool OwnScheduleWins { get; private set; } = true;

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

    // `minimumMinutes` left out is one step — the rule every row had before DEC-379, so a caller that says nothing changes nothing. The 60 a form offers is
    // `DefaultMinimumMinutes`, passed on purpose for a hall that has no terms yet; the two constants answer different questions.
    public static RentalTerms Create(
        TenantId landlordTenantId,
        Guid? hallId,
        long hourPriceKopecks,
        long eveningPriceKopecks,
        TimeOnly eveningFrom,
        int eveningToMinutes,
        bool weekendAllDayEvening,
        ConfirmationMode confirmation,
        int freeCancelHours,
        IEnumerable<Guid> freeForActorIds,
        RentalHours hours,
        bool isRentable,
        DateTimeOffset now,
        int minimumMinutes = StepMinutes,
        bool ownScheduleWins = true)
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
            hourPriceKopecks, eveningPriceKopecks, eveningFrom, eveningToMinutes, weekendAllDayEvening, confirmation, freeCancelHours,
            freeForActorIds, hours, isRentable, now, minimumMinutes, ownScheduleWins);

        return terms;
    }

    // The host's whole form is saved at once, so this replaces every field rather than patching one.
    public void Update(
        long hourPriceKopecks,
        long eveningPriceKopecks,
        TimeOnly eveningFrom,
        int eveningToMinutes,
        bool weekendAllDayEvening,
        ConfirmationMode confirmation,
        int freeCancelHours,
        IEnumerable<Guid> freeForActorIds,
        RentalHours hours,
        bool isRentable,
        DateTimeOffset now,
        int minimumMinutes = StepMinutes,
        bool ownScheduleWins = true)
        => Apply(
            hourPriceKopecks, eveningPriceKopecks, eveningFrom, eveningToMinutes, weekendAllDayEvening, confirmation, freeCancelHours,
            freeForActorIds, hours, isRentable, now, minimumMinutes, ownScheduleWins);

    // DEC-381 — «Для всіх залів простору. Зал може мати свою ціну.» The RULES (confirmation, minimum, free cancellation, the own schedule's priority, the evening window, the
    // weekend option, the hours, «Безкоштовно для») live ONCE, on the studio's row; a hall's own row carries what is the hall's — its two prices and whether it is for rent
    // (the quota counts halls). What applies to a hall is the two put together: the hall's prices and rentability over the studio's rules. The result is a DETACHED value for
    // reading — it is never added to a context, so nothing of it can be saved; the columns a hall row still holds for the rules are not read.
    public static RentalTerms Compose(RentalTerms studio, RentalTerms hall) => new()
    {
        Id = hall.Id,
        TenantId = hall.TenantId,
        HallId = hall.HallId,
        HourPriceKopecks = hall.HourPriceKopecks,
        EveningPriceKopecks = hall.EveningPriceKopecks,
        IsRentable = hall.IsRentable,
        RentableSince = hall.RentableSince,
        // The later of the two: a change of a rule on the studio's row is a change of what applies to the hall.
        UpdatedAt = hall.UpdatedAt > studio.UpdatedAt ? hall.UpdatedAt : studio.UpdatedAt,
        EveningFrom = studio.EveningFrom,
        EveningToMinutes = studio.EveningToMinutes,
        WeekendAllDayEvening = studio.WeekendAllDayEvening,
        Confirmation = studio.Confirmation,
        FreeCancelHours = studio.FreeCancelHours,
        MinimumMinutes = studio.MinimumMinutes,
        OwnScheduleWins = studio.OwnScheduleWins,
        Hours = studio.Hours,
        _freeFor = [.. studio._freeFor],
    };

    // DEC-381 — a hall with no row of its own follows the studio's row for the rules and the prices, and is NOT for rent: a studio's row never makes a hall rentable.
    // It keeps the studio row's identity (no hall): the answer says which row ANSWERED, and that was not a row of the hall's own.
    public static RentalTerms ForAHallWithoutARow(RentalTerms studio)
    {
        var terms = Compose(studio, studio);
        terms.IsRentable = false;
        terms.RentableSince = null;
        return terms;
    }

    public bool IsFreeFor(Guid teacherActorId) => _freeFor.Contains(teacherActorId);

    // Cancelling AT the boundary is still free: "earlier than 24 h before the start" would otherwise leave
    // the exact instant undefined for a teacher who cancels on the minute.
    public bool IsFreeToCancel(DateTimeOffset classStartUtc, DateTimeOffset cancelledAtUtc)
        => IsCancellationFree(FreeCancelHours, classStartUtc, cancelledAtUtc);

    // The rule on a bare number: a rental applies the window it SNAPSHOT at the request (DEC-362 B-4), not the terms in force now.
    public static bool IsCancellationFree(int freeCancelHours, DateTimeOffset classStartUtc, DateTimeOffset cancelledAtUtc)
        => cancelledAtUtc <= classStartUtc - TimeSpan.FromHours(freeCancelHours);

    // The rent for the window [startUtc, endUtc), in kopecks. Each minute is charged at the tariff in force on the hall's LOCAL clock:
    // the evening rate inside [EveningFrom, EveningTo), or all day on Saturday and Sunday when WeekendAllDayEvening is on, the hour
    // rate otherwise. The clock is the hall's because the evening is a wall-clock window, and pricing it in UTC would shift it by the
    // studio's offset, and by an hour twice a year. The sum is rounded ONCE, half up, at the end.
    //
    // This is the rental STEP price (DEC-284 D28-E2: each half hour at the tariff of its hour) for every window a request can carry
    // now: a new request lies on the :00/:30 grid (EnsureOnStep, asked when it is made) and so does an evening, so a minute and its
    // step are always in the same tariff, and the minutes sum to half the step rates (sum of minute rates / 60 = sum of step rates / 2).
    // It does NOT ask for the grid itself, on purpose: a request left Pending off the grid before the rule existed must still be
    // confirmable (owner 2026-10-18 — the grid binds new requests only), and an old row's evening may sit off it. Those are priced
    // exactly by the minute, which is what they were priced by before.
    public long PriceOf(DateTimeOffset startUtc, DateTimeOffset endUtc, TimeZoneInfo hallTimeZone)
    {
        if (endUtc <= startUtc)
            throw new InvalidOperationException("rental_terms.window_empty");

        long minuteRatesSum = 0;
        var fromMinutes = EveningFrom.Hour * 60 + EveningFrom.Minute;

        for (var minute = startUtc; minute < endUtc; minute = minute.AddMinutes(1))
        {
            var local = TimeZoneInfo.ConvertTime(minute, hallTimeZone);
            var minuteOfDay = local.Hour * 60 + local.Minute;
            var isWeekendAllDay = WeekendAllDayEvening && (local.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday);
            var isEvening = isWeekendAllDay || (minuteOfDay >= fromMinutes && minuteOfDay < EveningToMinutes);

            minuteRatesSum += isEvening ? EveningPriceKopecks : HourPriceKopecks;
        }

        return (minuteRatesSum + 30) / 60;
    }

    // Refuses a window that does not start and end on :00 or :30 of the hall's local clock, or is shorter than one step. The grid is
    // the LOCAL one: in UTC+2 or +3 it is the same minutes, but a zone with a quarter-hour offset would shift a UTC grid off the
    // wall clock. The window is judged as asked — a start of 18:00:30 is off the grid, not rounded to 18:00.
    public static void EnsureOnStep(DateTimeOffset startUtc, DateTimeOffset endUtc, TimeZoneInfo hallTimeZone)
    {
        if (!IsOnStep(startUtc, hallTimeZone) || !IsOnStep(endUtc, hallTimeZone) || endUtc - startUtc < TimeSpan.FromMinutes(StepMinutes))
            throw new InvalidOperationException("hall_rental.window_not_on_step");
    }

    private static bool IsOnStep(DateTimeOffset instant, TimeZoneInfo zone)
    {
        return TimeZoneInfo.ConvertTime(instant, zone).TimeOfDay.Ticks % TimeSpan.FromMinutes(StepMinutes).Ticks == 0;
    }

    // The evening a form should OFFER for these hours: the default window [18:00, 22:00) clipped to what EVERY open day allows, because `EnsureEveningWindow` refuses an
    // evening that sticks out of the hours of any open day (`rental_terms.evening_outside_rental_hours`) — «Будні 9–21» cannot carry an evening that runs to 22:00. The
    // bounds are moved INWARD onto the 30-minute grid the rental is priced on. `null` when nothing fits (no open day, or the open days leave no half-hour inside the
    // evening) — the caller says so instead of offering a window the domain would refuse. Pure: nothing is stored here.
    public static (TimeOnly From, int ToMinutes)? EveningWindowWithin(RentalHours hours)
    {
        var from = DefaultEveningFrom.Hour * 60 + DefaultEveningFrom.Minute;
        var to = DefaultEveningToMinutes;
        var anyOpenDay = false;

        foreach (var day in Enum.GetValues<DayOfWeek>())
        {
            if (hours.SpanOf(day) is not { } span)
                continue;

            anyOpenDay = true;
            from = Math.Max(from, span.FromMinutes);
            to = Math.Min(to, span.ToMinutes);
        }

        if (!anyOpenDay)
            return null;

        from = (from + StepMinutes - 1) / StepMinutes * StepMinutes;
        to = to / StepMinutes * StepMinutes;

        return to > from ? (new TimeOnly(from / 60, from % 60), to) : null;
    }

    // From before To on the same day, To at most 24:00 (so a window across midnight cannot be written), and the window inside the
    // hours offered on every day that offers any: a window sticking out of a day's hours is an error, not a silent clip. A studio
    // that has stated no hours has no day to check against.
    private static void EnsureEveningWindow(TimeOnly eveningFrom, int eveningToMinutes, RentalHours hours, bool againstOpenDays)
    {
        var fromMinutes = eveningFrom.Hour * 60 + eveningFrom.Minute;

        if (eveningToMinutes > RentalHours.MinutesInDay || eveningToMinutes <= fromMinutes)
            throw new InvalidOperationException("rental_terms.evening_window_invalid");

        if (!againstOpenDays)
            return;

        // Steps are classified by their start, so an evening that begins or ends between two steps would be priced differently from what the
        // host set (18:15 would make the 18:00 step a day step). The bounds sit on the same grid as the rental.
        if (fromMinutes % StepMinutes != 0 || eveningToMinutes % StepMinutes != 0)
            throw new InvalidOperationException("rental_terms.evening_window_invalid");

        foreach (var day in Enum.GetValues<DayOfWeek>())
        {
            if (hours.SpanOf(day) is { } span && (fromMinutes < span.FromMinutes || eveningToMinutes > span.ToMinutes))
                throw new InvalidOperationException("rental_terms.evening_outside_rental_hours");
        }
    }

    private void Apply(
        long hourPriceKopecks,
        long eveningPriceKopecks,
        TimeOnly eveningFrom,
        int eveningToMinutes,
        bool weekendAllDayEvening,
        ConfirmationMode confirmation,
        int freeCancelHours,
        IEnumerable<Guid> freeForActorIds,
        RentalHours hours,
        bool isRentable,
        DateTimeOffset now,
        int minimumMinutes,
        bool ownScheduleWins)
    {
        if (hourPriceKopecks < 0 || eveningPriceKopecks < 0)
            throw new InvalidOperationException("rental_terms.price_negative");

        // A hall offered for rent must say what it costs; a zero is a free hall, which is stated by listing
        // teachers or by a lease rate, not by an unpriced rentable hall that would raise no charge.
        if (isRentable && hourPriceKopecks == 0)
            throw new InvalidOperationException("rental_terms.rentable_needs_hour_price");

        if (eveningFrom.Ticks % TimeSpan.TicksPerMinute != 0)
            throw new InvalidOperationException("rental_terms.evening_from_invalid");

        // A row from before the window existed carries an evening that runs to midnight whatever its hours are (it was harmless: the old
        // rule only said "from"). Such a row stays savable for an unrelated edit — a price, a cancellation window — and is checked the moment
        // the host touches the evening or the hours, which is when the two can disagree.
        EnsureEveningWindow(eveningFrom, eveningToMinutes, hours, againstOpenDays: EveningFrom != eveningFrom || EveningToMinutes != eveningToMinutes || Hours != hours);

        if (!Enum.IsDefined(confirmation))
            throw new InvalidOperationException("rental_terms.confirmation_invalid");

        if (freeCancelHours is < 0 or > MaxFreeCancelHours)
            throw new InvalidOperationException("rental_terms.free_cancel_hours_out_of_range");

        if (minimumMinutes is < StepMinutes or > MaxMinimumMinutes || minimumMinutes % StepMinutes != 0)
            throw new InvalidOperationException("rental_terms.minimum_invalid");

        var freeFor = freeForActorIds.Distinct().ToList();
        if (freeFor.Contains(Guid.Empty))
            throw new InvalidOperationException("rental_terms.free_for_actor_invalid");
        if (freeFor.Count > MaxFreeForTeachers)
            throw new InvalidOperationException("rental_terms.free_for_too_many");

        HourPriceKopecks = hourPriceKopecks;
        EveningPriceKopecks = eveningPriceKopecks;
        EveningFrom = eveningFrom;
        EveningToMinutes = eveningToMinutes;
        WeekendAllDayEvening = weekendAllDayEvening;
        Confirmation = confirmation;
        FreeCancelHours = freeCancelHours;
        MinimumMinutes = minimumMinutes;
        OwnScheduleWins = ownScheduleWins;
        _freeFor = freeFor;
        Hours = hours;
        var becameRentable = isRentable && RentableSince is null;
        RentableSince = isRentable ? RentableSince ?? now : null;
        IsRentable = isRentable;
        UpdatedAt = now;

        _domainEvents.Add(new RentalTermsSet(Id, TenantId, HallId, IsRentable, now, becameRentable));
    }
}
