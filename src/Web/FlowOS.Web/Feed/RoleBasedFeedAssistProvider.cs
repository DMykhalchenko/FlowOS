// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Feed;

// The one mapping table from (role, feed group, context) to assist content. Pure — no I/O, no
// localizer — so it is unit-testable in isolation; the rendering component resolves the keys and
// interpolates discipline names. Canon: docs/ui/pages/me/feed/{spec.md, mockup.html} (empty-state
// assist per role). An undefined combination returns null (the caller renders nothing).
public sealed class RoleBasedFeedAssistProvider : IFeedAssistProvider
{
    // Internal, not private: #6490's FlowAccountMenu «Розблокувати Pro» row (MainLayout.razor) reads
    // Routes.PlanComparison directly, so both consumers share one literal rather than risking drift
    // between a ring-cell route and a menu-item route to the same destination.
    internal static class Routes
    {
        // NOT /me/settings/disciplines — that route renders the onboarding DisciplineGate (full-screen
        // chip picker + Close/Guide/Save-and-continue dock), reserved for the first-run hard gate
        // (#1746/#1747). An already-onboarded student tweaking their filter here belongs on the same
        // settings-ring surface the header gear opens, landed on its Disciplines tab (#2374).
        public const string StudentDisciplines = "/me/settings?active=disciplines";
        public const string Discover = "/discover";
        public const string FindSpace = "/practitioner/find-space";
        public const string CreateClass = "/admin/schedule/new";
        // #6479 — a practitioner with no active studio collaboration (or one who simply wants a one-off
        // outdoor/pop-up class) has no tenant for CreateClass's own /admin/schedule/new to resolve: that
        // route's own forbidden panel (#4796) already sends a tenant-less Teacher to /practitioner/
        // collaborations, a dead end for the "no studio" case this route exists for. Distinct destination,
        // not a conditional swap of CreateClass — a practitioner who already has a studio may still want
        // this for a single street/park session.
        public const string CreateVenuelessClass = "/practitioner/events/new";
        public const string Practitioners = "/admin/practitioners";
        // The STUDIO's welcomed practices — not the viewer's own (#2724). A host asking "who fits my
        // studio" is asking about the studio's declaration, and that is where it is made.
        public const string StudioDisciplines = "/admin/settings/disciplines";
        // #3183 — the in-app upgrade destination: the capabilities × plans comparison. Backed by
        // PlanComparisonPage; the nav-target architecture guard enforces the page exists.
        public const string PlanComparison = "/admin/settings/billing/plans";
    }

    // Cards reused across empty barrels and end-of-feed slots.
    // #6272 — no context eyebrow: it restated the card's own context (§4b's "no obvious section
    // eyebrows" clause), so it is deleted rather than resolved to a key.
    private static readonly FeedAssistCard StudentDiscover = new(
        "search", "", "FeedAssist.Student.FindTitle", "FeedAssist.Student.FindDetail", Routes.Discover);

    // #2781 — an empty «Обране» when the student DOES follow people: the ones they follow simply have
    // nothing open right now. The move is NOT "find more" (StudentDiscover, which is only right when they
    // follow no one) — it is to look wider meanwhile, so it points at Discover with an honest "they're
    // quiet" message rather than telling a subscribed student to go subscribe again.
    private static readonly FeedAssistCard FavoritesQuiet = new(
        "search", "", "FeedAssist.Favorites.QuietTitle", "FeedAssist.Favorites.QuietDetail", Routes.Discover);

    // #4757 — no kicker eyebrow above these two: the owner asked for the title + one-line detail
    // alone on the Schedule feed tab's quick-action cards, without "Дія" / "Співпраця" above them.
    private static readonly FeedAssistCard PractitionerJoinStudio = new(
        "studio-collaboration", "", "FeedAssist.Practitioner.JoinTitle", "FeedAssist.Practitioner.JoinDetail", Routes.FindSpace);

    // #6272 — the detail ("Тип, час, дні — учні зможуть бронювати.") moved to the create form's own
    // head (CreateSlotPage), the destination this card already opens — component-canon §4b rung 3.
    private static readonly FeedAssistCard CreateClass = new(
        "add", "", "FeedAssist.Create.Title", "", Routes.CreateClass);

    // #6479 — the venue-less sibling: a practitioner card, never offered to a Host (a studio account
    // already has a venue by definition).
    private static readonly FeedAssistCard CreateVenuelessClass = new(
        "add", "", "FeedAssist.CreateVenueless.Title", "", Routes.CreateVenuelessClass);

    private static readonly FeedAssistCard HostInviteTeacher = new(
        "clients", "", "FeedAssist.Host.InviteTitle", "FeedAssist.Host.InviteDetail", Routes.Practitioners);

