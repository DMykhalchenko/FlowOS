using System.Security.Claims;
using FlowOS.Web.Components.Pages;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FlowOS.Tests.Component;

public sealed class DashboardCreateStudioTests : BunitContext
{
    public DashboardCreateStudioTests()
    {
        Services.AddAuthorization();
        Services.AddStudioStaffPolicy();
        Services.RemoveAll<IAuthorizationService>();
        Services.AddSingleton<IAuthorizationService, DenyAuthorizationService>();

        // DashboardPage now resolves IStringLocalizer (localized chrome, #1016).
        Services.AddLogging();
        Services.AddLocalization(options => options.ResourcesPath = "Resources");
    }

    [Fact]
    public void Dashboard_Offers_Create_Studio_When_User_Has_No_Studio_Access()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "user@example.com")], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<DashboardPage>());

        Assert.Contains("Create your studio", cut.Markup, StringComparison.Ordinal);

        var form = cut.Find("form.flow-create-studio");
        Assert.Equal("/account/create-studio", form.GetAttribute("action"));
        Assert.Equal("post", form.GetAttribute("method"));

        // Staff-only shortcuts must not be offered to a user without studio access.
        Assert.DoesNotContain("/admin/crm", cut.Markup, StringComparison.Ordinal);
    }

    private sealed class DenyAuthorizationService : IAuthorizationService
    {
        public Task<AuthorizationResult> AuthorizeAsync(
            ClaimsPrincipal user, object? resource, IEnumerable<IAuthorizationRequirement> requirements)
            => Task.FromResult(AuthorizationResult.Failed());

        public Task<AuthorizationResult> AuthorizeAsync(
            ClaimsPrincipal user, object? resource, string policyName)
            => Task.FromResult(AuthorizationResult.Failed());
    }
}
