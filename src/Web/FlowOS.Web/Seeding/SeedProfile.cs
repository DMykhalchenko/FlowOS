namespace FlowOS.Web.Seeding;

/// <summary>
/// Maps the <c>FLOWOS_SEED_PROFILE</c> value to the ordered scenario names to run. Pure and
/// unit-tested. Unknown / <c>off</c> / unset → no scenarios.
/// </summary>
internal static class SeedProfile
{
    public static IReadOnlyList<string> ScenariosFor(string? profile) => profile?.Trim().ToLowerInvariant() switch
    {
        "demo" or "dev-rich" => ["content-hub-showcase"],
        "multi-tenant" => ["content-hub-showcase"],
        _ => [],
    };
}
