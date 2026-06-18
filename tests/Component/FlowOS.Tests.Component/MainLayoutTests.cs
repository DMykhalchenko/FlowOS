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
    public void Should_Render_Tenant_Claim_From_Authentication_State()
    {
        var tenantId = Guid.NewGuid().ToString();
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Studio admin"),
            new Claim("tenant_id", tenantId)
        ], "test"));

        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<MainLayout>(layout => layout
                .Add(p => p.Body, (RenderFragment)(builder => builder.AddContent(0, "Page body")))));

        Assert.Contains(tenantId, cut.Markup);
        Assert.Contains("Studio admin", cut.Markup);
        Assert.Contains("Page body", cut.Markup);
    }

    [Fact]
    public void Dashboard_Nav_Item_Points_To_Dashboard_Route_Not_Public_Landing()
    {
        var cut = RenderShell();

        var dashboard = cut.FindAll("a.nav-island-btn")
            .Single(a => a.TextContent.Contains("Dashboard", StringComparison.Ordinal));

        Assert.Equal("/dashboard", dashboard.GetAttribute("href"));
    }

    [Fact]
    public void Dashboard_Nav_Item_Is_Active_When_On_Dashboard_Route()
    {
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("dashboard");

        var cut = RenderShell();

        var dashboard = cut.FindAll("a.nav-island-btn")
            .Single(a => a.TextContent.Contains("Dashboard", StringComparison.Ordinal));

        Assert.Contains("active", dashboard.GetAttribute("class") ?? string.Empty);
        Assert.Equal("page", dashboard.GetAttribute("aria-current"));
    }

    [Fact]
    public void Dashboard_Nav_Item_Is_Not_Active_On_Other_Admin_Routes()
    {
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("admin/crm");

        var cut = RenderShell();

        var dashboard = cut.FindAll("a.nav-island-btn")
            .Single(a => a.TextContent.Contains("Dashboard", StringComparison.Ordinal));

        Assert.DoesNotContain("active", dashboard.GetAttribute("class") ?? string.Empty);
        Assert.NotEqual("page", dashboard.GetAttribute("aria-current"));
    }

    [Fact]
    public void Island_Nav_Renders_For_Authenticated_User()
    {
        var cut = RenderShell();

        var island = cut.Find(".flow-nav-island");
        Assert.NotNull(island);

        var items = cut.FindAll("a.nav-island-btn");
        Assert.NotEmpty(items);
        Assert.DoesNotContain(".flow-nav-toggle", cut.Markup, StringComparison.Ordinal);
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
