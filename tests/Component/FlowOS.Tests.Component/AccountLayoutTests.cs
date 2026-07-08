using System.Security.Claims;
using FlowOS.Web.Components.Layout;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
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

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderLayout(bool authenticated)
    {
        var identity = authenticated
            ? new ClaimsIdentity([new Claim(ClaimTypes.Name, "Test user")], "test")
            : new ClaimsIdentity();
        var authState = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(identity)));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<AccountLayout>(layout => layout
                .Add(p => p.Body, (RenderFragment)(builder => builder.AddContent(0, "Page body")))));
    }
}