    private static readonly FeedAssistLink ChangeDisciplines = new(
        "FeedAssist.Student.ChangeDisciplines", Routes.StudentDisciplines);

    // #2500 — Discover is now hard-filtered by the student's disciplines (page-canon §6c A), so an empty
    // Discover has exactly one cause and exactly one move: the chosen practices are too narrow. The card
    // says both. A hard filter with a silent empty state would be the worst of both worlds — the feed
    // would look broken rather than filtered, and the student would have no way to tell the difference.
    private static readonly FeedAssistCard DiscoverWidenDisciplines = new(
        "search", "", "FeedAssist.Discover.EmptyTitle", "FeedAssist.Discover.EmptyDetail", Routes.StudentDisciplines);

    // #2724 — the studio's «Практики» cell is hard-filtered by the practices the STUDIO welcomes, exactly
    // as Discover is by the student's. Same reasoning, one cell over: a filtered cell with a generic empty
    // state looks broken rather than filtered, and the host cannot tell the difference.
    //
    // There is deliberately no second card for "the studio has declared no practices at all": that state
    // cannot reach this cell. A studio with none is held at the disciplines hard-gate and never renders a
    // feed — checked live, not assumed. A card for it would be a key behind a door nobody can open.
    private static readonly FeedAssistCard StudioWidenDisciplines = new(
        "search", "", "FeedAssist.Practitioners.EmptyTitle", "FeedAssist.Practitioners.EmptyDetail", Routes.StudioDisciplines);

    // #3183's «Розблокувати Pro» assist card was retired as a ring cell by #6490 (moved to
    // FlowAccountMenu, which reuses "FeedAssist.ProUpgrade.Title" as its own label — see MainLayout).

    public FeedAssistSet? GetAssist(FeedRole role, string feedGroupId, FeedAssistContext context, FeedEmptyReason reason = FeedEmptyReason.Unknown) =>
        context == FeedAssistContext.Empty
            ? Empty(role, feedGroupId, reason)
            : EndOfFeed(role, feedGroupId);

