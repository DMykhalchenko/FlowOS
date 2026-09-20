// SPDX-License-Identifier: Apache-2.0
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

namespace FlowOS.Tests.Component;

// #5942 — §6a's ring contract is "label + count", and the count half was never wired: FeedPage built
// every tab with `Count` skipped, so the badge path below it (FlowFeedTab.Count → FlowRingItem.Count →
// .fr-count) rendered on no cell in production while two component tests proved it works when GIVEN a
// number. This pins the missing link — the page carries the store's count onto the tab — and its
// negative half, which is the one that keeps the ring scannable: a cell the store leaves uncounted
// shows NO badge, never a zero. §6a: "a cell with no count shows none".
public sealed class FeedPageRingCountTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    public FeedPageRingCountTests()
    {
        var feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
    }

    [Fact]
    public void ACountedCell_CarriesItsNumber_AndAnUncountedOneCarriesNoBadge()
    {
        var cut = RenderFeed();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fr-count")), Wait);

        // One badge, on the one cell the store counted. «Актуальне» and «Клієнти» are uncounted — a
        // commitment axis and a roster size — and a second .fr-count would mean the page had invented a
        // zero for them.
        var counts = cut.FindAll(".fr-count").Select(e => e.TextContent).ToArray();
        Assert.Equal(["3"], counts);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new CountedRingFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new RoleBasedFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/feed");

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(User())))
            .AddChildContent<FeedPage>());
    }

    private static ClaimsPrincipal User()
    {
        var claims = new List<Claim>
        {
            new(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new(FlowClaimTypes.TenantIdSnakeCase, TenantGuid.ToString()),
            new(ClaimTypes.Role, FlowOSRoles.Host),
        };
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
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

        public Task<StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(
            PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudentFeedItemDto>>([]);
    }

    // A ring as DefaultActiveFeedStore now returns one: «Черга» counted, the other two not.
    private sealed class CountedRingFeedStore : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
                new(FeedGroupPolicy.ActualId, "Feed.GroupActual", AllowsCreate: false, FeedRole.Student,
                    (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([])),
                new(FeedGroupPolicy.WaitlistId, "Feed.GroupWaitlist", AllowsCreate: false, FeedRole.Waitlist,
                    (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]), SectionId: null, Count: 3),
                new(FeedGroupPolicy.ClientsId, "Feed.GroupClients", AllowsCreate: false, FeedRole.Clients,
                    (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([])),
            ]);
    }
}
