using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Pages;
using FlowOS.Web.Components.Shared;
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

        // DashboardPage renders FlowIcon; register IIconRegistry to avoid injection errors.
        Services.AddSingleton<IIconRegistry, IconRegistry>();
    }

    [Fact]
    public void Dashboard_Offers_Expand_Role_When_User_Has_No_Studio_Access()
    {
        // A staff user (Teacher role) reaches the dashboard; without studio access they still
        // get the expand-role CTA. Pure students are redirected to the feed (covered elsewhere).
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "user@example.com"), new Claim(ClaimTypes.Role, FlowOSRoles.Teacher)], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<DashboardPage>());

        // Non-studio users see an "expand your presence" CTA leading to settings.
        var activateLink = cut.Find("a[href='/me/settings']");
        Assert.NotNull(activateLink);

        // Admin shortcuts must not be offered to a user without studio access.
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
