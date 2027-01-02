// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Monetary;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Integrations;

namespace FlowOS.Web.Scheduling;

// Step 1 «Тип» (D13-W5, owner Q5/CR-1): a single choice among three — an underlined segment, persisted by NAME
// (ScheduleSlot.EventType is a string, not an ordinal), so a new value may be added without renumbering.
public enum EventType
{
    Class = 0,
    Masterclass = 1,
    Individual = 2,
}

// Step 3 «Формат» (DEC-196): an underlined segment. «Онлайн + офлайн» (Hybrid) is drawn per canon even though its
// domain slice (#7308) is not built yet — the wizard holds the choice; the save-time mapping to ClassFormat is S5's.
public enum EventFormat
{
    Offline = 0,
    Online = 1,
    Hybrid = 2,
}

// Step 3 «Місце» (D16-W2), shown for a format that includes offline: a space's own hall, or somewhere else.
public enum EventPlace
{
    InStudio = 0,
    Elsewhere = 1,
}

// Who organises the class (D21-O2, #7431), chosen on step 1: the studio's own space, or the teacher personally («особисто»). A foreign studio is a
// request and arrives with its own slice. Not persisted by ordinal anywhere — the wizard holds it and maps it at save — but written out like an enum that is.
public enum EventOrganiser
{
    OwnSpace = 0,
    Self = 1,
    // A studio the teacher ASKS to host her class (D21-O3): she is the teacher and the class is hers, the studio assigns the hall when it confirms (DEC-373).
    RequestStudio = 2,
}

// Step 4 «Перше заняття» for «особисто» (board EventPayTerms, D21-P2): four quick choices that all become the one TrialOffer the slot stores. «Своя» is a percent the teacher
// types; «−50%» is the same offer as a typed 50, kept as its own choice because the board draws it. Held by the wizard only, never persisted by ordinal.
public enum EventTrial
{
    Full = 0,
    Free = 1,
    Half = 2,
    Custom = 3,
}

// D52-G1 «До» — how far the chosen weekdays repeat. Held by the wizard only (never persisted by ordinal), written out like an enum that is.
public enum EventRepeatSpan
{
    // One class, on the first of the chosen weekdays — or just the days tapped in the calendar.
    Once = 0,
    Weeks4 = 1,
    Weeks6 = 2,
    Months3 = 3,
    // «Дата…» — up to a last day tapped in the calendar.
    UntilDate = 4,
}

// What a step refuses to move past (D45): one value per rule, so the screen can put each message under its own field.
public enum WhenError
{
    StartInPast,
    // D52-G1 — every day was taken off the calendar, so there is no class to create.
    NoDay,
    // D52-G1 — more days than a series can hold (CreateSlotSeriesHandler.MaxOccurrences).
    TooManyDays,
}

public enum WhatError
{
    TitleRequired,
    // Added only by the final publish pass, never by ValidateWhat: a draft may be saved with no discipline, but «Створити»
    // needs one (the create path's EnsureCompleteToOpen). So step 1 is left freely; publish is what refuses.
    DisciplineRequired,
}

public enum WhereError
{
    AddressRequired,
    HallRequired,
    // Named «LinkRequired», not «MeetingLinkRequired», on purpose: MeetingLinkLeakGuardTests flags any public
    // member NAMED for the link, and an error code carries none — the rename keeps this enum off the leak allowlist.
    LinkRequired,
}

public enum WhoError
{
    TeacherRequired,
    SeatsInvalid,
    PriceNegative,
    TrialPercentInvalid,
    SeatsBelowBooked,
    MinBookingsInvalid,
}

// #7317 — the state of the event wizard. It grows one step at a time: each step moves the fields it touches here from the flat form, and the rules that
// decide whether a step may be left live here too, so they are tested without a page. Times are the STUDIO's wall clock (StudioTime), never UTC: the
// caller hands in "now" in that frame, and converts to an instant at the one place the class is saved.
public sealed partial class EventWizardModel
{
    public static readonly IReadOnlyList<int> DurationChoices = [45, 60, 75, 90];

    public const int DefaultDurationMinutes = 60;

    // The wizard's last step, «Перевірка» (the host's StepCount).
    public const int ReviewStep = 5;
    public const int MaxSeriesCount = CreateSlotSeriesHandler.MaxOccurrences;

    // The longest title the Web layer offers to type; the domain enforces its own bound on save.
    public const int TitleMaxLength = 120;

    // Step 1 «Що за заняття». Організатор (#7431) and Обкладинка arrive in later slices; this slice holds the type, the
    // name, the optional description, the optional «що взяти з собою» and — the interim single-part «Складники практики» —
    // one Discipline (owner, 2026-10-19). The part's who/minutes are the class's «Веде»/duration, not held here; «+ Додати
    // частину» and a parts list arrive with the parts domain (DEC-229 item 3, #7345). The create command takes this one
    // Discipline, which is what makes «Створити» reachable (EnsureCompleteToOpen requires a non-empty discipline).
    private EventType _type = EventType.Class;
    // «Індивідуальне» is one seat (owner Q5), enforced on the SETTER so the invariant holds however the type is set — the
    // UI, a later slice, a test — not only through a method a caller could bypass (code review #7317 S4b).
    public EventType Type
    {
        get => _type;
        set
        {
            _type = value;
            if (value == EventType.Individual)
                Seats = 1;
        }
    }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string BringWhat { get; set; } = string.Empty;

    // The single part's discipline (taxonomy slug). Empty is legal for a DRAFT; «Створити» (publish) requires it, checked
    // in the final pass — not in ValidateWhat, so a half-filled class can still be left for the next step and saved as a draft.
    public string Discipline { get; set; } = string.Empty;

    // Step 3 «Де». The «Обрати на мапі» picker and the D17 online-quota panel arrive in a later slice; this slice holds the
    // format, the place, the chosen hall (У просторі), the off-site address and the online meeting link.
    public EventFormat Format { get; set; } = EventFormat.Offline;
    public EventPlace Place { get; set; } = EventPlace.InStudio;

