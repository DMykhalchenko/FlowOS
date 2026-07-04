using System.Security.Claims;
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
// #2017 — memberships are cross-tenant: a student can hold an active membership per studio,
// not just one, and no single tenant claim is required to see them.
public sealed class MyMembershipPageTests : FlowOSTestContext
{
    [Fact]
    public void NoActiveMembership_ShowsBrowseStudiosAction()
    {
        Services.AddSingleton<IStudentMembershipClient>(new FakeMembershipClient { Memberships = [] });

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
            Memberships =
            [
                new StudioMembershipDto(
                    Guid.NewGuid(),
                    "Demo Studio",
                    new MembershipDto(
                        Guid.NewGuid(), Guid.NewGuid(), "Unlimited Yoga", 8, "Active",
                        DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMonths(1))),
            ],
        });

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("Unlimited Yoga", cut.Markup));
        Assert.Empty(cut.FindAll(".me-empty-action"));
    }

    [Fact]
    public void MultipleStudioMemberships_RenderOneCardEach_WithStudioName()
    {
        Services.AddSingleton<IStudentMembershipClient>(new FakeMembershipClient
        {
            Memberships =
            [
                new StudioMembershipDto(
                    Guid.NewGuid(), "Studio A",
                    new MembershipDto(Guid.NewGuid(), Guid.NewGuid(), "Plan A", 4, "Active",
                        DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMonths(1))),
                new StudioMembershipDto(
                    Guid.NewGuid(), "Studio B",
                    new MembershipDto(Guid.NewGuid(), Guid.NewGuid(), "Plan B", 10, "Active",
                        DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMonths(2))),
            ],
        });

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".me-card--membership").Count));
        Assert.Contains("Studio A", cut.Markup);
        Assert.Contains("Studio B", cut.Markup);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<MyMembershipPage>());
    }

    private sealed class FakeMembershipClient : IStudentMembershipClient
    {
        public IReadOnlyList<StudioMembershipDto> Memberships { get; set; } = [];

        public Task<IReadOnlyList<StudioMembershipDto>> GetActiveMembershipsAsync(
            Guid userId, CancellationToken cancellationToken) => Task.FromResult(Memberships);
    }
}
