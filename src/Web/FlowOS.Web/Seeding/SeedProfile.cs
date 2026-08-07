namespace FlowOS.Web.Seeding;

/// <summary>
/// Maps the <c>FLOWOS_SEED_PROFILE</c> value to the ordered scenario names to run. Pure and
/// unit-tested. Unknown / <c>off</c> / unset → no scenarios.
/// </summary>
internal static class SeedProfile
{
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
            // #3294 — the free-trial path (priced class + Free-mode trial policy + LiqPay connected) had no
            // seeded tenant able to satisfy even one of its four preconditions. Last, like the one above,
            // because it needs nothing from the others.
            "demo-trial-class",
            // #3667 — the stand that cannot age. In "demo" too, not only "reference": a local dev database
            // goes stale exactly the same way, and a fixture that exists only on staging is a fixture
            // nobody can reproduce a staging problem against.
            "demo-bookable-stand",
        ],
        "multi-tenant" => ["content-hub-showcase"],
        // #2819 — the single-studio REFERENCE («эталон») profile: «Синтез» / Маргарита Михальченко,
        // Хатха-йога on a 6-month schedule. Kept separate from "demo" so staging can carry only it.
        // #3667 — the reference studio is joined by a DEMO tenant carrying the upcoming paid classes, and
        // the two must not be confused: «Сінтез» stays exactly as #3356 ruled (no seeded schedule — its
        // owner authors it, or we never learn whether she can), while the stand supplies something
        // bookable so a client path can be walked at all. Staging measured 2026-08-06 as five slots, all
        // in the past, and an empty stand reads as broken booking rather than as an empty stand.
        "reference" => ["reference-syntez", "demo-bookable-stand"],
        _ => [],
    };
}
