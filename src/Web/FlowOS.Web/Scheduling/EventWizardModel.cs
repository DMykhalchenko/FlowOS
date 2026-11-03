// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Monetary;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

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

public enum EventRepeat
{
    Once = 0,
    Weekly = 1,
    Custom = 2,
}

public enum EventSeriesEnd
{
    Count = 0,
    Until = 1,
}

// What a step refuses to move past (D45): one value per rule, so the screen can put each message under its own field.
public enum WhenError
{
    StartInPast,
    SeriesCountInvalid,
    SeriesUntilInvalid,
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
}

// #7317 — the state of the event wizard. It grows one step at a time: each step moves the fields it touches here from the flat form, and the rules that
// decide whether a step may be left live here too, so they are tested without a page. Times are the STUDIO's wall clock (StudioTime), never UTC: the
// caller hands in "now" in that frame, and converts to an instant at the one place the class is saved.
public sealed class EventWizardModel
{
    public static readonly IReadOnlyList<int> DurationChoices = [45, 60, 75, 90];

    public const int DefaultDurationMinutes = 60;

    // The wizard's last step, «Перевірка» (the host's StepCount).
    public const int ReviewStep = 5;
    public const int DefaultSeriesCount = 8;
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

    public Guid? RequestedStudioId { get; private set; }
    public string RequestedStudioName { get; private set; } = string.Empty;

    // Choosing a studio to ask: the organiser becomes the request, a series is not a request (the studio confirms one class), and a different studio replaces the first.
    public void SetRequestedStudio(Guid studioTenantId, string studioName)
    {
        SetOrganiser(EventOrganiser.RequestStudio);
        RequestedStudioId = studioTenantId;
        RequestedStudioName = studioName;
        Repeat = EventRepeat.Once;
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
    public Guid? HallId { get; set; }
    // The chosen hall's capacity travels with its id so the seat ceiling is a MODEL bound every path sees — the stepper,
    // a progress-jump and the save — not a UI-only clamp that holds solely while step 4 is on screen (code review #7317 S4a).
    public int? HallCapacity { get; set; }
    public string Address { get; set; } = string.Empty;
    public string MeetingLink { get; set; } = string.Empty;

    public bool IsOffline => Format is EventFormat.Offline or EventFormat.Hybrid;
    public bool IsOnline => Format is EventFormat.Online or EventFormat.Hybrid;

    // «Індивідуальне» is a one-on-one class: exactly one seat, and step 4 hides the «Місць» control for it (owner Q5).
    public bool IsIndividual => Type == EventType.Individual;

    // Step 4 «Хто й скільки». The teacher «Веде», the seats and the price; the memberships, the trial/queue switches and the
    // person/space payment blocks arrive in later slices. Seats default to the chosen hall's capacity (set by the host and
    // capped by the stepper); price is in UAH wall value — 0 is a free class, converted to kopecks at save (S5).
    public Guid? InstructorId { get; set; }
    public int Seats { get; set; } = 1;
    public decimal Price { get; set; }

    public DateOnly Date { get; set; }
    public TimeOnly Start { get; set; }
    public int DurationMinutes { get; set; } = DefaultDurationMinutes;

    public EventRepeat Repeat { get; set; } = EventRepeat.Once;

    // Only read for EventRepeat.Custom: «Щотижня» is weekly with the default count, «Свій» opens the two choices the series command already has.
    public RecurrenceFrequency Frequency { get; set; } = RecurrenceFrequency.Weekly;
    public EventSeriesEnd SeriesEnd { get; set; } = EventSeriesEnd.Count;
    public int? SeriesCount { get; set; } = DefaultSeriesCount;
    public DateOnly? SeriesUntil { get; set; }

    public DateTime StartLocal => Date.ToDateTime(Start);

    public DateTime EndLocal => StartLocal.AddMinutes(DurationMinutes);

    public TimeOnly EndTime => TimeOnly.FromDateTime(EndLocal);

    public bool EndsNextDay => DateOnly.FromDateTime(EndLocal) != Date;

    public bool IsSeries => Repeat != EventRepeat.Once;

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

    // #7317 E1 — EDIT. The wizard opens a class that already exists: a studio class that is either online or held in one of the studio's halls. Anything else (an
    // off-site address — which the update command cannot write —, a class with neither) stays on the flat form, so the flag never takes away a path that works.
    // E3: a class of a SERIES opens too; «Зберегти» then asks whether the edit is for this class only or for it and the following ones.
    public static bool CanEdit(SlotEditDto slot) => slot.Format == ClassFormat.Online || slot.HallId is not null;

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
        };
        model._type = Enum.TryParse<EventType>(slot.EventType, ignoreCase: true, out var type) ? type : EventType.Class;
        return model;
    }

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
        };
        model._type = Enum.TryParse<EventType>(slot.EventType, ignoreCase: true, out var type) ? type : EventType.Class;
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
            MeetingLink = string.Empty;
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
        if (IsOnline && !IsEditing && !IsUsableLink(MeetingLink))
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

        if (Repeat != EventRepeat.Custom)
            return errors;

        if (SeriesEnd == EventSeriesEnd.Count)
        {
            if (SeriesCount is not { } count || count < 1 || count > MaxSeriesCount)
                errors.Add(WhenError.SeriesCountInvalid);
        }
        else if (SeriesUntil is not { } until || until < Date)
        {
            errors.Add(WhenError.SeriesUntilInvalid);
        }

        return errors;
    }
}
