// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// Event-flavoured feed item. FeedTime = StartUtc; AccentElement = DisciplineElement.
public interface IEventFeedItem : IFeedItem
{
    DateTimeOffset StartUtc { get; }
    DateTimeOffset EndUtc { get; }
    string? InstructorName { get; }
    string? InstructorPhotoUrl { get; }
    string StudioName { get; }
    string? Location { get; }
    int CapacityTotal { get; }
    int? CapacityBooked { get; }
    Guid? BookingId { get; }

    // There is deliberately NO StudioPhotoUrl here (#5699). This contract is FlowCard's row-law, and
    // FlowCard is person-focus by construction (canon §6 — the accent is a circle, the face is the
    // instructor's); it read InstructorPhotoUrl alone while 25 implementers carried a `StudioPhotoUrl
    // => null` line asserting an affordance nothing had. The row whose subject IS a studio is
    // ProfileEventRow with `Focus="Studio"` (its spec's API table), a different component fed by
    // ProfileEventItemDto — which keeps its own StudioPhotoUrl, now populated from Tenant.LogoRef.
    // A studio face belongs on the projection that has a studio-focus reader, not on this interface.

    // #3110 / canon §6c — the completed mark a PAST row carries, scoped to what the row is to the viewer.
    // Both default to "nothing to say" so the ~13 non-event implementers and every future/present row keep
    // the plain «Відбулося» with no change; only the two commitment projections that actually hold a sealed
    // occurrence override them, and they populate exactly one:
    //   • ViewerPastMark — the viewer's OWN participation on a class THEY booked (Attended/Missed), from the
    //     occurrence part keyed by their actor. Unknown → «Відбулося».
    //   • RunAttendedCount — the present-count on a class the viewer RUNS (host/instructor of their own
    //     tenant), the one case where the roster is the viewer's business. null → no count.
    // A viewer who neither booked nor runs the class reaches neither branch (their feed never carries the
    // occurrence), so "no attendance data unless you have standing" holds by construction, not by hiding.
    ViewerAttendanceMark ViewerPastMark => ViewerAttendanceMark.Unknown;
    int? RunAttendedCount => null;

    // #4023 / canon §6 — the glyph the DETAIL line («Подробиці», Location above) is drawn with. The slot was
    // written for the hall, so FlowCard hardcoded a location pin: true of every event row, false of every row
    // whose detail is not a place. An active MembershipPlan's «8 · 60д · 2400 ₴» — visits, validity, price —
    // rendered under a pin, which names none of the three and asserts a place the row does not have.
    // The default keeps every event projection byte-identical; a projection whose detail is not a place says so.
    string MetaIcon => "location-pin";

    // #6598 — whether this row is ABOUT a discipline. AccentElement alone cannot say: the class projections
    // (Slot/Booking) hard-code it to null yet ARE disciplines, so the renderers derive a stand-in element from
    // the text and the row glows. A service entry — a client, an order, a product, a page — has no discipline
    // at all, and painting it a derived colour is a glow that means nothing (owner report via Danylo,
    // 2026-09-29). Default true keeps every class projection byte-identical; a projection that is not a
    // class says so and its row/avatar render without the discipline aura.
    bool HasDiscipline => true;

    // FlowFilter's «Дисципліна» category (#8115, spec-first #8114) — the taxonomy SLUG of the class's discipline, the
    // same persisted key the filter matches on (DisciplineDisplayName: the slug is never localised). Null = the row
    // carries none, so it cannot match a chosen discipline; only the projections of a class with a discipline set it.
    string? DisciplineKey => null;

    // D49-D8 (#7669) — the one other discipline of a class of two (a class of one has none): the same slug as DisciplineKey, so a chosen discipline matches either of the two.
    string? SecondDisciplineKey => null;

    // #4046 / DEC-081 — whether StudioName (the context eyebrow) NAMES the row's entity, or merely marks
    // its STATE. FlowCard's accent letter may draw from an entity name; it must never draw from a status
    // word, so a projection whose eyebrow carries a state — not a name — says so here and the letter falls
    // through to the essence instead, the same rung #4023 already uses for a blank eyebrow. Defaults true:
    // most projections that populate StudioName populate it with an actual name (a studio, a client), so
    // the default keeps every existing projection byte-identical; the status-eyebrow ones override it.
    bool StudioNameIsEntityName => true;

