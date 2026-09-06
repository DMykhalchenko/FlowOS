// SPDX-License-Identifier: Apache-2.0
using Xunit;

namespace FlowOS.Tests.Architecture;

/// <summary>
/// #5136, and it is the seam #5139 deliberately left open: Tesseract did not invent an endpoint to hang
/// a policy on before this door existed, and asked whoever built it to bring its own. This is that.
///
/// It guards the WIRING, in a separate file from `AnonymousAccountDoorsCarryARateLimitTests` because the
/// endpoints live in a different file — and read at source level for the same reason that one gives:
/// building the real host needs Identity, a DbContext and a database, and a guard nobody can run is not
/// a guard.
/// </summary>
public sealed class TelegramSignInDoorCarriesItsOwnRateLimitTests
{
    private static readonly string Endpoints =
        File.ReadAllText(Path.Combine(FindRepoRoot(), "src/Web/FlowOS.Web/Telegram/TelegramSignInEndpoints.cs"));

    private static readonly string AccountEndpoints =
        File.ReadAllText(Path.Combine(FindRepoRoot(), "src/Web/FlowOS.Web/Account/AccountEndpoints.cs"));

    [Fact]
    public void MintingANonce_IsRateLimited()
    {
        var registration = RegistrationOf(Endpoints, "/account/telegram-signin/start");

        Assert.Contains("RequireRateLimiting(\"telegram-signin\")", registration, StringComparison.Ordinal);
    }

    /// THREE doors, three jobs, three counters — and this is the half a "does it have a policy" test
    /// would miss. Login caps GUESSING an existing account, register caps CREATING one, this caps
    /// MINTING. Sharing any two lets a flood of one lock out another, which is exactly the defect
    /// flowos#5063 recorded and #5139 was written to not repeat.
    [Fact]
    public void TheThreeAnonymousDoors_DoNotShareACounter()
    {
        var mint = PolicyNameIn(RegistrationOf(Endpoints, "/account/telegram-signin/start"));
        var login = PolicyNameIn(RegistrationOf(AccountEndpoints, "/account/login"));
        var register = PolicyNameIn(RegistrationOf(AccountEndpoints, "/account/sign-in/phone"));

        Assert.NotEqual(mint, login);
        Assert.NotEqual(mint, register);
        Assert.NotEqual(login, register);
    }

    /// Control. Every assertion above reads a SLICE of a source file, and a slice that came back empty
    /// or over-long would make them pass or fail for reasons unrelated to rate limiting. This pins the
    /// reader itself: the mint registration must be found, be small, and not run into its neighbour.
    [Fact]
    public void TheRegistrationReader_ActuallyFindsTheRegistration()
    {
        var registration = RegistrationOf(Endpoints, "/account/telegram-signin/start");

        Assert.Contains("StartAsync", registration, StringComparison.Ordinal);
        Assert.Contains("AllowAnonymous()", registration, StringComparison.Ordinal);
        Assert.DoesNotContain("/account/telegram-signin/complete", registration, StringComparison.Ordinal);
    }

    private static string RegistrationOf(string source, string route)
    {
        var start = source.IndexOf($"MapPost(\"{route}\"", StringComparison.Ordinal);
        if (start < 0)
            start = source.IndexOf($"MapGet(\"{route}\"", StringComparison.Ordinal);

        Assert.True(start >= 0, $"{route} is not registered");

        var end = source.IndexOf(';', start);
        Assert.True(end > start, $"the {route} registration is not terminated");

        return source[start..end];
    }

    private static string PolicyNameIn(string registration)
    {
        const string marker = "RequireRateLimiting(\"";
        var start = registration.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(start >= 0, "the registration carries no rate-limit policy at all");

        var from = start + marker.Length;
        return registration[from..registration.IndexOf('"', from)];
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
