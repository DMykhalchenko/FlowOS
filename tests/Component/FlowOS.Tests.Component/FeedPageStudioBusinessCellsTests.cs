using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// #6299 — «Клієнти», «Абонементи», «Товари» and «Замовлення» left the Teacher facet (studio business, the
// #6273 ruling). The account that had them on Teacher is a studio owner, who also holds Host, so a link to
// one of them opened while wearing Teacher must put the Host hat on rather than land on a ring without it.
// No alias carries this — aliases are reserved for folds — so FeedPage's facet switch is the whole promise.
public sealed class FeedPageStudioBusinessCellsTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    public FeedPageStudioBusinessCellsTests()
    {
        var feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
    }

    [Theory]
    [InlineData(FeedGroupPolicy.ClientsId)]
    [InlineData(FeedGroupPolicy.MembershipsId)]
    [InlineData(FeedGroupPolicy.OrdersId)]
    public void RequestedStudioBusinessCell_ForTheOwnerOfASpace_IsReadUnderTheHostView(string groupId)
    {
        var store = new PolicyFeedStore();
        Services.AddScoped<IActiveFeedStore>(_ => store);
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?group={groupId}");

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudioOwner())))
            .AddChildContent<FeedPage>());

        // D52-N1 / #9332: the owner of a space (who also teaches) has the Host view by default — no lens, nothing to switch.
        cut.WaitForAssertion(() => Assert.Contains(store.RolesAsked, r => r.Contains(FlowOSRoles.Host)), Wait);
    }

    // D52-K4/K5a: «Абонементи» hands its one action — «Новий абонемент» — to the dock's «Дії» column and to a round key in the head (≥ 1024 px) from ONE list; the row on top of the list is marked for the stylesheet to hide.
    [Fact]
    public void MembershipsCell_RegistersNewMembership_AsTheCreateAction_AndDrawsItsHeadKey()
    {
        var store = new PolicyFeedStore();
        Services.AddScoped<IActiveFeedStore>(_ => store);
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?group={FeedGroupPolicy.MembershipsId}");

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudioOwner())))
            .AddChildContent<FeedPage>());

        var state = Services.GetRequiredService<ShellActionsState>();
        cut.WaitForAssertion(() => Assert.NotNull(state.Current), Wait);
        var action = Assert.Single(state.Current!.Actions);
        Assert.True(action.Create);
        Assert.Equal("/admin/memberships/new", action.Href);
        cut.WaitForAssertion(() => Assert.Contains(cut.FindAll(".fha-cell"), c => c.GetAttribute("href") == "/admin/memberships/new"), Wait);
        Assert.NotEmpty(cut.FindAll(".fd-top-acts--dock"));
    }

    private static ClaimsPrincipal StudioOwner() => new(new ClaimsIdentity(
    [
        new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        new Claim(FlowClaimTypes.TenantIdSnakeCase, TenantGuid.ToString()),
        new Claim(ClaimTypes.Role, FlowOSRoles.Teacher),
        new Claim(ClaimTypes.Role, FlowOSRoles.Host),
    ], "test"));

    // Binds exactly the cells FeedGroupPolicy.Resolve gives the requested roles, each empty — the question
    // here is which ring carries the cell, and only the real policy can answer it.
    private sealed class PolicyFeedStore : IActiveFeedStore
    {
        public List<IReadOnlyCollection<string>> RolesAsked { get; } = [];

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
        {
            lock (RolesAsked)
                RolesAsked.Add([.. roles]);
            return Task.FromResult<IReadOnlyList<FeedGroup>>(
            [
                .. FeedGroupPolicy.Resolve(roles).Select(d => new FeedGroup(d.Id, d.LabelKey, d.AllowsCreate, d.Role,
                    (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]))),
            ]);
        }
    }

    private sealed class NullFeedAssistProvider : IFeedAssistProvider
    {
        public FeedAssistSet? GetAssist(FeedRole role, string feedGroupId, FeedAssistContext context, FeedEmptyReason reason = FeedEmptyReason.Unknown) => null;
    }

    private sealed class NullStudentClient : IStudentClient
    {
        public Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<StudentProfileDto?>(null);

        public Task<StudentProfileDto> SetDisciplinePreferencesAsync(
            PlatformActorId actorId, string displayName, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<StudentProfileDto> SetLocationAsync(
            PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(
            PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudentFeedItemDto>>([]);
    }
}
