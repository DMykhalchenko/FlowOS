using System.Globalization;
using System.Security.Claims;
using FlowOS.Web.Components.Layout;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace FlowOS.Tests.Component;

public sealed class MainLayoutLocalizationTests : FlowOSTestContext
{
    public MainLayoutLocalizationTests()
    {
        JSInterop.Setup<string>("flowosTheme.get").SetResult("light");
    }

    [Theory]
    [InlineData("en", "Workspace", "Calendar")]
    [InlineData("uk", "Робочий простір", "Календар")]
    public void NavLabels_RenderInResolvedCulture(string culture, string workspace, string calendar)
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);

            var cut = RenderShell();

            var links = cut.FindAll("a.dk-key").Select(a => a.TextContent.Trim()).ToList();
            Assert.Contains(links, t => t.Contains(workspace, StringComparison.Ordinal));
            Assert.Contains(links, t => t.Contains(calendar, StringComparison.Ordinal));
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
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
