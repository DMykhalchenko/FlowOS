using Bunit;
using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// #3850 — the auth funnel's locale/theme control must be in the SAME place on every page.
/// </summary>
/// <remarks>
/// <para>The defect this pins was invisible one page at a time, which is why it survived a ratification
/// and two follow-up fixes: <c>/account/sign-in</c> stacked the theme toggle under the language switcher
/// (#2656) while every sibling took a top-right toggle from <c>AccountLayout</c>, so each page looked
/// correct in isolation and the toggle jumped corner-to-corner the moment anyone navigated between two of
/// them. A per-page assertion reproduces exactly that blindness — so this asserts the shape ACROSS the
/// funnel, and the two halves are asserted together: presence alone passed under the defect too.</para>
/// <para>The negative half matters as much. <c>AccountLayout</c> is shared with
/// <c>/onboarding/*</c> and <c>/error/*</c>, which want no toggle at all (#2683); before #3850 that was a
/// suppress-list on the layout, and keeping that list in step with the render path is what #2674 and
/// #4042 both failed at. <see cref="AccountLayoutTests"/> holds that half — a layout that renders no
/// toggle cannot hold a stale flag about one.</para>
/// </remarks>
public sealed class AuthFunnelLangThemeTests : FlowOSTestContext
{
    // Sign-in is the page the stacked treatment was ratified on (#2656) and the only one that reads
    // the auth schemes, so it needs the one service the others don't. No scheme is registered: the
    // socials sheet is not what this asserts, and an empty provider is the honest default for a test
    // context that configures no external provider.
    [Fact]
    public void SignIn_StacksThemeToggleUnderTheLanguageSwitcher()
    {
        var schemes = Substitute.For<IAuthenticationSchemeProvider>();
        schemes.GetAllSchemesAsync().Returns(Task.FromResult<IEnumerable<AuthenticationScheme>>([]));
        Services.AddSingleton(schemes);

        AssertStackedUnit<SignInPage>("/account/sign-in");
    }

    [Fact]
    public void ForgotPassword_StacksThemeToggleUnderTheLanguageSwitcher() =>
        AssertStackedUnit<ForgotPasswordPage>("/account/forgot-password");

    [Fact]
    public void ResetPassword_StacksThemeToggleUnderTheLanguageSwitcher() =>
        AssertStackedUnit<ResetPasswordPage>("/account/reset-password?email=a@b.c&token=t");

    [Fact]
    public void VerifyEmail_StacksThemeToggleUnderTheLanguageSwitcher() =>
        AssertStackedUnit<VerifyEmailPage>("/account/verify-email");

    [Fact]
    public void SignOut_StacksThemeToggleUnderTheLanguageSwitcher() =>
        AssertStackedUnit<SignOutPage>("/account/sign-out");

    [Fact]
    public void TenantUnavailable_StacksThemeToggleUnderTheLanguageSwitcher() =>
        AssertStackedUnit<TenantUnavailablePage>("/account/tenant-unavailable");

    [Fact]
    public void CompleteFacebookSignup_StacksThemeToggleUnderTheLanguageSwitcher() =>
        AssertStackedUnit<CompleteFacebookSignupPage>("/account/complete-facebook-signup");

    private void AssertStackedUnit<TPage>(string url) where TPage : IComponent
    {
        // TenantUnavailablePage reads the signed-in user's tenant; the others never ask.
        Services.AddSingleton<Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider>(new SignedInOwner());
        Services.GetRequiredService<NavigationManager>().NavigateTo($"http://localhost{url}");

        var cut = Render<TPage>();

        // One toggle, and it is INSIDE the util row — not a second copy somewhere above the card. Two
        // toggles is the shape #2674 and #4042 shipped, and both were functional, so counting is the
        // only assertion that sees them.
        Assert.Single(cut.FindAll("[data-theme-toggle]"));
        Assert.Single(cut.FindAll(".auth-util .auth-lang-theme > button[data-theme-toggle]"));

        // The switcher must be the FIRST child of the stack: the ratified unit is EN|UA with the toggle
        // ~6px beneath it (#2656/#2734), and a stack in the other order satisfies every count above.
        var stack = cut.Find(".auth-util .auth-lang-theme");
        var children = stack.Children.ToArray();
        Assert.Equal(2, children.Length);
        Assert.Contains("flow-lang-switch", children[0].ClassName ?? string.Empty);
        Assert.True(children[1].HasAttribute("data-theme-toggle"));

        // The button labels itself; its two glyphs are decorative, so neither may announce over it (#2790).
        Assert.Equal("Toggle theme", children[1].GetAttribute("aria-label"));
    }
}
