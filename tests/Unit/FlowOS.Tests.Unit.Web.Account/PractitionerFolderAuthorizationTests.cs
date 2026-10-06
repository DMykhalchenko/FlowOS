// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

/// <summary>
/// Regression for #4376 / #4386 — a host-only account got a hard 403 on host-facing Practitioner
/// pages before each page's own tenant-based forbidden state ever ran.
/// </summary>
/// <remarks>
/// Root cause: <c>Components/Pages/Practitioner/_Imports.razor</c> applies one <c>[Authorize]</c>
/// to every page in the folder via <c>@attribute</c>, and Blazor's <c>AuthorizeRouteView</c> combines
/// every <c>[Authorize]</c> attribute on a component the same way ASP.NET Core MVC does —
/// <see cref="AuthorizationPolicy.CombineAsync(IAuthorizationPolicyProvider, IEnumerable{IAuthorizeData})"/>,
/// which ANDs every attribute's requirements. A bUnit render of the page bypasses this entirely
/// (it renders the component directly, not through the router), which is why the existing
/// <c>CreateStudioInstructorPageTests</c> component suite passed the whole time — this exercises the
/// same combine path the router actually uses instead.
/// </remarks>
public class PractitionerFolderAuthorizationTests
{
    private static readonly IAuthorizationPolicyProvider PolicyProvider =
        new ServiceCollection()
            .AddLogging()
            .AddAuthorization(FlowOSAuthorizationPolicies.Configure)
            .BuildServiceProvider()
            .GetRequiredService<IAuthorizationPolicyProvider>();

    private static readonly IAuthorizationService AuthorizationService =
        new ServiceCollection()
            .AddLogging()
            .AddAuthorization(FlowOSAuthorizationPolicies.Configure)
            .BuildServiceProvider()
            .GetRequiredService<IAuthorizationService>();

    private static ClaimsPrincipal SignedInAs(params string[] roles) =>
        new(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "someone@flowos.local"), .. roles.Select(r => new Claim(ClaimTypes.Role, r))],
            authenticationType: "Test"));

    private static async Task<AuthorizationResult> AuthorizeComponentAsync(Type componentType, ClaimsPrincipal user)
    {
        var authorizeData = componentType.GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
            .Cast<IAuthorizeData>()
            .ToList();

        Assert.NotEmpty(authorizeData); // otherwise this proves nothing — see the "empty guard" control below

        var combined = await AuthorizationPolicy.CombineAsync(PolicyProvider, authorizeData);
        Assert.NotNull(combined);

        return await AuthorizationService.AuthorizeAsync(user, resource: null, combined!);
    }

    [Fact]
    public async Task CreateStudioInstructorPage_AdmitsAHostOnlyAccount()
    {
        var result = await AuthorizeComponentAsync(typeof(CreateStudioInstructorPage), SignedInAs(FlowOSRoles.Host));

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task CreateStudioInstructorPage_StillAdmitsATeacherOnlyAccount()
    {
        var result = await AuthorizeComponentAsync(typeof(CreateStudioInstructorPage), SignedInAs(FlowOSRoles.Teacher));

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task CreateStudioInstructorPage_StillRefusesAStudentOnlyAccount()
    {
        var result = await AuthorizeComponentAsync(typeof(CreateStudioInstructorPage), SignedInAs(FlowOSRoles.Student));

        Assert.False(result.Succeeded);
    }

    // #4386 — these seven pages read as host actions by their own code (roster/venue/calendar/
    // collaboration management on the host's own studio) and dropped their re-narrowing @attribute,
    // so they now inherit the folder default (PractitionerOrHost) instead of Teacher-only.
    [Theory]
    [InlineData(typeof(VenuesPage))]
    [InlineData(typeof(SpacesPage))]
    [InlineData(typeof(HostCalendarPage))]
    [InlineData(typeof(InstructorsPage))]
    [InlineData(typeof(CollaborationsPage))]
    [InlineData(typeof(CreateHallPage))]
    [InlineData(typeof(InviteCollaborationPage))]
    public async Task WidenedHostPage_AdmitsAHostOnlyAccount(Type pageType)
    {
        var result = await AuthorizeComponentAsync(pageType, SignedInAs(FlowOSRoles.Host));

        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData(typeof(VenuesPage))]
    [InlineData(typeof(SpacesPage))]
    [InlineData(typeof(HostCalendarPage))]
    [InlineData(typeof(InstructorsPage))]
    [InlineData(typeof(CollaborationsPage))]
    [InlineData(typeof(CreateHallPage))]
    [InlineData(typeof(InviteCollaborationPage))]
    public async Task WidenedHostPage_StillAdmitsATeacherOnlyAccount(Type pageType)
    {
        var result = await AuthorizeComponentAsync(pageType, SignedInAs(FlowOSRoles.Teacher));

        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData(typeof(VenuesPage))]
    [InlineData(typeof(SpacesPage))]
    [InlineData(typeof(HostCalendarPage))]
    [InlineData(typeof(InstructorsPage))]
    [InlineData(typeof(CollaborationsPage))]
    [InlineData(typeof(CreateHallPage))]
    [InlineData(typeof(InviteCollaborationPage))]
    public async Task WidenedHostPage_StillRefusesAStudentOnlyAccount(Type pageType)
    {
        var result = await AuthorizeComponentAsync(pageType, SignedInAs(FlowOSRoles.Student));

        Assert.False(result.Succeeded);
    }

    // The control this file exists for (memory: an empty guard reads as protection): a sibling page
    // that deliberately stayed Teacher-only (#4386 left it untouched) must still refuse a host-only
    // account after the folder default widened. If this ever starts passing, the folder-wide loosening
    // in _Imports.razor stopped being folder-wide-and-overridden and started being folder-wide-and-unguarded.
    [Fact]
    public async Task PracticeSettingsPage_StillRefusesAHostOnlyAccount_UnlikeTheWidenedPages()
    {
        var result = await AuthorizeComponentAsync(typeof(PracticeSettingsPage), SignedInAs(FlowOSRoles.Host));

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task PracticeSettingsPage_StillAdmitsATeacherOnlyAccount()
    {
        var result = await AuthorizeComponentAsync(typeof(PracticeSettingsPage), SignedInAs(FlowOSRoles.Teacher));

        Assert.True(result.Succeeded);
    }
}
