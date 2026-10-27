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
using FlowOS.Modules.Relationships.Domain.ValueObjects;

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

        // The count of a cell is carried onto the page's own unread state (the strip is gone, so the number is read where it still shows: «Прочитати все» on the plate of the counted cell). «Актуальне»
        // counts nothing — a commitment axis — so it carries no action, and the counted cell does.
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".fd-readall button")), Wait);
        GoTo(FeedGroupPolicy.AchievementsId);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd-readall button")), Wait);
    }

    // The badge's whole job is «something here is outstanding», so it has to be re-read after the
    // operator may have settled what it counted — not resolved once when the ring is built and left lit
    // over nothing for the rest of the circuit. Activating a cell reloads it, which is the same path
    // every in-cell mutation returns through (ReloadActiveAsync → LoadActiveAsync).
    [Fact]
    public void SettlingWhatTheBadgeCounted_ClearsItOnTheNextLoad()
    {
        var store = new CountedRingFeedStore();
        var cut = RenderFeed(store);

        GoTo(FeedGroupPolicy.AchievementsId);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd-readall button")), Wait);
        // What the operator's action would leave behind: nothing queued any more.
        store.Queued = 0;
        GoTo(FeedGroupPolicy.ActualId);
        GoTo(FeedGroupPolicy.AchievementsId);

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".fd-readall button")), Wait);
    }

    // #6257 — «Прочитати все» belongs to the ACTIVE cell and shows only while it has something unread;
    // using it marks that cell read and the badge goes with it, without a reload.
    [Fact]
    public void MarkAllRead_ShowsOnlyOnACellWithUnread_AndClearsItsBadge()
    {
        var store = new CountedRingFeedStore();
        var readState = new RecordingFeedReadState { OnMarked = () => store.Queued = 0 };
        Services.AddScoped<IFeedReadState>(_ => readState);
        var cut = RenderFeed(store);

        // «Актуальне» is active and counts nothing: no action on the plate.
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".me-feed-title")), Wait);
        Assert.Empty(cut.FindAll(".fd-readall button"));

        GoTo(FeedGroupPolicy.AchievementsId);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd-readall button")), Wait);

        cut.Find(".fd-readall button").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".fd-readall button"));
        }, Wait);
        Assert.Equal([FeedGroupPolicy.AchievementsId], readState.CellsMarked);
    }

    // The ring is gone from every cell but a space's three (owner 2026-10-22), so a test reaches another cell the way a person does — from the Меню's tile, which is `?group=<id>`.
    private void GoTo(string group)
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(nav.GetUriWithQueryParameter("group", group));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(CountedRingFeedStore? store = null)
    {
        store ??= new CountedRingFeedStore();
        Services.AddScoped<IActiveFeedStore>(_ => store);
        Services.AddSingleton<IFeedAssistProvider>(new RoleBasedFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/feed");

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(User())))
            .AddChildContent<FeedPage>());

        // The cells are resolved once the screen's title is up; a `?group=` that arrives before that is not yet a cell the page can switch to.
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".me-feed-title")), Wait);
        return cut;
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

        public Task<StudentProfileDto> SetTeacherContactDisclosureAsync(PlatformActorId actorId, TeacherContactDisclosureKind kind, string? rawValue, CancellationToken cancellationToken)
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
        {
            GroupsAsked++;
            return Task.FromResult<IReadOnlyList<FeedGroup>>([
                new(FeedGroupPolicy.ActualId, "Feed.GroupActual", AllowsCreate: false, FeedRole.Student,
                    (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([])),
                new(FeedGroupPolicy.AchievementsId, "Feed.GroupAchievements", AllowsCreate: false, FeedRole.Achievements,
                    (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([])),
                new(FeedGroupPolicy.ClientsId, "Feed.GroupClients", AllowsCreate: false, FeedRole.Clients,
                    (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([])),
            ]);
        }

        // Counts arrive through their own call, after the active cell loads — so a page that never
        // refreshed them would render no badge at all and this test would fail, which is the point.
        // «Клієнти» is absent from the map rather than present with a 0: a roster size is not a count.
        public Task<IReadOnlyDictionary<string, int?>> GetRingCountsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> groupIds)
            => Task.FromResult<IReadOnlyDictionary<string, int?>>(Queued > 0
                ? new Dictionary<string, int?> { [FeedGroupPolicy.AchievementsId] = Queued }
                : new Dictionary<string, int?>());

        // What the studio's queue holds right now — the test moves it the way settling a row would.
        public int Queued { get; set; } = 3;

        // How many times the RING was resolved, as opposed to the counts: the two must not be the same
        // number, or every cell change would re-read the facet and the Pro entitlement.
        public int GroupsAsked { get; private set; }
    }
}