    // #5597 / canon §6c — whether this row's SUBJECT is an event in time: something that takes place and
    // then ends, so that "has it happened yet" is a question it has. Defaults FALSE, and that direction is
    // the point. Nearly every projection here carries a timestamp (RecordedAt, CreatedAt, UpdatedAt,
    // PlacedAt, UnlockedAt, EstablishedAt, RelationshipStartedAt) and nearly none of them is an event: a
    // payment, a rent charge, an order, an achievement, a client relationship EXIST — they do not occur and
    // conclude. Such a timestamp is already past the moment the row exists, so the mark would render on
    // every row of that cell and distinguish nothing, stacked under a status word the eyebrow already
    // carries. This shipped as the opposite default (ShowPastMark => true, #5615) and was then corrected
    // one cell at a time — #3334, #3373, #3760, #5615 — each fix leaving the next unbuilt cell wrong by
    // construction; RentChargeFeedItem was in the very cell #5615 had just fixed and still carried the
    // mark. Only slot-shaped projections override this to true, and FlowCardPastMarkSubjectLawTests
    // enumerates every implementer so a new one cannot inherit the mark by accident.
    bool SubjectIsEventInTime => false;

    // #5622 — whether a BOOKED row's seat is paid for. Defaults to None so every existing projection
    // (including the ~13 non-event implementers, via IFeedItem) keeps its byte-identical card; only
    // StudentCommitmentFeedSource — the student's own «Актуальне», the surface the owner actually asked
    // about — populates anything else today. A free class (no money and no membership drawn) is also
    // None: absence of a mark is more honest than «Оплачено» for something that cost nothing.
    BookingPaymentMark PaymentMark => BookingPaymentMark.None;

    // #8150 — what an AwaitingPayment booking still owes and by when (the order's «Оплатіть до»; null = no deadline), for the student's own row line. Only
    // StudentCommitmentFeedSource fills them; null on every other projection.
    long? PaymentDueKopecks => null;

    // #12800 — the awaiting payment is handed over at the place: the payee has no online rail that can charge, so «Потребує дії» offers no «оплатити» for it.
    bool PayOnSiteOnly => false;

    // #8147 — the viewer's OWN place in the line for a class they wait for (1 = next), null = they do not wait for it. A person waiting has no booking, so this is what
    // makes the row theirs: the class row says «у черзі · N». Not QueueCount — that is how many wait in all, for the host's «+N».
    int? ViewerQueuePlace => null;
    // #8762 layer 9 — the entry behind that place, so the row's «Вийти з черги» can leave it; null when there is no place.
    Guid? ViewerQueueEntryId => null;
    DateTimeOffset? PayByUtc => null;

    // #4936 / DEC-105 — whether the row's instructor is a GUEST at StudioName rather than a resident:
    // a StudioInstructor whose LinkedActorId holds an Active StudioCollaboration at that tenant. The
    // studio's own audience (FollowedStudiosFeedSource) and Discover both read the same eyebrow, so a
    // guest teacher's class reads identically to a resident's unless the row says otherwise — DEC-105
    // left that legibility question open. Defaults false: only the two sources that resolve a
    // per-tenant collaboration join (DiscoveryFeedSource, shared by FollowedStudiosFeedSource) can
    // populate it; every other projection keeps its byte-identical eyebrow.
    bool IsGuestInstructor => false;

    // DEC-255 D21-S6 (#7432, boards SubstStudent, ActualSubst) — the class's leader is not the one it was made with: the row says «Олена К. · заміна». Defaults false; the class projections
    // (FeedEventItemDto) populate it.
    bool LeaderReplaced => false;

    // DEC-255 D21-S1 (#7432, board ActualSubst) — the class still looks for a replacement for a leader who cannot come: the row says «шукаємо заміну» in terracotta where the leader's name
    // stood. Only the host's feed populates it.
    bool SeekingReplacement => false;

    // #6108 — a settled-status word rendered in the RIGHT column (`fc-status-label`, next to the time),
    // for a cell whose STATUS axis needs marking but whose eyebrow's main slot is already spoken for by
    // a genuinely varying entity name (EnrollmentFeedItem: cross-tenant, so StudioName cannot be
    // repurposed for status the way ContentPageFeedItem's is, #4046/DEC-081). Not an eyebrow suffix: the
    // first implementation appended it there and live verification against a real long studio name
    // ("Демо-стенд · перевірка бронювання") truncated it clean off via the eyebrow's own
    // text-overflow:ellipsis — a left-column suffix is only as safe as the text ahead of it, and studio
    // names are not bounded. Defaults null: every other projection keeps its byte-identical row, and a
    // projection that owns this slot resolves the localized word upstream (its feed source), never here.
    string? StatusSuffix => null;

