using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Memberships;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #3731 — «Тарифи», the new MembershipPlan admin catalog, built straight into a feed cell (same shape as
// «Товари», #2512 — no time, attention orders it, the row's next-move is the edit form).
public sealed class FeedPageMembershipPlansTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();

    public FeedPageMembershipPlansTests()
    {
        var feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
    }

    // The heart of this fold: a plan has no timestamp, so the row must not print one.
    [Fact]
    public void MembershipPlansCell_RowsShowNoTime_BecauseAPlanHasNone()
    {
        var cut = RenderFeed(new MembershipPlansOnlyFeedStore([Item("8 visits a month")]));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fc-card")));
        Assert.Empty(cut.FindAll(".fc-rtime"));
        Assert.Empty(cut.FindAll(".fc-rwhen"));
    }

    // With no time to order by, ATTENTION orders the cell: a withdrawn plan is what the operator has yet
    // to deal with, so it leads.
    [Fact]
    public void MembershipPlansCell_WithdrawnSitsAboveZaraz_ActiveBelow()
    {
        var active = Item("12 visits a month");
        var withdrawn = Item("Summer trial", isActive: false);

        var cut = RenderFeed(new MembershipPlansOnlyFeedStore([active, withdrawn]));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fd .fd-item").Count));
        var rows = cut.FindAll(".fd .fd-item");

        Assert.Contains("Summer trial", rows[0].TextContent);
        Assert.Contains("12 visits a month", rows[1].TextContent);
        Assert.Equal("true", rows[1].GetAttribute("data-fd-now"));
    }

    [Fact]
    public void MembershipPlansCell_RowOpensTheEditForm()
    {
        var plan = Item("8 visits a month");
        var cut = RenderFeed(new MembershipPlansOnlyFeedStore([plan]));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fc-card")));
        cut.Find(".fc-card").Click();

        var nav = Services.GetRequiredService<NavigationManager>();
        cut.WaitForAssertion(() => Assert.EndsWith($"/admin/memberships/plans/{plan.Plan.Id}/edit", nav.Uri, StringComparison.Ordinal));
    }

    [Fact]
    public void MembershipPlansCell_CreateTrigger_StaysReachable_WhenTheCatalogueIsEmpty()
    {
        var cut = RenderFeed(new MembershipPlansOnlyFeedStore([]));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd-ct a.asr")));
        Assert.Equal("/admin/memberships/plans/new", cut.Find(".fd-ct a.asr").GetAttribute("href"));
        Assert.Contains("No plans yet", cut.Find(".fd-empty-msg").TextContent);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(MembershipPlansOnlyFeedStore store)
    {
        Services.AddScoped<IActiveFeedStore>(_ => store);
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, TenantGuid.ToString()),
        ], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());
    }

    private static MembershipPlanFeedItem Item(string name, bool isActive = true) =>
        new(new MembershipPlanDto(Guid.NewGuid(), name, 8, false, 30, 120000, isActive),
            isActive ? string.Empty : "Withdrawn");

    private sealed class MembershipPlansOnlyFeedStore(IReadOnlyList<MembershipPlanFeedItem> items) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
                new(FeedGroupPolicy.MembershipPlansId, "Feed.GroupMembershipPlans", AllowsCreate: false, FeedRole.MembershipPlans,
                    (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. items])),
            ]);
    }

    private sealed class NullFeedAssistProvider : IFeedAssistProvider
    {
        public FeedAssistSet? GetAssist(FeedRole role, string feedGroupId, FeedAssistContext context, FeedEmptyReason reason = FeedEmptyReason.Unknown) => null;
    }

    private sealed class NullStudentClient : IStudentClient
    {
        public Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<StudentProfileDto?>(null);
        public Task<StudentProfileDto> SetDisciplinePreferencesAsync(PlatformActorId actorId, string displayName, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<StudentProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudentFeedItemDto>>([]);
    }
}
