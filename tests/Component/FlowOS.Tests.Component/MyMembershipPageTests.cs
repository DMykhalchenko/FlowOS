using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Memberships;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #1897 — an empty list is never allowed to be a dead end (page-canon §8): the no-membership
// state must offer a next action, not just title + hint text.
public sealed class MyMembershipPageTests : FlowOSTestContext
{
    [Fact]
    public void NoActiveMembership_ShowsBrowseStudiosAction()
    {
        Services.AddSingleton<IStudentMembershipClient>(new FakeMembershipClient { Membership = null });

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".me-empty-action")));
        var link = cut.Find(".me-empty-action");
        Assert.Equal("/discover", link.GetAttribute("href"));
    }

    [Fact]
    public void ActiveMembership_DoesNotShowEmptyStateAction()
    {
        Services.AddSingleton<IStudentMembershipClient>(new FakeMembershipClient
        {
            Membership = new MembershipDto(
                Guid.NewGuid(), Guid.NewGuid(), "Unlimited Yoga", 8, "Active",
                DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMonths(1)),
        });

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("Unlimited Yoga", cut.Markup));
        Assert.Empty(cut.FindAll(".me-empty-action"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("tenant_id", TenantId.New().Value.ToString()),
            new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<MyMembershipPage>());
    }

    private sealed class FakeMembershipClient : IStudentMembershipClient
    {
        public MembershipDto? Membership { get; set; }

        public Task<MembershipDto?> GetActiveMembershipAsync(
            TenantId tenantId, Guid userId, CancellationToken cancellationToken) => Task.FromResult(Membership);
    }
}
