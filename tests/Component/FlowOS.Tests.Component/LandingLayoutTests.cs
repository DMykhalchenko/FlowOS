using System.Security.Claims;
using FlowOS.Web.Components.Layout;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Xunit;

namespace FlowOS.Tests.Component;

// #1990 — LandingLayout forced data-theme="light" on .lp-root unconditionally, silently overriding
// an authenticated visitor's actual theme (the CSS custom properties re-cascade from the nearest
// [data-theme] ancestor, so the html-level theme.js value was shadowed for anything under .lp-root).
// Anonymous marketing visits (Home, public studio/practitioner pages) must stay always-light by design.
public sealed class LandingLayoutTests : FlowOSTestContext
{
    [Fact]
    public void AnonymousVisitor_ForcesLightTheme()
    {
        var cut = RenderLayout(authenticated: false);

        Assert.Equal("light", cut.Find(".lp-root").GetAttribute("data-theme"));
    }

    [Fact]
    public void AuthenticatedVisitor_DoesNotOverrideTheme()
    {
        var cut = RenderLayout(authenticated: true);

        Assert.Null(cut.Find(".lp-root").GetAttribute("data-theme"));
    }

    [Fact]
    public void Exposes_Language_Switcher_On_Every_Public_Page()
    {
        // #3600 — every public page under LandingLayout, not just Home, needs a locale switch.
        // Moved here from Home's own render because it is now the layout's responsibility, not
        // each page's: a page-level render (`Render<Home>()`) no longer includes it.
        var cut = RenderLayout(authenticated: false);

        Assert.Single(cut.FindAll("form.flow-lang-switch"));
        Assert.Single(cut.FindAll("button.flow-lang-cycle"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderLayout(bool authenticated)
    {
        var identity = authenticated
            ? new ClaimsIdentity([new Claim(ClaimTypes.Name, "Test user")], "test")
            : new ClaimsIdentity();
        var authState = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(identity)));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<LandingLayout>(layout => layout
                .Add(p => p.Body, (RenderFragment)(builder => builder.AddContent(0, "Page body")))));
    }
}