    // The organiser (D21-O2). «Особисто» is a class of the teacher alone: no studio, so no studio hall and no roster to lead it — the teacher leads it herself.
    // Set through SetOrganiser, which clears what belongs to the studio, so the model never holds a hall for a class that has none.
    public EventOrganiser Organiser { get; private set; } = EventOrganiser.OwnSpace;

    public bool IsSelf => Organiser == EventOrganiser.Self;

    // A class the teacher asks a studio to host: no hall of hers, no roster to lead it, one class in one window — the studio answers it (confirms with a hall, or declines).
    public bool IsRequest => Organiser == EventOrganiser.RequestStudio;

    // The two modes where the teacher leads her own class and a studio's roster, hall and policies are not hers to set: the personal class and the request.
    public bool IsPersonal => IsSelf || IsRequest;

    // #10828 layer 7f-3b (boards EventWhoRequest, EventWhoRequestStudio) — the session request this class answers: «Створити заняття» on a request opens the wizard with it. Publishing links the class to the request and, for an individual session, books the person who asked; step 4 names them in a fixed «Для кого» row.
    public Guid? AnsweredRequestId { get; private set; }
    public PlatformActorId? RequestStudent { get; private set; }
    public string RequestStudentName { get; private set; } = string.Empty;

    // #13334 — the organiser is left as it is: a teacher with a studio answers in a hall of that studio (the default organiser), and the host makes a teacher with no studio
    // personal (#11693). Forcing «Особисто» here sent the first of them to «Знайти зал» in a studio she has.
    public void Answer(Guid requestId) => AnsweredRequestId = requestId;

    // The person who asked, once the page has checked that the request is this teacher's and names them; a request that does not is linked and books nobody.
    public void NameRequestStudent(PlatformActorId student, string name)
    {
        RequestStudent = student;
        RequestStudentName = name;
    }

    // Booked on publish only for an individual session: a group request is answered by a class anyone may book.
    public PlatformActorId? BookedOnPublish => IsIndividual && AnsweredRequestId is not null ? RequestStudent : null;

    public Guid? RequestedStudioId { get; private set; }
    public string RequestedStudioName { get; private set; } = string.Empty;

    // Choosing a studio to ask: the organiser becomes the request, a series is not a request (the studio confirms one class), and a different studio replaces the first.
    public void SetRequestedStudio(Guid studioTenantId, string studioName)
    {
        SetOrganiser(EventOrganiser.RequestStudio);
        RequestedStudioId = studioTenantId;
        RequestedStudioName = studioName;
        ResetDays();
    }

    // «Особисто» in a RENTED hall (D21-O4): the studio and the hall of a rental the teacher holds. Both or neither; only meaningful for the personal organiser, and the
    // hall is the studio's own — never one of the teacher's studio roster, which is why it is not HallId.
    public Guid? RentalStudioId { get; private set; }
    public Guid? RentalHallId { get; private set; }

    public void SetRental(Guid studioTenantId, Guid hallId)
    {
        RentalStudioId = studioTenantId;
        RentalHallId = hallId;
    }

    public void ClearRental()
    {
        RentalStudioId = null;
        RentalHallId = null;
    }

    // The payment terms of a PERSONAL class (D21-P1/P2, board EventPayTerms): when the person pays, and the first-lesson offer. A studio's class takes the studio's own rules
    // (its payment timing policy, the studio trial policy), so these are read only for «особисто» — TermsForSave is null for the studio.
    public PaymentTiming PayTiming { get; set; } = PaymentTiming.OnSite;

    public EventTrial Trial { get; set; } = EventTrial.Full;

    // #9410 — set once the person picks a first-lesson value themselves; until then the studio's trial policy owns the starting value (StudioTrialStart).
    public bool TrialTouched { get; set; }

    // The percent of «Своя»; empty until the person types it, and a chosen «Своя» without a valid one stops step 4.
    public int? CustomTrialPercent { get; set; }

    public TrialOffer TrialOffer => Trial switch
    {
        EventTrial.Free => TrialOffer.Free,
        EventTrial.Half => TrialOffer.OfPercent(50),
        EventTrial.Custom when CustomTrialPercent is >= 1 and <= 99 => TrialOffer.OfPercent((byte)CustomTrialPercent.Value),
        _ => TrialOffer.None,
    };

    // A discount needs a price to take it from: a free class carries no offer whatever the control last said (the domain refuses one: scheduling.discount_on_free_class).
    public PaymentTerms? TermsForSave() => IsPersonal ? PaymentTerms.Create(PayTiming, Price > 0 ? TrialOffer : TrialOffer.None) : null;

    // #7673 (D49-D12, D52-X10; boards EventPayTermsConfidential, EventPayLockedConfidential) — the leader's switch «Конфіденційне заняття». Offered only for «особисто»: the class of a teacher whose data it is (R2); a studio's class, a
    // hall's rental or a request has no such row. Once anyone has booked a confidential class it stays so (R5) — the same lock the payment terms have, stated by the count the page already holds; the handler is the authority.
    public bool Confidential { get; set; }

    public bool ConfidentialLocked => IsEditing && Confidential && BookedCount > 0;

    public bool ConfidentialForCreate => IsSelf && Confidential;

    public bool? ConfidentialForEdit => IsSelf ? Confidential : null;

    // #7671 (boards EventWho, EventWhoAudience, DeskWizAudience) — «Для кого»: the audiences of this class. A request to a studio has no such row (the hosted class is built from the request, which holds none), so it sends nothing.
    public IReadOnlyList<string> Audiences { get; set; } = [];

    public IReadOnlyList<string>? AudiencesForSave => IsRequest ? null : Audiences;

    public Guid? HallId { get; set; }
    // The chosen hall's capacity travels with its id so the seat ceiling is a MODEL bound every path sees — the stepper,
    // a progress-jump and the save — not a UI-only clamp that holds solely while step 4 is on screen (code review #7317 S4a).
    public int? HallCapacity { get; set; }
    public string Address { get; set; } = string.Empty;
    public string MeetingLink { get; set; } = string.Empty;

