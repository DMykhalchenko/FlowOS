using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #5335 — the Workspace app-launcher grid renders one tile per FeedGroupPolicy cell the active
// facet resolves (the same source the Стрічка ring itself resolves from), plus Student's one
// genuinely-unsurfaced extra (Дисципліни). The other three "extra" candidates the original spec
// named (Абонемент/Мої записи/Моя історія) were dropped in review: they are dead-end redirects
// folded into /me/profile and /me/feed by #2903/#2912, not standalone pages.
public sealed class WorkspacePageTests : FlowOSTestContext
{
    [Fact]
    public void Student_RendersFeedTiles_PlusDisciplinesExtra()
    {
        var cut = Render(Student());

        // StudentRankOrder: Актуальне · Обране · Досліджуй (3) + Дисципліни (1) = 4.
        var hrefs = TileHrefs(cut);
        Assert.Equal(4, hrefs.Count);
        Assert.Contains("/me/feed", hrefs);
        Assert.Contains($"/me/feed?group={FeedGroupPolicy.FavoritesId}", hrefs);
        Assert.Contains($"/me/feed?group={FeedGroupPolicy.DiscoverId}", hrefs);
        Assert.Contains("/me/settings/disciplines", hrefs);
    }

    [Fact]
    public void Teacher_RendersEveryTeacherRankOrderCell_AndNoDisciplinesExtra()
    {
        var parameters = TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Teacher);
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Teacher);

        var cut = Render(parameters);

        // TeacherRankOrder: 18 cells (includes «Учні»/new-students restored by #4953, and «Запити»
        // appended by #5655 — the requests this practitioner sent to studios).
        var hrefs = TileHrefs(cut);
        Assert.Equal(18, hrefs.Count);
        Assert.Contains($"/me/feed?group={FeedGroupPolicy.NewStudentsId}", hrefs);
        Assert.Contains($"/me/feed?group={FeedGroupPolicy.CollaborationRequestsId}", hrefs);
        Assert.DoesNotContain("/me/settings/disciplines", hrefs);
    }

    [Fact]
    public void Host_RendersEveryHostRankOrderCell_AndNoDisciplinesExtra()
    {
        var parameters = TeacherOrHost(FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host);
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Host);

        var cut = Render(parameters);

        // HostRankOrder: 19 cells.
        var hrefs = TileHrefs(cut);
        Assert.Equal(19, hrefs.Count);
        Assert.DoesNotContain("/me/settings/disciplines", hrefs);
    }

    [Fact]
    public void ActualTile_LinksPlainFeedRoute_OtherTiles_CarryGroupQuery()
    {
        var cut = Render(Student());

        var hrefs = TileHrefs(cut);

        // Актуальне's own tile is the one exception: it links the bare feed route (the ring's own
        // default), never `?group=actual` — every other cell carries the fold-navigation query.
        Assert.Contains("/me/feed", hrefs);
        Assert.DoesNotContain($"/me/feed?group={FeedGroupPolicy.ActualId}", hrefs);
        Assert.Contains($"/me/feed?group={FeedGroupPolicy.FavoritesId}", hrefs);
    }

    private static IReadOnlyList<string?> TileHrefs(
        IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        cut.FindAll("a.ws-tile").Select(a => a.GetAttribute("href")).ToList();

    private Action<ComponentParameterCollectionBuilder<CascadingValue<Task<AuthenticationState>>>> Student()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new PolicyBackedFeedStore());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));

        return parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<WorkspacePage>();
    }

    private Action<ComponentParameterCollectionBuilder<CascadingValue<Task<AuthenticationState>>>> TeacherOrHost(string role)
    {
        Services.AddScoped<IActiveFeedStore>(_ => new PolicyBackedFeedStore());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, role),
        ], "test"));

        return parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<WorkspacePage>();
    }

    // Mirrors DefaultActiveFeedStore's ring resolution (FeedGroupPolicy.Resolve) without the
    // Pro-entitlement/EF machinery real store needs — exactly what this page's own logic reads.
    private sealed class PolicyBackedFeedStore : IActiveFeedStore
    {
        private static readonly Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> Empty =
            (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId) => Empty;

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles) => Empty;

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
        {
            IReadOnlyList<FeedGroup> groups = [.. FeedGroupPolicy.Resolve(roles)
                .Select(d => new FeedGroup(d.Id, d.LabelKey, d.AllowsCreate, d.Role, Empty, d.SectionId))];
            return Task.FromResult(groups);
        }
    }
}
