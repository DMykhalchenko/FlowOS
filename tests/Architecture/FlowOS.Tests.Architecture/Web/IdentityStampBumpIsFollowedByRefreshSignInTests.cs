// SPDX-License-Identifier: Apache-2.0
using Xunit;

namespace FlowOS.Tests.Architecture;

/// <summary>
/// #5407 — users were silently signed out roughly 30 minutes after completing their profile.
/// HandleCompleteProfile then called SetEmailAsync (it asks for no e-mail since #13550), which bumps the Identity SecurityStamp exactly like
/// SetUserNameAsync/ChangePasswordAsync/UpdateSecurityStampAsync do everywhere else in this file, but
/// never called SignInManager.RefreshSignInAsync afterward — so the still-live cookie's stamp went
/// stale and SecurityStampValidator's next periodic check signed the person out. The same bug shape
/// was found once already, in the now-deleted /account/update-phone-number door. This guards the
/// whole class of defect at source level rather than the one instance, so a stamp-bumping call added
/// to a handler without its matching refresh fails the build instead of shipping quietly.
/// </summary>
public sealed class IdentityStampBumpIsFollowedByRefreshSignInTests
{
    private static readonly string AccountEndpoints =
        File.ReadAllText(Path.Combine(FindRepoRoot(), "src/Web/FlowOS.Web/Account/AccountEndpoints.cs"));

    private static readonly string[] StampBumpMarkers =
    [
        "SetEmailAsync", "SetUserNameAsync", "SetPhoneNumberAsync", "UpdateSecurityStampAsync",
        "ChangePasswordAsync",
    ];

    // Every handler below calls one of Identity's stamp-bumping UserManager members on an ALREADY
    // signed-in user, and must therefore also call SignInManager.RefreshSignInAsync somewhere in the
    // same method body — the pairing this file's own "SetEmailAsync bumps the SecurityStamp" comments
    // document by hand. (HandleResetPassword and HandleForgotPasswordPhoneConfirm also call a
    // stamp-bumping member, but the caller holds no session yet — nothing to refresh — so they are
    // deliberately not in this list.)
    [Theory]
    [InlineData("HandleChangePassword")]
    // #8379 — the write moved out of HandleChangeEmail into the helper both of its doors (password, SMS code) end in.
    [InlineData("ApplyEmailChangeAsync")]
    [InlineData("HandleChangePhoneNumberConfirm")]
    public void HandlerThatBumpsTheSecurityStamp_AlsoRefreshesTheSignIn(string methodName)
    {
        var body = BodyOf(methodName);

        var bumpsStamp = StampBumpMarkers.Any(marker => body.Contains(marker, StringComparison.Ordinal));
        Assert.True(bumpsStamp,
            $"{methodName} no longer calls a recognised stamp-bumping member — update this test's " +
            "marker list and InlineData if the API it uses changed, rather than removing the case.");

        Assert.Contains("RefreshSignInAsync", body, StringComparison.Ordinal);
    }

    /// Control. The extractor below is what every assertion above depends on, so it is pinned on its
    /// own: a slice that came back empty, truncated, or drawn from the wrong method would make the
    /// guard above pass or fail for reasons unrelated to sign-in refresh.
    [Fact]
    public void TheBodyReader_ActuallyFindsTheWholeMethod()
    {
        var body = BodyOf("HandleCompleteProfile");

        Assert.Contains("display_name_required", body, StringComparison.Ordinal);
        Assert.Contains("no_profile", body, StringComparison.Ordinal);
        Assert.DoesNotContain("HandleCreateStudio", body, StringComparison.Ordinal);
    }

    // One method body runs from its declaration's opening brace to the closing brace at the same
    // nesting depth — unlike a MapPost registration, a method body cannot be sliced to the next ';'.
    private static string BodyOf(string methodName)
    {
        var signature = AccountEndpoints.IndexOf($" {methodName}(", StringComparison.Ordinal);
        Assert.True(signature >= 0, $"{methodName} is not declared in AccountEndpoints.cs");

        var openBrace = AccountEndpoints.IndexOf('{', signature);
        Assert.True(openBrace >= 0, $"{methodName}'s body was not found");

        var depth = 0;
        for (var i = openBrace; i < AccountEndpoints.Length; i++)
        {
            if (AccountEndpoints[i] == '{')
                depth++;
            else if (AccountEndpoints[i] == '}')
            {
                depth--;
                if (depth == 0)
                    return AccountEndpoints[openBrace..(i + 1)];
            }
        }

        throw new InvalidOperationException($"{methodName}'s body was never closed");
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