    // DEC-406 (#10259) — the link of an online class comes from the person («Своє посилання», the field above) or from Google («Google Meet»: no field,
    // the class is saved as a draft and FlowOS asks Google for the link). The page sets what is offered; the person's own pick is kept here, and
    // while they have not picked, Meet is the default when it is available (owner, 2026-11-14) and the pasted link when it is not.
    public GoogleMeetChoice GoogleMeet { get; set; } = GoogleMeetChoice.Hidden;
    public bool? MeetPicked { get; set; }

    // Offered for a single online or hybrid class being created; a series keeps the pasted link (one class, one Meet), and an existing class never
    // shows its link (DEC-163).
    public bool GoogleMeetOffered => GoogleMeet != GoogleMeetChoice.Hidden && IsOnline && !IsEditing && !IsSeries;

    // What the save does: ask Google for the link, instead of taking a pasted one. Never together with Zoom: one class, one link.
    public bool UsesGoogleMeet => GoogleMeetOffered && GoogleMeet == GoogleMeetChoice.Available && (MeetPicked ?? true) && ZoomPicked != true;

    // Zoom Z1 (#10373, DEC-410) — «Zoom» is the third way to give the link: the meeting is made in the person's own Zoom when the class is saved. Unlike Meet it is never the default
    // (the person picks it), and a series keeps the pasted link. The page sets what is offered; the wizard step sets the pick (layer 4).
    public ZoomChoice Zoom { get; set; } = ZoomChoice.Hidden;
    public bool? ZoomPicked { get; set; }

    // «Особисті посилання учням» (board EventWhereOnlineZoom): on by default for a paid Zoom, per class, no global setting; a free Zoom cannot (EventWhereOnlineZoomBasic). The save keeps the answer
    // for Z2 (#10374), which registers each booked student; until then it changes nothing but this row.
    public bool ZoomPersonalLinks { get; set; } = true;

    public bool ZoomCanOfferPersonalLinks => UsesZoom && Zoom == ZoomChoice.AvailableLicensed;

    public bool UsesPersonalLinks => ZoomCanOfferPersonalLinks && ZoomPersonalLinks;

    public bool ZoomOffered => Zoom != ZoomChoice.Hidden && IsOnline && !IsEditing && !IsSeries;

    public bool UsesZoom => ZoomOffered && Zoom is ZoomChoice.AvailableBasic or ZoomChoice.AvailableLicensed && ZoomPicked == true;

    public bool IsOffline => Format is EventFormat.Offline or EventFormat.Hybrid;
    public bool IsOnline => Format is EventFormat.Online or EventFormat.Hybrid;

    // «Індивідуальне» is a one-on-one class: exactly one seat, and step 4 hides the «Місць» control for it (owner Q5).
    public bool IsIndividual => Type == EventType.Individual;

    // #11235 (owner 2026-11-22, #11190), corrected by #11986 (owner 2026-12-02) — the trial price is for an ordinary group class, one-off or
    // recurring (several days chosen now, or a class that already belongs to a series): not an individual, not a masterclass. What the wizard
    // shows about a trial must ask this, as the booking does (TrialEligibilityLookup.IsRegularClass; #12055 found this one still on the old rule).
    public bool TrialPriceApplies => Type == EventType.Class;

    // Step 4 «Хто й скільки». The teacher «Веде», the seats and the price; the memberships, the trial/queue switches and the
    // person/space payment blocks arrive in later slices. Seats default to the chosen hall's capacity (set by the host and
    // capped by the stepper); price is in UAH wall value — 0 is a free class, converted to kopecks at save (S5).
    public Guid? InstructorId { get; set; }
    // Seats never go below the minimum of «Скасувати, якщо мало записів» (D52-B1): the minimum follows them down, on every path that sets them.
    public int Seats
    {
        get => _seats;
        set
        {
            _seats = value;
            if (value < 1)
                return;

            // A minimum that came from the space's default is the wish: it rises again when a larger hall's seats arrive after it.
            if (_minBookingsWish is { } wish)
                _minBookings = Math.Clamp(wish, 1, value);
            else if (_minBookings > value)
                _minBookings = value;
        }
    }

    private int _seats = 1;

    // #14115 (owner, 2027-01-02) — a group class created on one screen starts with 10 seats: 1 left untouched would close the class after its first student.
    public const int OneScreenSeats = 10;

