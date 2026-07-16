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
        ],
        "multi-tenant" => ["content-hub-showcase"],
        // #2819 — the single-studio REFERENCE («эталон») profile: «Сінтез» / Маргарита Михальченко,
        // Хатха-йога on a 6-month schedule. Kept separate from "demo" so staging can carry only it.
        "reference" => ["reference-syntez"],
        _ => [],
    };
}
