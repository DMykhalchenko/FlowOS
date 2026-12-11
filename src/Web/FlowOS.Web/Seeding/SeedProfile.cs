// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Seeding;

/// <summary>
/// Maps the <c>FLOWOS_SEED_PROFILE</c> value to the ordered scenario names to run. Pure and
/// unit-tested. <c>off</c> / unset → no scenarios, deliberately and silently.
///
/// An UNRECOGNISED value is a different thing and is no longer folded in with those
/// (flowos-ops#1085): a typo — `referance`, `ref`, a stray quote out of a `.env` — used to select the
/// empty list, exactly like a deliberate `off`, and the boot then looked completely normal. That is
/// the same defect one layer up from the one that issue is about, where a compose `${…:-demo}`
/// chose `demo` for a staging environment that had not said, and every reference-tenant top-up
/// written for that environment (FlowOS#3653/#3721/#3724) was inert for months with nothing
/// announcing it. <see cref="IsRecognised"/> is what lets the caller be loud about it.
/// </summary>
internal static class SeedProfile
{
    // #6764 — what shipped after the studio-host scenarios: collaboration states, hoteling (a lease, the
    // classes taught under it, the rent they raised), learning plans of both owner kinds, the teacher with
    // no studio, what students and that teacher send each other, and a studio's client list (unlimited and
    // counted memberships, inactive and reactivated clients). Each provisions its own tenant or account
    // and needs nothing from the others, except that demo-teacher-students reads the studio-less teacher
    // demo-solo-teacher creates and so stays after it. Shared by `demo` and `reference` so the two cannot
    // drift: staging runs `reference` (#3667), and a scenario that only `demo` named was a scenario no
    // staging walk-through could reach.
    private static readonly string[] PractitionerPlatformScenarios =
    [
        "demo-collaboration",
        // #10061: every collaboration state, paused included, for a board verification pass; its marker is the slug and the e-mail domain.
        "verification-stand",
        "verification-stand-memberships",
        // #10061: a teacher with no collaborations and a studio-less teacher with a priced class — the two states the staging run could not reach.
        "verification-stand-extras",
        // #10134: the studio schedule of tenant vstand (upcoming classes, the first-class policy) — what /s/vstand/classes needs to be measured.
        "verification-stand-classes",
        // #10125: the states the #8226 verification could not measure (a class with a hall and a named teacher, a payable booking, a waitlist place, ...), each for a named account.
        "verification-stand-states",
        // #10657: the relations of a viewer to a class (a follower, the owner booked on a teacher's class, an individual and a studio-less class with a student);
        // builds on the classes of verification-stand-states and verification-stand-extras, so it stays after both.
        "verification-stand-relations",
        "demo-hoteling",
        "demo-learning-plans",
        "demo-solo-teacher",
        "demo-teacher-students",
        "demo-studio-clients",
        // D52-H3 (#9893): the rules row of demo-s7 and the hall demo-collab offers for rent — what the help capture run needs. Reads two tenants the scenarios above
        // (and demo-host-activation) made, and skips whichever is absent.
        "demo-help-articles",
        // #8334: the shop of demo-s7 — four products (one low on stock) and two new orders, what the boards Shop / ShopIssue need to be compared. Skips when demo-s7 is absent.
        "demo-host-shop",
        // Last: confirms the synthetic phone of every account the scenarios above (and the older ones) made.
        "demo-synthetic-phones",
    ];