    private static FeedAssistSet? Empty(FeedRole role, string feedGroupId, FeedEmptyReason reason) => (role, feedGroupId) switch
    {
        // Participation intention (#1886 catalog): find events to join. Role-expansion (become
        // host/teacher) is dropped — that is onboarding, not the participation intention. A
        // «Стежити за викладачем» follow card joins here once #1949 (follow) ships.
        (FeedRole.Student, FeedGroupPolicy.ActualId) => new FeedAssistSet(
            [StudentDiscover],
            ChangeDisciplines),

        // #2798 — «Актуальне» is the active facet's own commitments (me/feed spec §36): in the Teacher/Host
        // facet its content is the creator's led classes / studio events, so its EMPTY state must speak to a
        // creator, not send them to find practitioners. An empty creator «Актуальне» means "no upcoming
        // classes yet" — the same next-move as the «Розклад»/«Студія» empty states, so it reuses those cards
        // rather than inventing a parallel one. FeedPage routes the ActualId group's assist by the RESOLVED
        // active facet (the descriptor's static role is always Student — DefaultActiveFeedStore.ResolveActualFacet).
        (FeedRole.Teacher, FeedGroupPolicy.ActualId) => new FeedAssistSet(
            [PractitionerJoinStudio, CreateClass, CreateVenuelessClass]),

        (FeedRole.Host, FeedGroupPolicy.ActualId) => new FeedAssistSet(
            [HostInviteTeacher, CreateClass]),

        // Conduct-a-class intention (#1886 catalog): join a studio + create a class.
        // «Профіль» (setup) dropped — not an intention-act.
        // #6479 — a third card, venue-less: the practitioner may have no studio to join yet, or may
        // simply want a one-off session outside any studio (DEC-107).
        (FeedRole.Teacher, FeedGroupPolicy.ScheduleId) => new FeedAssistSet(
            [PractitionerJoinStudio, CreateClass, CreateVenuelessClass]),

        (FeedRole.Host, FeedGroupPolicy.StudioId) => new FeedAssistSet(
            [HostInviteTeacher, CreateClass]),

        // #6647 — a Teacher's «Бронювання» is empty when none of their classes has been booked, and the two
        // create rows on that cell are Host-only (#6294: /admin/bookings/new books into the viewer's
        // studio). The move from here is the same as «Розклад»'s — make a class people can book — so it is
        // the same cards. FeedPage renders this set for the Teacher facet only; a Host keeps «Нове бронювання».
        (FeedRole.Bookings, FeedGroupPolicy.BookingsId) => new FeedAssistSet(
            [CreateClass, CreateVenuelessClass]),

        // Nothing unclaimed right now — the most useful next move is more active collaborations, which
        // directly grows the odds of a claimable slot appearing (reuses the same card as the Розклад
        // empty state; #2322). #6295 folded «Простори» into «Розклад»'s «Вільні» sub-view, whose bound
        // FeedGroup.Id is now the PARENT's (ScheduleId), not the retired SpacesId — matching how the
        // «Відкриті» arm below keys on (FeedRole.Teacher, ScheduleId) rather than a sub-view id.
        (FeedRole.Spaces, FeedGroupPolicy.ScheduleId) => new FeedAssistSet(
            [PractitionerJoinStudio]),

        // #5655, folded into «Студії» by #6296 — «Запити» is empty whenever nothing is in flight, which is
        // most of the time, and the one move from there is the act the cell is about: go and find a studio
        // to ask. That is the SAME card «Простори» already carries — the intention is identical, so it is
        // the same card, not a second one. Keyed on the PARENT id (StudioRelationsId): a sub-view's bound
        // FeedGroup carries the parent's Id, exactly like the «Вільні»/ScheduleId case above.
        (FeedRole.CollaborationRequests, FeedGroupPolicy.StudioRelationsId) => new FeedAssistSet(
            [PractitionerJoinStudio]),

        // #5953, folded into «Студії» by #6296 — «Оренда приміщень» is empty for most practitioners most of the
        // time, and the move from there is NOT "propose a lease": a practitioner may not self-grant
        // (DEC-032), and a studio can only offer a hall to someone it already collaborates with
        // (GetLeaseCandidatesAsync narrows the picker to Active collaborations). So the honest first step
        // is a studio, which is the same card «Запити» and «Простори» carry — the intention is identical,
        // so it is the same card, not a third one.
        (FeedRole.LeasedHalls, FeedGroupPolicy.StudioRelationsId) => new FeedAssistSet(
            [PractitionerJoinStudio]),

        // Discover used to fall through to the generic «порожньо» message — acceptable when the cell was
        // unfiltered (empty genuinely meant "nobody is teaching anything anywhere"). Under the hard
        // discipline filter it means something entirely different and far more actionable (#2500).
        (FeedRole.Discover, FeedGroupPolicy.DiscoverId) => new FeedAssistSet(
            [DiscoverWidenDisciplines]),

        // #6502 — this cell IS the Teacher's own student roster; there is no other Teacher-facing
        // destination to offer, so a genuinely-empty NewStudents falls through to the generic
        // «порожньо» message (`_ => null` below) rather than a card. The former card here pointed at
        // Routes.Crm (/admin/crm), a Host-only route ([Authorize(Policy = StudioStaff)]) — every
        // Teacher who reached this state hit a 403.

        // #2733 — «Обране» is literally "people/studios you follow" (#2412); an empty one has exactly
        // one cause and one move, the same shape Discover's own empty state already has (#2500): you
        // haven't found anyone yet. Reuses the same StudentDiscover card Actual's empty state does —
        // the intention is identical (go to Discover), so it is the same card, not a second one.
        // #2781 — «Обране» has TWO empty causes, and the assist must say which. Follows people who are
        // quiet → «FavoritesQuiet» (don't tell them to find more); follows no one (or unknown) → the
        // «find practitioners» StudentDiscover card, as before. This is the first cell to read the reason;
        // the rest fall through Unknown to their single card.
        (FeedRole.Favorites, FeedGroupPolicy.FavoritesId) => new FeedAssistSet(
            [reason == FeedEmptyReason.HasSourcesButQuiet ? FavoritesQuiet : StudentDiscover]),

        // Declared practices, but nobody matches them yet. Unlike the unconfigured case above, this cell
        // CAN fill — the move is to welcome more practices, not to make a first declaration (#2724).
        (FeedRole.Practitioners, FeedGroupPolicy.PractitionersId) => new FeedAssistSet(
            [StudioWidenDisciplines]),

        // Nothing pending right now — unlike Spaces/Schedule, there is no "go find more" action to
        // suggest here: the group's own «Record a payment» trigger (#2326, inline in FeedPage's
        // FeedRole.Payments branch, not toolbar-driven) already covers the only next action available.
        // No assist card fits; falls through to the plain generic empty message (the same legitimate
        // no-assist path Discover/MyTeachers/MyStudios already use below).
        (FeedRole.Payments, FeedGroupPolicy.PaymentsId) => null,

        _ => null,
    };

    // End-of-feed is terminus-only: the feed is finite, so its tail is always the «в календар»
    // terminus (rendered by FlowFeedTerminus in FeedPage), never an assist card. No feed carries an
    // end-of-feed assist. (#1955)
    private static FeedAssistSet? EndOfFeed(FeedRole role, string feedGroupId) => null;
}
