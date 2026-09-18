using System.Security.Claims;
using FlowOS.Web.Components.Layout;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

public sealed class MainLayoutTests : FlowOSTestContext
{
    public MainLayoutTests()
    {
        JSInterop.Setup<string>("flowosTheme.get").SetResult("light");
    }

    [Fact]
    public void Shell_Renders_Body_And_Chrome_For_Authenticated_User()
    {
        // This test verifies the shell scaffolding renders body content and key structural chrome.
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Studio admin"),
            new Claim("tenant_id", Guid.NewGuid().ToString())
        ], "test"));

        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<MainLayout>(layout => layout
                .Add(p => p.Body, (RenderFragment)(builder => builder.AddContent(0, "Page body")))));

        Assert.Contains("Page body", cut.Markup);
        Assert.Contains("flow-shell", cut.Markup);
        Assert.Contains("dock-wrap", cut.Markup);
    }

    // page-canon §1 (#2609): the top-bar right cluster is bell + one account-menu trigger now —
    // language/theme/sign-out/settings are no longer standalone header icons.
    [Fact]
    public void Header_Renders_Bell_And_AccountMenu_Only()
    {
        var cut = RenderShell();

        Assert.NotNull(cut.Find("a.flow-hact")); // the bell
        Assert.NotNull(cut.Find("button.fam-trigger")); // FlowAccountMenu's avatar trigger
        Assert.Empty(cut.FindAll("form.flow-lang-switch"));
        Assert.Empty(cut.FindAll("button.flow-theme-switch"));
        Assert.Empty(cut.FindAll("form.flow-logout-form"));
    }

    [Fact]
    public void Brand_Logo_Points_To_Calendar_Home_Route()
    {
        var cut = RenderShell();

        var brand = cut.Find("a.flow-brand");

        Assert.Equal("/calendar", brand.GetAttribute("href"));
    }

    // #5335 — Робочий простір replaced Стрічка as the dock's home key; being on /me/feed no longer lights
    // the dock at all, since Стрічка/Актуальне is now reached as an in-grid tile, not a dock destination.
    [Fact]
    public void DockNav_Workspace_Item_Is_Active_When_On_Workspace_Route()
    {
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("me/workspace");

        var cut = RenderShell();

        var workspace = cut.FindAll("a.dk-key")
            .Single(a => a.GetAttribute("href") == "/me/workspace");

        Assert.Contains("is-on", workspace.GetAttribute("class") ?? string.Empty);
        Assert.Equal("page", workspace.GetAttribute("aria-current"));
    }

    [Fact]
    public void DockNav_Workspace_Item_Is_Not_Active_On_Other_Routes()
    {
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("calendar");

        var cut = RenderShell();

        var workspace = cut.FindAll("a.dk-key")
            .Single(a => a.GetAttribute("href") == "/me/workspace");

        Assert.DoesNotContain("is-on", workspace.GetAttribute("class") ?? string.Empty);
        Assert.NotEqual("page", workspace.GetAttribute("aria-current"));
    }

    [Fact]
    public void DockNav_Renders_Three_Items_For_Authenticated_User()
    {
        var cut = RenderShell();

        var dock = cut.Find("nav.dock-wrap");
        Assert.NotNull(dock);

        var items = cut.FindAll("a.dk-key");
        Assert.Equal(3, items.Count);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderShell()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Studio admin"),
            new Claim("tenant_id", Guid.NewGuid().ToString())
        ], "test"));

        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<MainLayout>(layout => layout
                .Add(p => p.Body, (RenderFragment)(builder => builder.AddContent(0, "Page body")))));
    }
}