    // #14115 — a typed seat count. What is not a whole number is 0, which ValidateWho refuses under the field: it is never silently turned into a count the person did not type.
    public static int ParseSeats(string? text) => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seats) ? seats : 0;

    // The exponent a number input can emit is allowed ("1e3" is 1000), so a real figure is not silently read as 0; an empty or non-numeric value is a free class (QA review #8062).
    public static decimal ParsePrice(string? text) => decimal.TryParse(text, NumberStyles.Number | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out var price) ? price : 0m;

    // #14115 — the class the one-screen form can show whole: the person's own, on one day, in one part, with seats to fill, online or at an address. A class that has become more than that
    // (a series, a rented hall, a format with both parts) stays in the five steps, so a value the form cannot draw is never hidden from the person who chose it.
    public bool FitsOneScreen => IsSelf && !IsEditing && AnsweredRequestId is null && !IsSeries && !HasParts && !IsIndividual
        && (Format == EventFormat.Online || (Format == EventFormat.Offline && Place == EventPlace.Elsewhere));

    // D52-B1 (#10300), D52-X104 (#13155) — «Якщо записів мало» is one of three: nothing (the default), the reminder or the cancel rule. The minimum is 1…Seats in both;
    // the cancel rule adds the hours, one of MinBookingsRule.AllowedHours (default 3). The reminder goes at the space's own hours, which the page reads, not the class.
    public LowAttendanceMode LowAttendance { get; set; }

    // The cancel rule's own switch, as the callers before the reminder knew it: setting it is choosing «Скасувати» or «Нічого».
    public bool MinBookingsOn
    {
        get => LowAttendance == LowAttendanceMode.Cancel;
        set => LowAttendance = value ? LowAttendanceMode.Cancel : LowAttendanceMode.Nothing;
    }

    // Set by the person (stepper, a loaded class) it is theirs and no longer follows the seats up; only the default's wish does.
    public int MinBookings
    {
        get => _minBookings;
        set
        {
            _minBookings = value;
            _minBookingsWish = null;
        }
    }

    private int _minBookings = 1;
    private int? _minBookingsWish;

    public int MinBookingsHours { get; set; } = MinBookingsRule.DefaultHoursBefore;

    public MinBookingsRule? MinBookingsForSave => MinBookingsOn ? new MinBookingsRule(MinBookings, MinBookingsHours) : null;

    public int? RemindBelowForSave => LowAttendance == LowAttendanceMode.Remind ? MinBookings : null;

    // A new class opens with the space's rule: switched on, the minimum held to the seats the class has.
    public void ApplyMinBookingsDefault(MinBookingsRule rule)
    {
        MinBookingsOn = true;
        _minBookingsWish = rule.MinBookings;
        _minBookings = Math.Clamp(rule.MinBookings, 1, Math.Max(1, Seats));
        MinBookingsHours = MinBookingsRule.AllowedHours.Contains(rule.HoursBefore) ? rule.HoursBefore : MinBookingsRule.DefaultHoursBefore;
    }

    // A new class opens with the space's reminder: «Нагадати», the minimum held to the seats the class has.
    public void ApplyRemindDefault(int remindBelow)
    {
        LowAttendance = LowAttendanceMode.Remind;
        _minBookingsWish = remindBelow;
        _minBookings = Math.Clamp(remindBelow, 1, Math.Max(1, Seats));
    }

    // The choice of an existing class: its stored cancel rule, its reminder, or nothing.
    private void ReadMinBookings(int? count, int? hours, int? remindBelow)
    {
        LowAttendance = remindBelow is not null ? LowAttendanceMode.Remind
            : count is not null && hours is not null ? LowAttendanceMode.Cancel
            : LowAttendanceMode.Nothing;
        if ((remindBelow ?? count) is { } stored)
            MinBookings = Math.Clamp(stored, 1, Math.Max(1, Seats));
        MinBookingsHours = hours is { } storedHours && MinBookingsRule.AllowedHours.Contains(storedHours) ? storedHours : MinBookingsRule.DefaultHoursBefore;
    }
    public decimal Price { get; set; }

    public DateOnly Date { get; set; }
    public TimeOnly Start { get; set; }
    // A class of several parts is as long as their sum, and only the parts change it (D52-E6): a set is then ignored.
    public int DurationMinutes
    {
        get => HasParts ? _firstPartMinutes + _moreParts.Sum(part => part.Minutes) : _durationMinutes;
        set => _durationMinutes = value;
    }

    private int _durationMinutes = DefaultDurationMinutes;

    // D52-G1 — the days of the class are PICKED, not derived from a rule on save: the weekdays and «До» draw a first set on the calendar, a tap adds or takes off ONE day over it,
    // and what is left is the list the create command receives. The model never holds a «frequency» or a count any more.
    private readonly SortedSet<DayOfWeek> _weekdays = [];
    private readonly SortedSet<DateOnly> _added = [];
    private readonly SortedSet<DateOnly> _removed = [];
    private IReadOnlyList<DateOnly> _days = [];

    public EventRepeatSpan Span { get; private set; } = EventRepeatSpan.Once;
    public DateOnly? UntilDate { get; private set; }

    // Days tapped on over the rule / off it — what the counter line names («25 лист. знято, 7 лист. додано»).
    public IReadOnlySet<DateOnly> AddedDays => _added;
    public IReadOnlySet<DateOnly> RemovedDays => _removed;

    // True once the person has touched the weekdays, «До» or the calendar. Until then the class is the one on `Date` (the day the form opened on, or the class being edited) —
    // so a form that is only filled in and saved still makes a class, and the first tap replaces that default rather than adding to it.
    public bool DaysTouched { get; private set; }

    // «Дата…» is waiting for its tap: the next day tapped in the calendar is the LAST day of the series, not a class day.
    public bool PickingUntil { get; private set; }

    // The class days as of the last ApplyDays, earliest first; the single `Date` when nothing was touched.
    public IReadOnlyList<DateOnly> Days => DaysTouched ? _days : [Date];

    public bool IsSeries => Days.Count > 1;

    // D52-G1a (owner 22.11) — a weekday pill is lit when a class day falls on that weekday, whether the rule drew it or a tap added it. The single day the form opened on is only a default and lights nothing: a pill tapped
    // while lit takes its weekday off, and that would take away the very day the person meant to repeat weekly.
    public bool IsWeekdayLit(DayOfWeek day) => DaysTouched && _days.Any(d => d.DayOfWeek == day);

    // A tap on a lit pill takes that weekday off whole (what the rule drew and what was added by hand); a tap on an unlit one adds it, and forgets the days of that weekday that were taken off, so a weekday whose every day
    // was tapped off lights again instead of leaving a dead pill. Works on the days as of the last ApplyDays, which the picker calls after every change.
    public void ToggleWeekday(DayOfWeek day)
    {
        if (IsWeekdayLit(day))
        {
            _weekdays.Remove(day);
            _added.RemoveWhere(d => d.DayOfWeek == day);
            _removed.RemoveWhere(d => d.DayOfWeek == day);
        }
        else
        {
            _weekdays.Add(day);
            _removed.RemoveWhere(d => d.DayOfWeek == day);
        }

        DaysTouched = true;
    }

    public void SetSpan(EventRepeatSpan span)
    {
        Span = span;
        PickingUntil = span == EventRepeatSpan.UntilDate;
    }

    // A tap on a day of the calendar: with «Дата…» waiting it sets the last day; otherwise it adds the day, or takes it off, over the rule. A past day is not a class day.
    public void TapDay(DateOnly day, DateOnly today)
    {
        if (day < today)
            return;

        if (PickingUntil)
        {
            DaysTouched = true;
            UntilDate = day;
            PickingUntil = false;
            return;
        }

        // The class marked from the start is only the default: the first tap REPLACES it (a tap on another day is that day alone; a tap on the marked day takes it off),
        // so asking for one class on Friday does not leave today's class beside it.
        if (!DaysTouched)
        {
            DaysTouched = true;
            if (day != Date)
                _added.Add(day);
            return;
        }

        var current = RuleDays(today);
        var marked = (current.Contains(day) && !_removed.Contains(day)) || _added.Contains(day);
        if (marked)
        {
            _added.Remove(day);
            if (current.Contains(day))
                _removed.Add(day);
        }
        else
        {
            _removed.Remove(day);
            if (!current.Contains(day))
                _added.Add(day);
        }
    }

    // Recomputes the class days from the rule and the taps and moves `Date` (and so the start every other step reads) to the first of them.
    public void ApplyDays(DateOnly today)
    {
        var days = new SortedSet<DateOnly>(RuleDays(today).Where(d => !_removed.Contains(d)));
        foreach (var added in _added.Where(d => d >= today))
            days.Add(added);

        _days = [.. days];
        if (DaysTouched && _days.Count > 0)
            Date = _days[0];
    }

    // The days the weekdays and «До» draw, from today: «Один раз» is the first chosen weekday on or after today; a span runs to its end, the last day included.
    private SortedSet<DateOnly> RuleDays(DateOnly today)
    {
        var days = new SortedSet<DateOnly>();
        if (_weekdays.Count == 0)
            return days;

        var end = Span switch
        {
            EventRepeatSpan.Weeks4 => today.AddDays(28),
            EventRepeatSpan.Weeks6 => today.AddDays(42),
            EventRepeatSpan.Months3 => today.AddMonths(3),
            EventRepeatSpan.UntilDate => UntilDate ?? today.AddDays(-1),
            _ => today,
        };

        if (Span == EventRepeatSpan.Once)
        {
            for (var d = today; d <= today.AddDays(6); d = d.AddDays(1))
            {
                if (_weekdays.Contains(d.DayOfWeek))
                {
                    days.Add(d);
                    break;
                }
            }

            return days;
        }

        for (var d = today; d <= end; d = d.AddDays(1))
        {
            if (_weekdays.Contains(d.DayOfWeek))
                days.Add(d);
        }

        return days;
    }

    // Back to «the class on Date»: no weekdays, no span, no taps.
    public void ResetDays()
    {
        _weekdays.Clear();
        _added.Clear();
        _removed.Clear();
        _days = [];
        Span = EventRepeatSpan.Once;
        UntilDate = null;
        PickingUntil = false;
        DaysTouched = false;
    }

    // The days of the class set by hand — a model built for a test or a restored draft, with no weekdays and no span.
    public void SetPickedDays(IEnumerable<DateOnly> days, DateOnly today)
    {
        ResetDays();
        foreach (var day in days)
            _added.Add(day);
        DaysTouched = true;
        ApplyDays(today);
    }

    public DateTime StartLocal => Date.ToDateTime(Start);

    // The start of every class of the series on the studio's wall clock — one time of day for all of them (D52-G1).
    public IReadOnlyList<DateTime> StartsLocal => [.. Days.Select(d => d.ToDateTime(Start))];

    public DateTime EndLocal => StartLocal.AddMinutes(DurationMinutes);

    public TimeOnly EndTime => TimeOnly.FromDateTime(EndLocal);

    public bool EndsNextDay => DateOnly.FromDateTime(EndLocal) != Date;

    // True when the model describes an existing class. Its format is then fixed (INV-SCH-011), its link is not held here, and a start that has not been
    // moved is not «in the past» even if the class has begun (a title or a description may still be corrected).
    public bool IsEditing { get; private init; }

    // #7317 E3 — set only for a class that belongs to a series: how many LATER classes of it an edit for «this and the following» would reach (0 = it is the last one,
    // so there is nothing to ask). Null = not a series class. A series class cannot be retyped, so the «Тип» control is locked for it.
    public int? FollowingInSeries { get; private init; }

    // #8251 (EditOverviewFeed) — «Показувати в стрічці простору»: what the switch on the edit overview says, and what the class had when it was opened, so the save sends the change only when there is one.
    public bool IncludeInPublicFeed { get; set; } = true;

    public bool OriginalIncludeInPublicFeed { get; private init; } = true;

    // #9039 (board EventSeatsBelowBooked) — how many people are booked into the class being edited, and the seats it was opened with. Seats below that count are refused by the domain
    // (scheduling.capacity_below_booked); the step says so at the field first. Only a CHANGE is judged, as the domain judges it: a class already over its seats may still be edited.
    public int BookedCount { get; private init; }

    public int? OriginalSeats { get; private init; }

    public bool InSeries => FollowingInSeries is not null;

    // The cover the class already has, carried to the update unchanged: the wizard has no cover field yet, and an update that sent none would clear it.
    public string? CoverImageUrl { get; private init; }

    public DateTime? OriginalStartLocal { get; private init; }

    // The price the class was stored with, in kopecks. «Free» is stored as null by some paths and as 0 by others, and the update treats a different value as a change
    // (it writes it and raises ScheduleUpdated, #4598) — so a save that did not touch the price must send back exactly what was stored, not a re-derived null.
    public long? OriginalPriceKopecks { get; private init; }

    // What the save sends as the price: the stored value while the price is untouched (no silent 0 → null, no event for nothing), otherwise the UAH value in
    // kopecks, with «free» as null.
    public long? PriceKopecksForSave() =>
        IsEditing && Price == (OriginalPriceKopecks is { } original ? Money.FromKopecks(original).Uah : 0m)
            ? OriginalPriceKopecks
            : Price > 0 ? Money.FromUah(Price).Kopecks : null;

    // The same suggestion the flat form makes: the next full hour in the studio, which is a time that has not passed (#3750).
    public static EventWizardModel CreateDefault(DateTime studioNow)
    {
        var start = studioNow.Date.AddHours(studioNow.Hour + 1);
        return new EventWizardModel { Date = DateOnly.FromDateTime(start), Start = TimeOnly.FromDateTime(start) };
    }

    // #8543. The same suggestion read off the studio clock, which skips a wall time the zone does not have: 02:30 on the spring-forward night proposes 04:00, not the
    // 03:00 that never happens (a class from there ended at the very instant it began).
    public static EventWizardModel CreateDefault(StudioTime studio, DateTimeOffset nowUtc)
    {
        var start = studio.NextFullHour(nowUtc).Start;
        return new EventWizardModel { Date = DateOnly.FromDateTime(start), Start = TimeOnly.FromDateTime(start) };
    }

    // The wizard's state for an existing class. `startLocal` is the class's start in the STUDIO's wall clock (the caller converts, as for CreateDefault);
    // `hallCapacity` is its hall's capacity when known. Two things are deliberately NOT here: the meeting link (DEC-163 — it never travels in a shared DTO;
    // the update command reads «no link» as «keep the current one») and the cover (carried through as a URL, see CoverImageUrl).
    public static EventWizardModel FromSlot(SlotEditDto slot, DateTime startLocal, int? hallCapacity, int bookedCount = 0)
    {
        var online = slot.Format == ClassFormat.Online;
        var model = new EventWizardModel
        {
            IsEditing = true,
            Title = slot.Title,
            Description = slot.Description ?? string.Empty,
            BringWhat = slot.WhatToBring ?? string.Empty,
            Discipline = slot.Discipline ?? string.Empty,
            Format = online ? EventFormat.Online : EventFormat.Offline,
            Place = EventPlace.InStudio,
            HallId = online ? null : slot.HallId,
            HallCapacity = online ? null : hallCapacity,
            InstructorId = slot.InstructorId,
            Seats = slot.Capacity,
            OriginalSeats = slot.Capacity,
            BookedCount = bookedCount,
            Price = slot.PriceKopecks is { } kopecks ? Money.FromKopecks(kopecks).Uah : 0m,
            Date = DateOnly.FromDateTime(startLocal),
            Start = TimeOnly.FromDateTime(startLocal),
            DurationMinutes = (int)Math.Round((slot.EndUtc - slot.StartUtc).TotalMinutes),
            CoverImageUrl = slot.CoverImageUrl,
            OriginalStartLocal = startLocal,
            OriginalPriceKopecks = slot.PriceKopecks,
            FollowingInSeries = slot.InSeries ? slot.FollowingCount : null,
            IncludeInPublicFeed = slot.IncludeInPublicFeed,
            OriginalIncludeInPublicFeed = slot.IncludeInPublicFeed,
            Confidential = slot.Confidential,
            Audiences = slot.Audiences ?? [],
        };
        model._type = Enum.TryParse<EventType>(slot.EventType, ignoreCase: true, out var type) ? type : EventType.Class;
        model.ReadMinBookings(slot.MinBookingsCount, slot.MinBookingsHoursBefore, slot.RemindBelowCount);
        model.ReadStoredAddress(slot);
        model.ReadParts(slot.Parts is null ? null : [.. slot.Parts.Select(p => new WizardPart(p.Discipline, p.LeaderId, p.Minutes))]);
        return model;
    }

    // #10828 layer 7f, #12684 — an in-person class with no hall but a stored address: the overview reads it as «Інше місце», and «Змінити» edits it.
    private void ReadStoredAddress(SlotEditDto slot)
    {
        if (IsOnline || HallId is not null || string.IsNullOrWhiteSpace(slot.Location))
            return;

        SetPlace(EventPlace.Elsewhere);
        Address = slot.Location.Trim();
        OriginalAddress = Address;
    }

    // #12684 — the address as it was stored; null for a class that has none to edit.
    private string? OriginalAddress { get; set; }

    // #12684 — the address to save: only a changed one is sent, so an edit of something else never rewrites the address of a later class in the series.
    public string? AddressForSave =>
        !IsOnline && !PlaceLocked && Place == EventPlace.Elsewhere && !string.IsNullOrWhiteSpace(Address) && Address.Trim() != OriginalAddress ? Address.Trim() : null;

    // #10112 — a teacher's own class, opened on the overview. The teacher organises it herself; its address is read by FromSlot and can be changed (#12684).
    // #11698 — a class in a hall she rents (or a draft that plans one) keeps that hall: `rentedPlaceName` is what the locked row says, and the update leaves the hall as it is.
    public static EventWizardModel FromVenuelessSlot(SlotEditDto slot, DateTime startLocal, int bookedCount = 0, string? rentedPlaceName = null)
    {
        var model = FromSlot(slot, startLocal, null, bookedCount);
        model.SetOrganiser(EventOrganiser.Self);
        if (!model.IsOnline && slot.RentedStudioId is { } studio && slot.RentedHallId is { } hall)
        {
            model.SetRental(studio, hall);
            model.LockedPlaceName = rentedPlaceName;
            model.PlaceLocked = true;
            return model;
        }

        model.ReadStoredAddress(slot);   // again: taking «особисто» sets the place afresh
        return model;
    }

    // A rented hall cannot be changed here (see FromVenuelessSlot): the overview shows the place and offers no «Змінити» for it.
    public bool PlaceLocked { get; private set; }

    // #11698 — the name of a locked rented hall: the edit overview is given no rentals to look it up in.
    public string? LockedPlaceName { get; private set; }

    // #9040 — «Дублювати заняття»: the wizard's state for a NEW class made from an existing one. The settings travel (what it is, where, who leads, seats, price, how long, at what time of day
    // and its feed choice); the DAY does not — a copy on the original's own day and hall would clash with it — so the date is the nearest day on which its time is still ahead, and the person
    // picks another on «Коли». Nothing that marks an EDIT travels (the originals the edit compares against, the series, the booked count), and neither does the meeting link (DEC-163, as for FromSlot) nor the cover (a clone never carries it, as on the flat form).
    public static EventWizardModel AsCopyOf(SlotEditDto slot, StudioTime studio, DateTimeOffset nowUtc, int? hallCapacity)
    {
        var online = slot.Format == ClassFormat.Online;

        // The class's time of day travels, so the day must be one on which it is still ahead: the next free hour's day, or the day after when that time has already gone today
        // (a copy that opened on «Початок уже минув» would be refused at its second step).
        var timeOfDay = TimeOnly.FromDateTime(studio.ToDisplay(slot.StartUtc).DateTime);
        var day = CreateDefault(studio, nowUtc).Date;
        if (day.ToDateTime(timeOfDay) <= studio.ToDisplay(nowUtc).DateTime)
            day = day.AddDays(1);

        var model = new EventWizardModel
        {
            Title = slot.Title,
            Description = slot.Description ?? string.Empty,
            BringWhat = slot.WhatToBring ?? string.Empty,
            Discipline = slot.Discipline ?? string.Empty,
            Format = online ? EventFormat.Online : EventFormat.Offline,
            Place = EventPlace.InStudio,
            HallId = online ? null : slot.HallId,
            HallCapacity = online ? null : hallCapacity,
            InstructorId = slot.InstructorId,
            Seats = slot.Capacity,
            Price = slot.PriceKopecks is { } kopecks ? Money.FromKopecks(kopecks).Uah : 0m,
            Date = day,
            Start = timeOfDay,
            DurationMinutes = (int)Math.Round((slot.EndUtc - slot.StartUtc).TotalMinutes),
            IncludeInPublicFeed = slot.IncludeInPublicFeed,
            Confidential = slot.Confidential,
            Audiences = slot.Audiences ?? [],
        };
        model._type = Enum.TryParse<EventType>(slot.EventType, ignoreCase: true, out var type) ? type : EventType.Class;
        model.ReadMinBookings(slot.MinBookingsCount, slot.MinBookingsHoursBefore, slot.RemindBelowCount);
        model.ReadParts(slot.Parts is null ? null : [.. slot.Parts.Select(p => new WizardPart(p.Discipline, p.LeaderId, p.Minutes))]);
        return model;
    }

    // #11720 — «Дублювати» of a teacher's OWN class in a rented hall: the copy is the teacher's own class again (organiser «особисто», no studio roster hall, no instructor to pick), with the
    // settings of AsCopyOf and its day. The rented hall travels only when a rental of the person (`rentals`, the step's own list) covers the NEW time: a rental that covers only the original's
    // day is not a choice (the step's own rule), so the hall is left to be chosen on «Де». The hall's name is not an address, and the place stays choosable: this is a new class.
    public static EventWizardModel AsCopyOfOwn(SlotEditDto slot, StudioTime studio, DateTimeOffset nowUtc, IReadOnlyList<WizardRental> rentals)
    {
        var model = AsCopyOf(slot, studio, nowUtc, hallCapacity: null);
        model.SetOrganiser(EventOrganiser.Self);

        // #12640 — a class of her own held at an address copies to «Інше місце» (board EventWhereOut) with that address, free to change: the copy is a new
        // class, and creating one takes the address (CreateVenuelessSlotAsync).
        if (!model.IsOnline && slot.RentedHallId is null && !string.IsNullOrWhiteSpace(slot.Location))
        {
            model.SetPlace(EventPlace.Elsewhere);
            model.Address = slot.Location.Trim();
            return model;
        }

        if (model.IsOnline || slot.RentedStudioId is not { } rentedStudio || slot.RentedHallId is not { } rentedHall)
            return model;

        var startUtc = studio.FromWallClock(model.StartLocal);
        var endUtc = studio.FromWallClock(model.EndLocal);
        if (rentals.Any(r => r.StudioTenantId == rentedStudio && r.HallId == rentedHall && r.Covers(startUtc, endUtc)))
            model.SetRental(rentedStudio, rentedHall);

        return model;
    }

    // #8266 c — the teacher's draft of a request, reopened from «Календар». The wizard's state for it, and the step it opens on: «Перевірка» when the draft is complete, otherwise the first step
    // that lacks something a request cannot be sent without (the discipline, the time, the seats), so a default the person never chose is not sent as if she had. `startLocal`/`endLocal` are the
    // draft's times in the STUDIO's wall clock (the caller converts, as for FromSlot); null for a draft saved before it was given a time. Hybrid was saved as Online (the draft door has no Hybrid).
    public static (EventWizardModel Model, int Step) FromRequestDraft(HostingRequestDraftDetail draft, DateTime studioNow, DateTime? startLocal, DateTime? endLocal)
    {
        var fallback = CreateDefault(studioNow);
        var model = new EventWizardModel
        {
            Title = draft.Title,
            Description = draft.Description ?? string.Empty,
            Discipline = draft.Discipline ?? string.Empty,
            Format = draft.Format == ClassFormat.Online ? EventFormat.Online : EventFormat.Offline,
            Place = EventPlace.InStudio,
            MeetingLink = draft.MeetingLink ?? string.Empty,
            Seats = draft.Seats ?? 1,
            Price = draft.PriceKopecks is { } kopecks ? Money.FromKopecks(kopecks).Uah : 0m,
            Date = startLocal is { } start ? DateOnly.FromDateTime(start) : fallback.Date,
            Start = startLocal is { } startTime ? TimeOnly.FromDateTime(startTime) : fallback.Start,
            DurationMinutes = startLocal is { } from && endLocal is { } to ? (int)Math.Round((to - from).TotalMinutes) : DefaultDurationMinutes,
            PayTiming = draft.Terms.Timing,
        };
        model.SetRequestedStudio(draft.StudioTenantId, draft.StudioName);
        switch (draft.Terms.TrialKind)
        {
            case TrialOfferKind.Free:
                model.Trial = EventTrial.Free;
                break;
            case TrialOfferKind.Percent when draft.Terms.TrialPercent == 50:
                model.Trial = EventTrial.Half;
                break;
            case TrialOfferKind.Percent:
                model.Trial = EventTrial.Custom;
                model.CustomTrialPercent = draft.Terms.TrialPercent;
                break;
        }

        var step = string.IsNullOrWhiteSpace(draft.Discipline) ? 1 : startLocal is null ? 2 : draft.Seats is null ? 4 : ReviewStep;
        return (model, step);
    }

    // Monday to Sunday of the week the day belongs to — the strip of step 2.
    public static IReadOnlyList<DateOnly> WeekOf(DateOnly day)
    {
        var monday = day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
        return [.. Enumerable.Range(0, 7).Select(monday.AddDays)];
    }

    public bool IsInWeekOf(DateOnly today) => WeekOf(today).Contains(Date);

    // The moment of the date change keeps the time of day and the duration — only the day moves (#7170).
    public void MoveToDate(DateOnly date) => Date = date;

    // Step 1 leaves forward only with a name (D45). The domain is the final authority on the title; this is the
    // per-step courtesy so the person is not carried to step 2 with nothing to call the class.
    public IReadOnlyList<WhatError> ValidateWhat()
    {
        var errors = new List<WhatError>();
        if (string.IsNullOrWhiteSpace(Title))
            errors.Add(WhatError.TitleRequired);

        return errors;
    }

    // Changing the format drops what the new format no longer uses, so a value typed for one format and hidden by
    // another never reaches the save (code review #7317 S3a): an offline class keeps no meeting link, an online one no address.
    // The hall and its capacity are set together and the seats are trimmed to fit at once, so a smaller room chosen later
    // never leaves a seat count the room cannot hold (code review #7317 S4a).
    public void SetHall(Guid hallId, int capacity)
    {
        HallId = hallId;
        HallCapacity = capacity;
        if (Seats > capacity)
            Seats = capacity;
    }

    public void ClearHall()
    {
        HallId = null;
        HallCapacity = null;
    }

    public void SetFormat(EventFormat format)
    {
        Format = format;
        if (!IsOffline)
        {
            Address = string.Empty;
            ClearHall();
        }
        if (!IsOnline)
        {
            MeetingLink = string.Empty;
            MeetPicked = null;
            ZoomPicked = null;
        }
    }

    // Each place keeps only its own venue field: «У просторі» a hall (no address), «Інше місце» an address (no hall) —
    // dropping the other keeps a hidden value from reaching the save.
    public void SetPlace(EventPlace place)
    {
        Place = place;
        if (place == EventPlace.InStudio)
            Address = string.Empty;
        else
        {
            ClearHall();
            ClearRental();
        }
    }

    // «Особисто» leaves the studio: a studio hall, a studio instructor and the studio's seat ceiling do not exist for a class the teacher runs on her own. The place starts
    // as a rented hall (board EventWherePersonal's first tab, D21-O4) with none chosen yet; going back to the studio clears the rental and leaves the studio's own hall and
    // teacher to be chosen anew — nothing is restored behind the person's back.
    public void SetOrganiser(EventOrganiser organiser)
    {
        if (Organiser == organiser)
            return;

        Organiser = organiser;
        RequestedStudioId = null;
        RequestedStudioName = string.Empty;
        ClearHall();
        ClearRental();
        InstructorId = null;
        SetPlace(EventPlace.InStudio);
    }

    // «Any link is accepted» (canon) keeps this LENIENT — any meeting platform's URL, with or without a scheme
    // (people paste «meet.google.com/abc»). It only rules out what is plainly not a link ("tomorrow", a value with a
    // space, an empty one), so the step is not left with nothing to join. Provider recognition («Google Meet ✓») is #7367.
    private static bool IsUsableLink(string link)
    {
        var trimmed = (link ?? string.Empty).Trim();
        return trimmed.Length > 0 && !trimmed.Any(char.IsWhiteSpace) && trimmed.Contains('.');
    }

    // Step 3 leaves forward (D45) once the chosen format has what it needs to be joined: an in-studio class a hall, an
    // off-site class an address, an online class a usable link.
    public IReadOnlyList<WhereError> ValidateWhere()
    {
        var errors = new List<WhereError>();
        if (IsOffline && Place == EventPlace.InStudio && !IsRequest && (IsSelf ? RentalHallId is null : HallId is null))
            errors.Add(WhereError.HallRequired);
        if (IsOffline && Place == EventPlace.Elsewhere && string.IsNullOrWhiteSpace(Address))
            errors.Add(WhereError.AddressRequired);
        if (IsOnline && !IsEditing && !UsesGoogleMeet && !UsesZoom && !IsUsableLink(MeetingLink))
            errors.Add(WhereError.LinkRequired);

        return errors;
    }

    // Step 4 leaves forward (D45) with a seat count the room can hold — at least one, and no more than the chosen hall's
    // capacity (a studio class only) — and a non-negative price; a free class (price 0) is always valid.
    public IReadOnlyList<WhoError> ValidateWho()
    {
        var errors = new List<WhoError>();
        if (InstructorId is null && !IsPersonal)
            errors.Add(WhoError.TeacherRequired);
        if (Seats < 1 || (IsOffline && Place == EventPlace.InStudio && HallCapacity is { } cap && Seats > cap))
            errors.Add(WhoError.SeatsInvalid);
        if (IsEditing && !IsIndividual && Seats != OriginalSeats && Seats < BookedCount)
            errors.Add(WhoError.SeatsBelowBooked);
        if (LowAttendance != LowAttendanceMode.Nothing && (MinBookings < 1 || MinBookings > Seats || (MinBookingsOn && !MinBookingsRule.AllowedHours.Contains(MinBookingsHours))))
            errors.Add(WhoError.MinBookingsInvalid);
        if (Price < 0)
            errors.Add(WhoError.PriceNegative);
        if (IsPersonal && Price > 0 && Trial == EventTrial.Custom && CustomTrialPercent is not (>= 1 and <= 99))
            errors.Add(WhoError.TrialPercentInvalid);

        return errors;
    }

    public IReadOnlyList<WhenError> ValidateWhen(DateTime studioNow)
    {
        var errors = new List<WhenError>();

        // The domain refuses a class that has already started (schedule.slot_start_in_past); the minute is the granularity a person reads.
        var now = new DateTime(studioNow.Year, studioNow.Month, studioNow.Day, studioNow.Hour, studioNow.Minute, 0);
        if (StartLocal < now && StartLocal != OriginalStartLocal)
            errors.Add(WhenError.StartInPast);

        if (Days.Count == 0)
            errors.Add(WhenError.NoDay);
        else if (Days.Count > MaxSeriesCount)
            errors.Add(WhenError.TooManyDays);

        return errors;
    }
}
