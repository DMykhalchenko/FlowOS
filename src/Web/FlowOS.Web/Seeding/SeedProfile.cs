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
        ],
        "multi-tenant" => ["content-hub-showcase"],
        // #2819 — the single-studio REFERENCE («эталон») profile: «Синтез» / Маргарита Михальченко,
        // Хатха-йога on a 6-month schedule. Kept separate from "demo" so staging can carry only it.
        "reference" => ["reference-syntez"],
        _ => [],
    };
}
