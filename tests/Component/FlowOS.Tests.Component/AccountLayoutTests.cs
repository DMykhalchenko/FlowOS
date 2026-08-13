using System.Security.Claims;
using FlowOS.Web.Components.Layout;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2233 — the auth pages (AccountLayout) applied no forced theme, so an anonymous visitor with a
// dark preference saw the always-light landing flip to dark on /account/*. Auth is part of the
// public surface: force light for anonymous visitors (parity with LandingLayout #1990); an
// authenticated visitor keeps their own theme.
public sealed class AccountLayoutTests : FlowOSTestContext
{
    [Fact]
    public void AnonymousVisitor_ForcesLightTheme()
    {
        var cut = RenderLayout(authenticated: false);

        Assert.Equal("light", cut.Find(".account-shell").GetAttribute("data-theme"));
    }

    [Fact]
    public void AuthenticatedVisitor_DoesNotOverrideTheme()
    {
        var cut = RenderLayout(authenticated: true);

        Assert.Null(cut.Find(".account-shell").GetAttribute("data-theme"));
    }

    [Fact]
    public void RendersThemeToggle_OnAPublicSurface()
    {
        // #2234 — the auth surface is marked data-public-surface (theme.js honors an explicit stored
        // choice there) and carries the vanilla-JS theme toggle.
        var cut = RenderLayout(authenticated: false);

        Assert.True(cut.Find(".account-shell").HasAttribute("data-public-surface"));
        var toggle = cut.Find(".account-theme-toggle");
        Assert.True(toggle.HasAttribute("data-theme-toggle"));
    }

    // #2656 — the theme toggle moves to sit under the language switcher specifically on
    // /account/sign-in (SignInPage.razor renders its own copy there); AccountLayout's shared
    // card-top copy must not double up on that one page.
    [Fact]
    public void SuppressesOwnThemeToggle_OnSignInRoute()
    {
        var cut = RenderLayout(authenticated: false, path: "/account/sign-in");

        Assert.Empty(cut.FindAll(".account-theme-toggle"));
    }

    [Fact]
    public void RendersThemeToggle_OnOtherAccountRoutes()
    {
        var cut = RenderLayout(authenticated: false, path: "/account/forgot-password");

        Assert.NotEmpty(cut.FindAll(".account-theme-toggle"));
    }

    // #4042 — the suppress flag was resolved once from HttpContext at first render and never
    // revisited: a client-side (enhanced) navigation from an unsuppressed Account page into
    // /account/sign-in left it stale, rendering AccountLayout's own toggle alongside the sign-in
    // page's dedicated one. It must re-evaluate on every NavigationManager.LocationChanged, the same
    // way it already reacts to the initial path.
    [Fact]
    public void SuppressesOwnThemeToggle_AfterClientSideNavigationToSignIn()
    {
        var cut = RenderLayout(authenticated: false, path: "/account/forgot-password");
        Assert.NotEmpty(cut.FindAll(".account-theme-toggle"));

        Services.GetRequiredService<NavigationManager>().NavigateTo("/account/sign-in");

        Assert.Empty(cut.FindAll(".account-theme-toggle"));
    }

    // The reverse must also hold: leaving a suppressed route un-suppresses the toggle again, so an
    // Account page that needs it (everything except sign-in/onboarding/error) still gets one after
    // a client-side navigation away from sign-in.
    [Fact]
    public void RestoresOwnThemeToggle_AfterClientSideNavigationAwayFromSignIn()
    {
        var cut = RenderLayout(authenticated: false, path: "/account/sign-in");
        Assert.Empty(cut.FindAll(".account-theme-toggle"));

        Services.GetRequiredService<NavigationManager>().NavigateTo("/account/forgot-password");

        Assert.NotEmpty(cut.FindAll(".account-theme-toggle"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderLayout(
        bool authenticated, string path = "/account/forgot-password")
    {
        var identity = authenticated
            ? new ClaimsIdentity([new Claim(ClaimTypes.Name, "Test user")], "test")
            : new ClaimsIdentity();
        var authState = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(identity)));
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Path = path;

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CascadingValue<HttpContext>>(cascade => cascade
                .Add(p => p.Value, httpContext)
                .AddChildContent<AccountLayout>(layout => layout
                    .Add(p => p.Body, (RenderFragment)(builder => builder.AddContent(0, "Page body"))))));
    }
}
