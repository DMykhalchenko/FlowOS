namespace FlowOS.UI.E2E.Tests.Infrastructure;

/// <summary>
/// The sign-in credentials every authenticated E2E scenario needs, and the single gate
/// that decides what happens when they are absent.
///
/// The gate SKIPS — it never returns a sentinel the caller can quietly ignore. An early
/// return from an xUnit test method is a PASS, so a suite guarded that way reports success
/// for every test it did not run (#3390: 17 tests across 7 files were green and had never
/// signed anyone in, booked anything, or compared a pixel).
/// </summary>
public static class E2ECredentials
{
    public static string? Email => Environment.GetEnvironmentVariable("FLOWOS_E2E_EMAIL");

    public static string? Password => Environment.GetEnvironmentVariable("FLOWOS_E2E_PASSWORD");

    public static bool ArePresent =>
        !string.IsNullOrWhiteSpace(Email) && !string.IsNullOrWhiteSpace(Password);

    /// <summary>
    /// Returns the credentials, or skips the calling test when they are absent.
    /// The caller must be a <c>[SkippableFact]</c> / <c>[SkippableTheory]</c>.
    /// </summary>
    public static (string Email, string Password) RequireOrSkip()
    {
        Skip.IfNot(
            ArePresent,
            "FLOWOS_E2E_EMAIL / FLOWOS_E2E_PASSWORD are not set — this test needs a signed-in user. " +
            "Set both (see AGENTS.md → Testing and Quality) to run it.");

        return (Email!, Password!);
    }
}