    // #6845 — the ink of the status mark above. Coloured TEXT, never a fill (owner ruling 2026-10-02): the
    // same two semantic inks the past-mark and payment mark use, so they stay AA under a receded row.
    // Defaults Neutral so every projection that already sets StatusSuffix keeps its --sumi word.
    FeedStatusTone StatusTone => FeedStatusTone.Neutral;

    // #6845 — the eyebrow is the row's own SUBJECT rather than chrome the header already states (the
    // bookings row's event title), so FeedEyebrowPolicy must not collapse it when every row reads the same:
    // nothing else on screen would say which class those bookings are for. Defaults false (#5948 unchanged).
    bool EyebrowIsRowData => false;

    // #6846 — whether the ESSENCE line is a figure (the payment/debt/credit amount of «Оплати»). FlowCard draws
    // it larger with tabular numerals and never takes the accent letter from it: the letter names an entity,
    // never a status or a number (#4046), and a price is the one essence that would pass FirstInitial's
    // «letter or digit» test. Defaults false: every other projection is byte-identical.
    bool EssenceIsFigure => false;

    // #6767 — whether the row is a one-to-one session. It has one seat, so the capacity block (dots,
    // «N з M», «Заповнено») says nothing and FlowCard draws the type label in its place; CalendarDayRow
    // appends the same label to its detail line. Defaults false: only the slot-shaped projections, which
    // know the slot's ScheduleEventType, override it.
    bool IsIndividual => false;

    // #6833 — how many FURTHER occurrences of this row's series «Актуальне» folded away. The cell shows a
    // repeated tracked class once, as its next occurrence, and says so with «ще N» instead of listing
    // every repeat. Defaults 0 (nothing folded, nothing drawn): only the three tracked-slot projections
    // that FeedSeriesCollapse can fold carry it.
    int SeriesMore => 0;

    // #8757 — the shared list row of the ListRow board (ring or initial disc · name · detail · amount · pill). Null = the row is drawn by the old card; only
    // the projections a board covers return it («Оплати» today; «Абонементи» and «Замовлення» as their rows move over).
    ListRowFacts? ListRow => null;

    // The facts the one-line class row reads (#7315, D13-R1…R7, spec → *The class row*). Each defaults to «nothing to say», so the ~25 projections that are not
    // a class — and every class projection that has not been taught yet — draw exactly what they drew before.
    //   • ClassFormat — online / hybrid mark after the teacher; InPerson draws none.
    //   • IsCancelled / IsDraft — the host's states «скасовано» / «чернетка».
    //   • OriginalStartUtc — the start the attendees were first told, when the class has been moved (#7307); the row strikes THIS time and says where it went.
    //   • ResumeAtUtc — when a paused class goes on (#7309); non-null means paused.
    FlowOS.BuildingBlocks.Domain.Online.ClassFormat ClassFormat => FlowOS.BuildingBlocks.Domain.Online.ClassFormat.InPerson;
    bool IsCancelled => false;
    bool IsDraft => false;
    DateTimeOffset? OriginalStartUtc => null;
    DateTimeOffset? ResumeAtUtc => null;
    //   • IsMovedPending — the class was moved after an alarm and waits for its host to choose the new time (#7347, DEC-385): the row says «перенесено» and stays where it was.
    bool IsMovedPending => false;
    //   • IsInAlarm — a running class held by an air alarm (#7362, D16-A2, slot status Alarm): the row says «тривога» and «Тривога · продовжимо після відбою» — a state of its own, not «пауза».
    bool IsInAlarm => false;
    //   • QueueCount — how many people wait for a place on this class (#8141, D13-R4 «+N»); null = not read, 0 = nobody waits. Read in one batch by the host / teacher cells.
    int? QueueCount => null;

    // #6962 — whose event this is, for the calendar's colour-coding and the student's show/hide filter.
    // Defaults Own: only the tracked (followed) legs of «Актуальне» stamp anything else, and a tracked slot
    // the student has booked is Own again (AsBooked re-projects it as a commitment).
    CalendarEventSource CalendarSource => CalendarEventSource.Own;

    // #8163 / C7 — the viewer's role on this event (see CalendarEventRole); null = none (a followed class that is not booked, or a projection the calendar does not stamp). Stamped by
    // the store's calendar loader from the facet the event came through, never decided by a row.
    CalendarEventRole? CalendarRole => null;
}

// #6845 — see IEventFeedItem.StatusTone.
public enum FeedStatusTone
{
    Neutral,
    Positive,
    Warning,
}
