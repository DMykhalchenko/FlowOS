// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Seeding;

// FlowOS#11048, layer 1 — the catalogue of stand states, role by state. Every scenario in this folder is placed in exactly one state, or listed in CrossCutting with the reason it belongs to
// none; StandCatalogGuardTests holds both. The states that have no data yet are declared with PendingLayer = 2 (D4a of the issue): they are on the list so that nobody builds a second name for
// the same need, and they are not taken or reset until their data exists.
//
// This layer names and places what already seeds. It changes no data and no profile: a profile still selects scenarios by name (SeedProfile), and the generation, reset and take of a state
// come in the layers after it. The spaces and accounts of a state are the constants of its scenarios, so a rename there is a compile error here and not a silent drift.
internal static class StandCatalog
{
    // A scenario that serves every state rather than one: it post-processes the accounts the others made.
    public static readonly IReadOnlyDictionary<string, string> CrossCutting = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["demo-synthetic-phones"] = "confirms the synthetic phone of every account the other scenarios made, so no seeded account is stopped by the unconfirmed-phone gate; it owns no space and no account of its own",
    };

    // E-mail addresses a scenario writes that are NOT accounts: the contact of a CRM client of a studio, or of an invitation. They are rows owned by the space or the teacher a state already owns, so
    // an archive reaches them with it and a fresh generation cannot collide with them (a client's e-mail is unique per space, and the space is new). StandCatalogTests holds this list to the source.
    public static readonly IReadOnlySet<string> ContactsNotAccounts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "shop.iryna@demo.flowos.ua",
        "shop.oksana@demo.flowos.ua",
        "invite.pending@demo.flowos.ua",
        "invite.revoked@demo.flowos.ua",
    };

    // Accounts a scenario makes that a reset KEEPS on purpose, so no state declares them. The scenario must then run again beside them: it finds each by its e-mail instead of creating it, and repeats only
    // what a reset takes away (the link to a studio that was made anew). Archiving them instead would add three more open «Шукаю» requests to the demand on every reset.
    public static readonly IReadOnlySet<string> AccountsAResetKeeps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "help.seek1@demo.flowos.ua",
        "help.seek2@demo.flowos.ua",
        "help.seek3@demo.flowos.ua",
    };

    // Scenarios a state names that no seed profile selects, so a boot never runs them. Empty: a name here must say why, and the guard holds the list true.
    public static readonly IReadOnlySet<string> InNoProfile = new HashSet<string>(StringComparer.Ordinal);

    public static readonly IReadOnlyList<StandState> All =
    [
        // ── host ──
        new("host-first-day", StandRole.Host,
            "A host who has just activated: one studio, a published class, a shop with four products (one low on stock) and two new orders.",
            ["demo-host-activation", "demo-host-shop"],
            [DemoHostActivationScenario.TenantSlug],
            [DemoHostActivationScenario.HostEmail], []),
        new("host-prod-like-non-teaching-owner", StandRole.Host,
            "The first prod-like state (#11044): a studio whose owner does not teach, students whose accounts predate DEC-391 — one with a phone on the account and none on the record, one with no phone at all, one whose record carries a number the studio typed.",
            ["demo-host-prod-like"],
            [DemoHostProdLikeScenario.TenantSlug],
            [DemoHostProdLikeScenario.HostEmail, DemoHostProdLikeScenario.AccountPhoneStudentEmail, DemoHostProdLikeScenario.NoPhoneStudentEmail, DemoHostProdLikeScenario.StudioPhoneStudentEmail], []),
        new("host-evening-with-a-full-room", StandRole.Host,
            "A studio on the evening of a class booked to capacity, with a waitlist behind it.",
            ["demo-host-full-room"],
            [DemoHostFullRoomScenario.TenantSlug],
            [DemoHostFullRoomScenario.HostEmail], []),
        new("host-debts-and-refunds", StandRole.Host,
            "A studio with what is owed to it and what it owes back: two unpaid orders, one paid and refunded, one paid and cancelled so the refund is owed.",
            ["demo-host-debts-and-refunds"],
            [DemoHostDebtsAndRefundsScenario.TenantSlug],
            [DemoHostDebtsAndRefundsScenario.HostEmail], []),
        new("host-gates-and-acquirers", StandRole.Host,
            "Two spaces for the staging pass of #11012, #11046 and #11183: one whose booking opens in three weeks, and one with LiqPay and monobank both connected (placeholders) and a connected Telegram bot. One student is a client of both.",
            ["demo-host-gates-and-acquirers"],
            [DemoHostGatesAndAcquirersScenario.GateTenantSlug, DemoHostGatesAndAcquirersScenario.AcquirersTenantSlug],
            [DemoHostGatesAndAcquirersScenario.GateHostEmail, DemoHostGatesAndAcquirersScenario.AcquirersHostEmail, DemoHostGatesAndAcquirersScenario.StudentEmail], []),
        new("host-filling", StandRole.Host,
            "A host whose presence is confirmed by one of two people and waits for the second (S8).",
            ["demo-host-filling"],
            [DemoHostFillingScenario.TenantSlug],
            [DemoHostFillingScenario.HostEmail, DemoHostFillingScenario.PractitionerEmail, .. DemoHostFillingScenario.StudentEmails], []),
        new("host-membership-consumption", StandRole.Host,
            "The money path: book on a membership, mark present, seal, draw the visit (S9).",
            ["demo-membership-consumption"],
            [DemoMembershipConsumptionScenario.TenantSlug],
            [DemoMembershipConsumptionScenario.HostEmail, DemoMembershipConsumptionScenario.TeacherEmail, DemoMembershipConsumptionScenario.MemberStudentEmail, DemoMembershipConsumptionScenario.DropInStudentEmail], []),
        new("host-trial-class", StandRole.Host,
            "A studio with a free first class: priced class, trial policy, an online provider connected, a newcomer and a returning student (S10).",
            ["demo-trial-class"],
            [DemoTrialClassScenario.TenantSlug],
            [DemoTrialClassScenario.HostEmail, DemoTrialClassScenario.NewcomerStudentEmail, DemoTrialClassScenario.ReturningStudentEmail], []),
        new("host-clients", StandRole.Host,
            "A studio's client list in the shapes the host feed tells apart: unlimited, counted, set inactive, set inactive and taken back.",
            ["demo-studio-clients"],
            [DemoStudioClientsScenario.TenantSlug],
            [DemoStudioClientsScenario.HostEmail, DemoStudioClientsScenario.UnlimitedClientEmail, DemoStudioClientsScenario.CountedClientEmail, DemoStudioClientsScenario.InactiveClientEmail, DemoStudioClientsScenario.ReturnedClientEmail], []),
        new("host-learning-plans", StandRole.Host,
            "A studio's own learning plan with students finished, part-way and withdrawn.",
            ["demo-learning-plans"],
            [DemoLearningPlansScenario.TenantSlug],
            [DemoLearningPlansScenario.HostEmail, DemoLearningPlansScenario.FinishedStudentEmail, DemoLearningPlansScenario.ProgressStudentEmail, DemoLearningPlansScenario.WithdrawnStudentEmail], []),
        new("host-collaborations", StandRole.Host,
            "A studio and four teachers in each collaboration state: working, invited, requested, ended.",
            ["demo-collaboration"],
            [DemoCollaborationScenario.TenantSlug],
            [DemoCollaborationScenario.HostEmail, DemoCollaborationScenario.ActiveTeacherEmail, DemoCollaborationScenario.InvitedTeacherEmail, DemoCollaborationScenario.RequestingTeacherEmail, DemoCollaborationScenario.EndedTeacherEmail], []),
        new("host-bookable-stand", StandRole.Host,
            "A demo studio that cannot age: upcoming paid classes, a student and a payer, so a client path can always be walked (#3667).",
            ["demo-bookable-stand"],
            [DemoBookableStandScenario.TenantSlug],
            [DemoBookableStandScenario.HostEmail, DemoBookableStandScenario.StudentEmail, DemoBookableStandScenario.PayerEmail], []),
        new("host-syntez-ad", StandRole.Host,
            "A staging copy of the «Синтез» page for screen takes: the same name and street, a week of classes in four directions, the first class at 300 ₴ and the public «Шукаю» form; invented teachers, no photos of people.",
            ["demo-syntez-ad"],
            [DemoSyntezAdScenario.TenantSlug],
            [DemoSyntezAdScenario.HostEmail], []),
        new("host-studios-with-schedule", StandRole.Host,
            "Four fully configured studios, each with a month of booking-open slots, for a demonstration.",
            ["demo-studios-with-schedule"],
            DemoStudiosWithScheduleScenario.StudioSlugs,
            DemoStudiosWithScheduleScenario.StudioHostEmails, []),
        new("host-reference-syntez", StandRole.Host,
            "The reference studio «Синтез» and its founder: a tenant, a host, a hall and an instructor, and no schedule on purpose (#3356). Its space slug comes from configuration, not from the scenario.",
            ["reference-syntez"],
            [],
            [ReferenceSyntezScenario.HostEmail], []),
        new("host-content-hub", StandRole.Host,
            "A demo studio with a few published Content Hub pages, for the public site and the admin content surface.",
            ["content-hub-showcase"],
            [ContentHubShowcaseScenario.DemoTenantSlug],
            [], []),

        // ── teacher ──
        new("teacher-activation", StandRole.Teacher,
            "A verified teacher whose profile is still a draft: no discipline, not activated (S4).",
            ["demo-teacher-activation"],
            [DemoTeacherActivationScenario.TenantSlug],
            [DemoTeacherActivationScenario.TeacherEmail], []),
        new("teacher-pre-host", StandRole.Teacher,
            "An active teacher with one facet and no host facet yet, the state the transition to host starts from (S6).",
            ["demo-teacher-pre-host"],
            [DemoTeacherPreHostScenario.TenantSlug],
            [DemoTeacherPreHostScenario.TeacherEmail], []),
        new("teacher-solo-regular-cycle", StandRole.Teacher,
            "A teacher who teaches on a regular cycle (S5, with a host and two students) and the studio-less teacher with a priced class, a plan of their own, and the requests students and the teacher send each other.",
            ["demo-teacher-regular-cycle", "demo-solo-teacher", "demo-teacher-students"],
            [DemoTeacherRegularCycleScenario.TenantSlug],
            [
                DemoTeacherRegularCycleScenario.TeacherEmail, DemoTeacherRegularCycleScenario.HostEmail, DemoTeacherRegularCycleScenario.Student1Email, DemoTeacherRegularCycleScenario.Student2Email,
                DemoSoloTeacherScenario.TeacherEmail, DemoSoloTeacherScenario.ProgressStudentEmail, DemoSoloTeacherScenario.NewStudentEmail,
                DemoTeacherStudentsScenario.OpenStudentEmail, DemoTeacherStudentsScenario.AcknowledgedStudentEmail, DemoTeacherStudentsScenario.DeclinedStudentEmail,
                DemoTeacherStudentsScenario.WithdrawnStudentEmail, DemoTeacherStudentsScenario.InvitedStudentEmail,
            ], []),
        new("teacher-rents-a-room", StandRole.Teacher,
            "A studio that lets teachers rent its hall by the class, and the three teachers at the three places a lease is seen from: live, proposed, ended.",
            ["demo-hoteling"],
            [DemoHotelingScenario.TenantSlug],
            [DemoHotelingScenario.HostEmail, DemoHotelingScenario.ActiveRenterEmail, DemoHotelingScenario.ProposedRenterEmail, DemoHotelingScenario.EndedRenterEmail], []),

        // ── student ──
        new("student-new", StandRole.Student,
            "A student who has not booked yet: first contact with an unverified identity (S1) and the first booking with a verified one (S2).",
            ["demo-student-first-contact", "demo-student-first-booking"],
            [DemoStudentFirstContactScenario.TenantSlug, DemoStudentFirstBookingScenario.TenantSlug],
            [DemoStudentFirstContactScenario.StudentEmail, DemoStudentFirstContactScenario.TeacherEmail, DemoStudentFirstBookingScenario.StudentEmail, DemoStudentFirstBookingScenario.TeacherEmail], []),
        new("student-returning", StandRole.Student,
            "A returning student with three confirmed visits, a booking on an upcoming class and the studio's proposal to move it to another one (S3).",
            ["demo-student-returning"],
            [DemoStudentReturningScenario.TenantSlug],
            [DemoStudentReturningScenario.StudentEmail, DemoStudentReturningScenario.TeacherEmail, DemoStudentReturningScenario.HostEmail], []),
        new("student-membership-ending", StandRole.Student,
            "A student whose membership is about to end: one visit left, or a few days.",
            ["demo-student-membership-ending"],
            [DemoStudentMembershipEndingScenario.TenantSlug],
            [DemoStudentMembershipEndingScenario.HostEmail, DemoStudentMembershipEndingScenario.FewVisitsStudentEmail, DemoStudentMembershipEndingScenario.FewDaysStudentEmail], []),
        new("student-debt", StandRole.Student,
            "A student who owes the studio for a class: booked in a studio that takes payment before the class, not paid, with a «pay by» moment (D25-W1: the debt as the product has it).",
            ["demo-student-debt"],
            [DemoStudentDebtScenario.TenantSlug],
            [DemoStudentDebtScenario.HostEmail, DemoStudentDebtScenario.StudentEmail], []),
        new("student-payments", StandRole.Student,
            "A student who has paid, been refunded and owes: a shop order paid in cash, one paid and given back, and a booked class nobody has paid — the person whose «Мої оплати» the help article walks (D9), with a student profile and a confirmed phone, so «Безпека» draws their contact switches.",
            ["demo-student-payments"],
            [DemoStudentPaymentsScenario.TenantSlug],
            [DemoStudentPaymentsScenario.HostEmail, DemoStudentPaymentsScenario.StudentEmail], []),
        new("student-google-sign-in-without-a-phone", StandRole.Student,
            "A student who signed in with Google and has no phone on the account, the shape of the accounts before DEC-391.",
            ["demo-student-google-no-phone"],
            [DemoStudentGoogleNoPhoneScenario.TenantSlug],
            [DemoStudentGoogleNoPhoneScenario.HostEmail, DemoStudentGoogleNoPhoneScenario.StudentEmail], []),

        // ── stand: what a verification pass or a capture needs, not one person's day ──
        new("stand-verification", StandRole.Stand,
            "The verification stand: one studio whose collaborations stand in every state, its memberships in every state, its classes, a teacher with nothing, and the relations a viewer can have to a class. Slug and e-mail domain are the marker.",
            ["verification-stand", "verification-stand-memberships", "verification-stand-extras", "verification-stand-classes", "verification-stand-states", "verification-stand-relations"],
            [VerificationStandScenario.Slug],
            [], [VerificationStandScenario.EmailDomain]),
        new("stand-mockups", StandRole.Stand,
            "The data the v3.1 mockup wave is drawn on: a studio and its empty twin, the operator queues, and a class of several parts that already happened.",
            ["mockups-v31", "mockups-operator-v31", "mockups-class-parts-v1"],
            [MockupsScenario.Slug, MockupsScenario.EmptySlug],
            [], [MockupsScenario.HostEmail[(MockupsScenario.HostEmail.IndexOf('@') + 1)..]]),
        new("stand-help-capture", StandRole.Stand,
            "What the help centre's capture run needs on top of the studios it reads: the rules row and an installed app of the studio of host-first-day, and a hall the studio of host-collaborations offers for rent. It adds rows to those two spaces, the demand near them and the three students who ask for it. A reset keeps those students and links them to the studio that stands then.",
            ["demo-help-articles"],
            [], [], []),
    ];

    // FlowOS#11048, layer 6 (D10) — the stands and the seed profile each boots with: the demo stand runs `demo`, staging runs `reference` (#3667). The catalogue does not keep a second list of «what the demo stand holds»:
    // a state is CARRIED by a stand when every scenario of the state runs in that stand's profile, so the demo stand's states are read off the profile and cannot drift from it.
    public static readonly IReadOnlyDictionary<string, string> StandProfiles = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["demo"] = "demo",
        ["staging"] = "reference",
    };

    // The stands whose boot seeds ALL of the state's data, in the order of StandProfiles' keys sorted. A state with no scenario carries nowhere (its data does not exist yet); a state only partly run by a profile is not carried by that stand,
    // because a reset of it there would create rows the stand's own boot never makes. The ops scheduler resets the states whose list holds «demo» every day (flowos-ops#2902).
    public static IReadOnlyList<string> StandsCarrying(StandState state) =>
        state.Scenarios.Count == 0
            ? []
            : [.. StandProfiles
                .OrderBy(p => p.Key, StringComparer.Ordinal)
                .Where(p => state.Scenarios.All(SeedProfile.ScenariosFor(p.Value).Contains))
                .Select(p => p.Key)];

    public static StandState? Find(string name) => All.FirstOrDefault(s => s.Name == name);

    // The state a scenario belongs to, or null for a cross-cutting one.
    public static StandState? StateOf(string scenario) => All.FirstOrDefault(s => s.Scenarios.Contains(scenario));
}