    public static IReadOnlyList<string> ScenariosFor(string? profile) => profile?.Trim().ToLowerInvariant() switch
    {
        "demo" or "dev-rich" =>
        [
            "content-hub-showcase",
            "demo-teacher-activation",
            "demo-teacher-pre-host",
            "demo-host-activation",
            "demo-student-first-contact",
            "demo-student-first-booking",
            "demo-student-returning",
            "demo-teacher-regular-cycle",
            "demo-host-filling",
            "demo-studios-with-schedule",
            // #3127 — the money path (book on a membership -> present -> seal -> visit drawn) had no
            // seeded data able to execute it. Last, because it needs nothing from the others.
            "demo-membership-consumption",
            // #11048 (D4a) — a membership that is about to end, for the state «student-membership-ending».
            "demo-student-membership-ending",
            // #11048 (D4a) — a booking that waits for payment before the class, for the state «student-debt».
            "demo-student-debt",
            // #11048 (D4a, D9) — the student who has paid, been refunded and owes, for the state «student-payments» (the help article «Мої оплати»).
            "demo-student-payments",
            // #11048 (D4a) — an account with a Google login and no phone, for the state «student-google-sign-in-without-a-phone».
            "demo-student-google-no-phone",
            // #11048 (D4a) — a class booked to capacity with a waitlist, for the state «host-evening-with-a-full-room».
            "demo-host-full-room",
            // #11048 (D4a) — what a studio is owed and owes back, for the state «host-debts-and-refunds».
            "demo-host-debts-and-refunds",
            // #11012/#11046/#11183 — a closed booking gate, two online acquirers and a connected bot, for the state «host-gates-and-acquirers».
            "demo-host-gates-and-acquirers",
            // #11048 (D8) — the first prod-like state: an owner who does not teach, accounts of before DEC-391, records of before the fix of #11044.
            "demo-host-prod-like",
            // #3294 — the free-trial path (priced class + Free-mode trial policy + LiqPay connected) had no
            // seeded tenant able to satisfy even one of its four preconditions. Last, like the one above,
            // because it needs nothing from the others.
            "demo-trial-class",
            // #3667 — the stand that cannot age. In "demo" too, not only "reference": a local dev database
            // goes stale exactly the same way, and a fixture that exists only on staging is a fixture
            // nobody can reproduce a staging problem against.
            "demo-bookable-stand",
            .. PractitionerPlatformScenarios,
        ],
        "multi-tenant" => ["content-hub-showcase"],
        // #7289 — the data the v3.1 mockup wave (docs/ui/redesign/mockup-wave-1.md) is drawn on. Its own profile so
        // `demo` stays exactly what it was: deterministic names and dates relative to this week, no rubbish rows,
        // and no Hybrid or paused class (neither exists in the domain yet).
        "mockups" => ["mockups-v31", "mockups-operator-v31", "mockups-class-parts-v1"],
        // #2819 — the single-studio REFERENCE («эталон») profile: «Синтез» / its founder,
        // Хатха-йога on a 6-month schedule. Kept separate from "demo" so «Синтез» is never mixed into the
        // demo studios; staging runs this profile, and (#6764) also carries the practitioner-platform
        // scenarios beside the stand — separate tenants and accounts, so «Синтез» itself is untouched.
        // #3667 — the reference studio is joined by a DEMO tenant carrying the upcoming paid classes, and
        // the two must not be confused: «Синтез» stays exactly as #3356 ruled (no seeded schedule — its
        // owner authors it, or we never learn whether she can), while the stand supplies something
        // bookable so a client path can be walked at all. Staging measured 2026-08-06 as five slots, all
        // in the past, and an empty stand reads as broken booking rather than as an empty stand.
        // A second tenant that looks like «Синтез» for the screen takes of its ads (flowos-marketing#234): reads the street from the reference configuration, which only a staging-like profile has,
        // so it is not in `demo`.
        // #12666: S5 is the rest of the state «teacher-solo-regular-cycle» (the studio-less teacher is already in PractitionerPlatformScenarios), so staging carries the whole state and the teacher's-abonement help article can be photographed there.
        "reference" => ["reference-syntez", "demo-bookable-stand", "demo-syntez-ad", "demo-teacher-regular-cycle", .. PractitionerPlatformScenarios],
        _ => [],
    };

    /// Whether this value is one this code knows. Empty / unset and <c>off</c> are recognised — they
    /// mean "seed nothing", which is a legitimate answer and the common one outside dev. Anything else
    /// that selects no scenarios is a value nobody spelled correctly, and the caller says so out loud
    /// rather than seeding nothing quietly (flowos-ops#1085).
    public static bool IsRecognised(string? profile) => profile?.Trim().ToLowerInvariant() switch
    {
        null or "" or "off" => true,
        var known => ScenariosFor(known).Count > 0,
    };
}
