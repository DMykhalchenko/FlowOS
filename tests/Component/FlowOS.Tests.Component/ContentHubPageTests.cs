using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Pages.Admin.Content;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Radzen;

namespace FlowOS.Tests.Component;

public sealed class ContentHubPageTests : FlowOSTestContext
{
    public ContentHubPageTests()
    {
        Services.AddRadzenComponents();
    }

    [Fact]
    public void Should_Render_Prepared_Shell_When_Tenant_Present()
    {
        var cut = RenderContentHubPage(Guid.NewGuid());

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Content Hub", cut.Markup);
            Assert.Contains("Content Hub is being prepared", cut.Markup);
            Assert.Contains("Drafts", cut.Markup);
            Assert.Contains("Published", cut.Markup);
            Assert.DoesNotContain("Access unavailable", cut.Markup);
        });
    }

    [Fact]
    public void Should_Render_Forbidden_State_When_No_Tenant_Context()
    {
        var cut = RenderContentHubPage(tenantId: null);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Access unavailable", cut.Markup);
            Assert.DoesNotContain("Content Hub is being prepared", cut.Markup);
        });
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderContentHubPage(Guid? tenantId)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, "Receptionist"),
            new(ClaimTypes.Role, FlowOSRoles.Receptionist)
        };
        if (tenantId is { } id)
            claims.Add(new Claim("tenant_id", id.ToString()));

        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<ContentHubPage>());
    }
}
