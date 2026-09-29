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
using FlowOS.Web.Gamification;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// #2506 — «Досягнення», the folded /admin/gamification screen. What must hold: the rows are READ-ONLY
// (an unlock is a fact, not a task), everything sits below «зараз» (it already happened), and the old
// route's promise — /admin/gamification → this cell — actually lands on it.
public sealed class FeedPageAchievementsTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();

    // The FeedPage settles over several async renders (feed load + focus marker); bUnit's default
    // 1s WaitForAssertion timeout is too short under CI-node load and flakes (#2796). Match the
    // sibling FeedPage suite (FeedPageSpacesTests) — a generous ceiling the happy path never
    // reaches, since WaitForAssertion returns the moment the assertion passes.
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    public FeedPageAchievementsTests()
    {
        var feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
    }

    [Fact]
    public void AchievementsCell_RendersTheClientAndTheUnlock_ViaFlowCard()
    {
        var cut = RenderFeed(new AchievementsOnlyFeedStore([Item("Daria Koval", "First booking")]));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fc-card")), Wait);
        // Top line = WHO earned it: the question the cell exists to answer.
        Assert.Equal("Daria Koval", cut.Find(".fc-studio").TextContent.Trim());
        Assert.Contains("First booking", cut.Markup);
    }

    // The core of the mapping. An unlock has no next move — nothing to accept, cancel or settle — so the
    // row must NOT be clickable: no detail sheet, no dock key. FlowCard's own contract is that a row with
    // no OnOpen renders role="article" rather than role="button". If someone later wires an OnOpen "for
    // consistency", this fails — which is the point: consistency with a law that doesn't apply here would
    // be a drill-in to a surface that has nothing to show.
    [Fact]
    public void AchievementsCell_RowsAreReadOnly_NotClickable()
    {
        var cut = RenderFeed(new AchievementsOnlyFeedStore([Item("Daria Koval", "First booking")]));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fc-card")), Wait);
        var card = cut.Find(".fc-card");

        Assert.Equal("article", card.GetAttribute("role"));
        Assert.DoesNotContain("fc-card--clickable", card.ClassName);
        Assert.Null(card.GetAttribute("tabindex"));
    }

    // Everything in this cell is in the past, so the NEWEST row is the one nearest «зараз» — there is no
    // future half for the boundary to sit between. The marker feed-focus.js centres on must land on it.
    [Fact]
    public void AchievementsCell_NewestFirst_AndTheNewestRowIsZaraz()
    {
        var old = Item("Oleh P.", "Ten bookings", DateTimeOffset.UtcNow.AddDays(-30));
        var recent = Item("Daria Koval", "First booking", DateTimeOffset.UtcNow.AddDays(-1));
        var middle = Item("Iryna L.", "First payment", DateTimeOffset.UtcNow.AddDays(-10));

        var cut = RenderFeed(new AchievementsOnlyFeedStore([old, recent, middle]));

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".fd .fd-item").Count), Wait);
        var rows = cut.FindAll(".fd .fd-item");

        Assert.Contains("Daria Koval", rows[0].TextContent);
        Assert.Contains("Iryna L.", rows[1].TextContent);
        Assert.Contains("Oleh P.", rows[2].TextContent);

        Assert.Equal("true", rows[0].GetAttribute("data-fd-now"));
        Assert.Null(rows[1].GetAttribute("data-fd-now"));
    }

    // An empty feed normally offers a relevant action (component-canon §6a). This cell has no action to
    // offer — nothing in it is something the operator DOES — so it must show its own quiet empty message
    // instead of falling into the assist barrel and urging them to do something that doesn't exist.
    [Fact]
    public void AchievementsCell_EmptyWindow_SaysSo_WithoutOfferingAnActionItDoesNotHave()
    {
        var cut = RenderFeed(new AchievementsOnlyFeedStore([]));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fd-empty")), Wait);
        Assert.Contains("No achievements unlocked", cut.Find(".fd-empty-msg").TextContent);
        Assert.Empty(cut.FindAll(".fd-empty-action"));
        Assert.Empty(cut.FindAll(".fd-item"));
    }

    // The redirect's promise, as a test (the trap #2479 hit live): /admin/gamification redirects to
    // /me/feed?group=achievements, and a full page load starts a FRESH circuit whose facet defaults to
    // student — a ring with no «Досягнення» cell in it. Without switching to the facet that owns the
    // requested cell, an operator following an old bookmark lands on their student feed and the ?group=
    // is silently ignored: the fold would be lying about the route surviving.
    [Fact]
    public void RequestedGroup_NotInTheDefaultFacet_SwitchesToTheFacetThatOwnsIt()
    {
        var store = new HostOnlyAchievementsFeedStore([Item("Daria Koval", "First booking")]);
        Services.AddScoped<IActiveFeedStore>(_ => store);
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/feed?group=achievements");

        var facets = Services.GetRequiredService<ActiveFacetState>();
        Assert.NotEqual(AppFacet.Host, facets.Active);

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(User(FlowOSRoles.Host))))
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.Equal(AppFacet.Host, facets.Active), Wait);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fd .fd-item")), Wait);
    }

    // #4446 — the branch used to render straight off `_items`, bypassing the `Visible` search filter
    // every other Visible-based branch (Slots, Bookings, ...) already applies.
    [Fact]
    public void AchievementsCell_Search_FiltersRowsByClientOrType()
    {
        var cut = RenderFeed(new AchievementsOnlyFeedStore([Item("Daria Koval", "First booking"), Item("Oleh P.", "Ten bookings")]));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fd .fd-item").Count), Wait);

        SearchFeedFor("Daria");

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Daria Koval", cut.Markup);
            Assert.DoesNotContain("Oleh P.", cut.Markup);
        }, Wait);

        SearchFeedFor("zzzznonexistentxyz");

        // A search-filtered-to-zero result must not trigger the "no achievements at all" empty message.
        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("Daria Koval", cut.Markup);
            Assert.DoesNotContain("Oleh P.", cut.Markup);
        }, Wait);
        Assert.Empty(cut.FindAll(".fd-empty"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(AchievementsOnlyFeedStore store)
    {
        Services.AddScoped<IActiveFeedStore>(_ => store);
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(User())))
            .AddChildContent<FeedPage>());
    }

    private static ClaimsPrincipal User(string? role = null)
    {
        var claims = new List<Claim>
        {
            new(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new(FlowClaimTypes.TenantIdSnakeCase, TenantGuid.ToString()),
        };
        if (role is not null) claims.Add(new Claim(ClaimTypes.Role, role));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    private static AchievementFeedItem Item(string client, string typeLabel, DateTimeOffset? unlockedAt = null) =>
        new(
            new TenantAchievementView(Guid.NewGuid(), Guid.NewGuid(), "FirstBooking", client,
                unlockedAt ?? DateTimeOffset.UtcNow.AddDays(-1)),
            typeLabel,
            "Unknown client");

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

        public Task<StudentProfileDto> SetTeacherContactDisclosureAsync(PlatformActorId actorId, TeacherContactDisclosureKind kind, string? rawValue, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(
            PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudentFeedItemDto>>([]);
    }

    private sealed class AchievementsOnlyFeedStore(IReadOnlyList<AchievementFeedItem> items) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
                new(FeedGroupPolicy.AchievementsId, "Feed.GroupAchievements", AllowsCreate: false, FeedRole.Achievements,
                    (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. items])),
            ]);
    }

    // Mirrors the real FeedGroupPolicy: «Досягнення» belongs to the practitioner ring, and the student
    // ring has no such cell. A fake that hands the cell to every facet simulates a world in which the
    // facet bug is impossible, and so cannot catch it.
    private sealed class HostOnlyAchievementsFeedStore(IReadOnlyList<AchievementFeedItem> items) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
        {
            var groups = new List<FeedGroup>
            {
                new(FeedGroupPolicy.ActualId, "Feed.GroupActual", AllowsCreate: false, FeedRole.Student,
                    (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([])),
            };

            if (roles.Contains(FlowOSRoles.Host))
            {
                groups.Add(new FeedGroup(FeedGroupPolicy.AchievementsId, "Feed.GroupAchievements", AllowsCreate: false,
                    FeedRole.Achievements, (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. items])));
            }

            return Task.FromResult<IReadOnlyList<FeedGroup>>(groups);
        }
    }
}
