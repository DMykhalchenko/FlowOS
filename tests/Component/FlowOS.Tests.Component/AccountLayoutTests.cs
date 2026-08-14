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

    // #2234 — the auth surface is marked data-public-surface, which is what tells theme.js to honor
    // an explicit stored choice here instead of forcing the anonymous default.
    [Fact]
    public void MarksThePublicSurface()
    {
        var cut = RenderLayout(authenticated: false);

        Assert.True(cut.Find(".account-shell").HasAttribute("data-public-surface"));
    }

    // #3850 — the layout owned a top-right theme toggle and suppressed it per-route: on
    // /account/sign-in (which stacked its own under the language switcher, #2656) and outright on
    // /onboarding and /error (#2683). The owner ruling made the stacked treatment the norm, so the
    // toggle moved into each page's own .auth-util row (AuthLangTheme) and the layout renders none.
    // The suppress-list is what produced #2674 and #4042; a layout with no toggle cannot have a
    // stale flag about one. These two assert the removal on both sides of the retired split.
    [Theory]
    [InlineData("/account/sign-in")]
    [InlineData("/account/forgot-password")]
    [InlineData("/onboarding/host")]
    [InlineData("/error/404")]
    public void RendersNoThemeToggle_OnAnyRoute(string path)
    {
        var cut = RenderLayout(authenticated: false, path: path);

        Assert.Empty(cut.FindAll("[data-theme-toggle]"));
    }

    [Fact]
    public void RendersNoThemeToggle_AfterClientSideNavigation()
    {
        var cut = RenderLayout(authenticated: false, path: "/account/forgot-password");

        Services.GetRequiredService<NavigationManager>().NavigateTo("/account/sign-in");

        Assert.Empty(cut.FindAll("[data-theme-toggle]"));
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
