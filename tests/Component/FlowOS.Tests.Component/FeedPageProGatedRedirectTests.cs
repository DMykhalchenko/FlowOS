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

// #4325 — a folded legacy route (/admin/shop/products, /admin/shop/orders, /admin/gamification) to a
// Pro-gated cell used to drop a non-Pro host silently on «Актуальне», byte-identical to an unknown
// ?group=. What must hold: a REQUESTED Pro-gated id that is absent from the ring lands on the #3183
// «Розблокувати Pro» explanation instead — while an actually-unknown id (the live check's garbage
// control) still falls through to the ordinary default, so the two are distinguishable.
public sealed class FeedPageProGatedRedirectTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    public FeedPageProGatedRedirectTests()
    {
        var feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
    }

    [Theory]
    [InlineData("products")]
    [InlineData("orders")]
    [InlineData("achievements")]
    public void ProGatedGroupAbsentFromRing_FallsBackToTheProUpgradeCell(string requestedGroup)
    {
        var cut = RenderFeed($"/me/feed?group={requestedGroup}");

        // The #3183 upgrade card is the ProUpgrade cell's whole content (its loader is always empty) —
        // its presence in the empty-state assist barrel IS the assertion that this cell is active.
        cut.WaitForAssertion(() => Assert.Contains("/admin/settings/billing/plans", cut.Markup), Wait);
    }

    // The control the DoD's live check needs alongside the three routes above: an id that is not in
    // FeedGroupPolicy.ProGatedIds must NOT trigger the Pro-upgrade fallback, or the fallback could not be
    // told apart from a plain regression that resolves every unmatched ?group= the same way.
    [Fact]
    public void UnknownGroup_StillFallsThroughToTheOrdinaryDefault_NotToProUpgrade()
    {
        var cut = RenderFeed("/me/feed?group=zzz-not-a-group");

        // The default (Host) «Актуальне» empty state IS an assist barrel (HostInviteTeacher/CreateClass,
        // RoleBasedFeedAssistProvider), not the plain .fd-empty div — waiting on the .fa assist wrapper
        // confirms the page settled before asserting on its content.
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fa")), Wait);
        Assert.DoesNotContain("/admin/settings/billing/plans", cut.Markup);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(string url)
    {
        Services.AddScoped<IActiveFeedStore>(_ => new HostRingWithProUpgradeFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new RoleBasedFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        Services.GetRequiredService<NavigationManager>().NavigateTo(url);

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(User(FlowOSRoles.Host))))
            .AddChildContent<FeedPage>());
    }

    private static ClaimsPrincipal User(string role)
    {
        var claims = new List<Claim>
        {
            new(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new(FlowClaimTypes.TenantIdSnakeCase, TenantGuid.ToString()),
            new(ClaimTypes.Role, role),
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

        public Task<StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(
            PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudentFeedItemDto>>([]);
    }

    // Mirrors a non-Pro studio's real ring: «Актуальне» + the #3183 upgrade cell present, but NONE of the
    // three Pro-gated cells (DefaultActiveFeedStore.GetGroupsAsync only binds them when isProSubject).
    private sealed class HostRingWithProUpgradeFeedStore : IActiveFeedStore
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
                new(FeedGroupPolicy.ProUpgradeId, "Feed.GroupProUpgrade", AllowsCreate: false, FeedRole.ProUpgrade,
                    (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([])),
            ]);
    }
}
