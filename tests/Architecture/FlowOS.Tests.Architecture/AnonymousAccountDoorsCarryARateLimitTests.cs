// SPDX-License-Identifier: Apache-2.0
using Xunit;

namespace FlowOS.Tests.Architecture;

/// <summary>
/// #5139. The defect was not a wrong limit — it was NO policy on /account/login and /account/register,
/// with Identity lockout (per ACCOUNT) mistaken for cover against one source walking many accounts.
/// Feature #5132 makes that walk worth doing, because a phone-number key turns "does this account
/// exist" into a question you ask by posting a number.
///
/// This guards the WIRING, which is the half that was missing and the half a behavioural test cannot
/// reach: AccountDoorRateLimitTests exercises the policies through the real middleware, but it maps
/// its own endpoints to do so, so deleting `.RequireRateLimiting(...)` from the real registration
/// leaves it green. Read at source level for the same reason — building the real host needs Identity,
/// a DbContext and a database, and a guard nobody can run is not a guard.
/// </summary>
public sealed class AnonymousAccountDoorsCarryARateLimitTests
{
    private static readonly string AccountEndpoints =
        File.ReadAllText(Path.Combine(FindRepoRoot(), "src/Web/FlowOS.Web/Account/AccountEndpoints.cs"));

    [Theory]
    [InlineData("/account/login", "account-login")]
    // #5236 / DEC-121 (its SMS-only ruling 2 is DEC-122's) — /account/register is gone as a POST: the door is the phone number now, in two
    // steps. Step two carries "phone-otp-verify" rather than "account-register" because guessing a code
    // and asking for one are different abuse shapes; without this row, deleting its RequireRateLimiting
    // left every test green — the exact wiring gap this guard exists for.
    [InlineData("/account/sign-in/phone", "account-register")]
    [InlineData("/account/sign-in/phone/confirm", "phone-otp-verify")]
    [InlineData("/account/sign-in/phone/resend", "account-register")]
    public void TheDoor_IsRegisteredWithItsOwnRateLimitPolicy(string route, string policy)
    {
        var registration = RegistrationOf(route);

        Assert.Contains($"RequireRateLimiting(\"{policy}\")", registration, StringComparison.Ordinal);
    }

    /// The two doors do two jobs — login caps GUESSING an existing account, register caps CREATING new
    /// ones — so they must not share a counter. #5063 is why this is asserted and not merely intended:
    /// there, one counter quietly came to serve two purposes while still carrying the number that was
    /// picked for the first. A shared policy name here would also let a login flood lock out
    /// legitimate registration.
    [Fact]
    public void TheTwoDoors_DoNotShareOneCounter()
    {
        var login = PolicyNameIn(RegistrationOf("/account/login"));
        var register = PolicyNameIn(RegistrationOf("/account/sign-in/phone"));

        Assert.NotEqual(login, register);
    }

    /// Control. Every assertion above reads a slice of a source file, and a slice that came back empty
    /// or wrong would make the guards above pass or fail for reasons unrelated to rate limiting. This
    /// pins the reader itself: the login registration must be found, be small, and carry the marker
    /// every account POST here carries.
    [Fact]
    public void TheRegistrationReader_ActuallyFindsTheRegistration()
    {
        var registration = RegistrationOf("/account/login");

        Assert.Contains("HandleLogin", registration, StringComparison.Ordinal);
        Assert.Contains("DisableAntiforgery()", registration, StringComparison.Ordinal);
        Assert.DoesNotContain("/account/sign-in/phone", registration, StringComparison.Ordinal);
    }

    // One registration runs from its own MapPost line to the `;` that ends the chained call.
    private static string RegistrationOf(string route)
    {
        var start = AccountEndpoints.IndexOf($"MapPost(\"{route}\"", StringComparison.Ordinal);
        Assert.True(start >= 0, $"{route} is not registered in AccountEndpoints.cs");

        var end = AccountEndpoints.IndexOf(';', start);
        Assert.True(end > start, $"the {route} registration is not terminated");

        return AccountEndpoints[start..end];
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
