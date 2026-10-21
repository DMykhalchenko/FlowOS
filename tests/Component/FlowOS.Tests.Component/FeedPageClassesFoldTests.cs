using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web;
using FlowOS.Web.Components;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Security;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// #6269 — «Заняття» folds into «Розклад» as the «Чернетки»/«Усі» sub-views (component-canon §6a-subview).
// The fold's whole promise is that a DRAFT class — visible nowhere else — stays reachable, and that the old
// ?group=slots link lands on the facet's own «Розклад»: the Host's `studio` cell, or the Teacher's `schedule`.
public sealed class FeedPageClassesFoldTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();

    public FeedPageClassesFoldTests()
    {
        var feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
    }

    [Fact]
    public void HostDraftsView_ShowsTheDraftClass()
    {
        var cut = RenderFeed(FlowOSRoles.Host, $"/me/feed?group={FeedGroupPolicy.StudioId}&view={FeedGroupPolicy.ViewDrafts}");

        cut.WaitForAssertion(() => Assert.Contains("Ранкова чернетка", cut.Markup));
        Assert.DoesNotContain("Відкритий клас", cut.Markup);
        var views = cut.FindAll(".ftb-views .seg-item");
        Assert.Equal(["Open", "Drafts", "All classes"], views.Select(e => e.TextContent.Trim()));
        Assert.Equal("true", views[1].GetAttribute("aria-checked"));
        // The old cell's create triggers survive the fold.
        Assert.Contains("/admin/schedule/new", cut.Markup);
    }

    [Fact]
    public void RetiredSlotsLink_OnHost_OpensRozkladOnItsAllView_AndRewritesTheUrl()
    {
        var cut = RenderFeed(FlowOSRoles.Host, $"/me/feed?group={FeedGroupPolicy.SlotsId}");

        cut.WaitForAssertion(() => Assert.Contains("Скасований клас", cut.Markup));
        Assert.Contains("Ранкова чернетка", cut.Markup);
        var uri = Services.GetRequiredService<NavigationManager>().Uri;
        Assert.Contains($"group={FeedGroupPolicy.StudioId}", uri);
        Assert.Contains($"view={FeedGroupPolicy.ViewAll}", uri);
        Assert.DoesNotContain($"group={FeedGroupPolicy.SlotsId}", uri);
    }

    // A teacher holds no Host facet, so the preferred parent (`studio`) is unreachable: the alias falls through
    // to the Teacher's own «Розклад» rather than to the default cell.
    [Fact]
    public void RetiredSlotsLink_OnTeacher_OpensTheTeachersRozklad()
    {
        // The component-test context authorizes every policy; a teacher must actually be refused StudioStaff.
        Services.RemoveAll<IAuthorizationService>();
        Services.AddSingleton<IAuthorizationService, NoStudioStaffAuthorizationService>();
        var cut = RenderFeed(FlowOSRoles.Teacher, $"/me/feed?group={FeedGroupPolicy.SlotsId}");

        cut.WaitForAssertion(() => Assert.Contains("Скасований клас", cut.Markup));
        var uri = Services.GetRequiredService<NavigationManager>().Uri;
        Assert.Contains($"group={FeedGroupPolicy.ScheduleId}", uri);
        Assert.Contains($"view={FeedGroupPolicy.ViewAll}", uri);
    }

    // #6382 C (owner ruling; page-canon §6 → *A narrowing names itself*) — on a sub-view cell the period
    // hides behind the key, so a narrowed period that still leaves rows is named by a line at the list's «зараз» end,
    // and its «Усе» restores the whole cell.
    [Fact]
    public async Task NarrowedPeriod_OnASubViewCell_IsNamedAtTheZarazEnd_WhoseAllRestoresIt()
    {
        var cut = RenderFeed(FlowOSRoles.Host, $"/me/feed?group={FeedGroupPolicy.StudioId}&view={FeedGroupPolicy.ViewAll}");
        cut.WaitForAssertion(() => Assert.Contains("Скасований клас", cut.Markup));
        Assert.Empty(cut.FindAll(".fd-period-line"));

        await cut.InvokeAsync(() => cut.Find(".ftb-period-key").Click());
        await cut.InvokeAsync(() => cut.FindAll(".ftb-period .seg-item")[1].Click()); // «Тиждень»

        cut.WaitForAssertion(() => Assert.DoesNotContain("Скасований клас", cut.Markup));
        var line = cut.Find(".fd-period-line");
        Assert.Equal("Period: Week · All", line.TextContent.Trim());
        Assert.Equal("Week", line.QuerySelector("b")!.TextContent);
        Assert.Contains("is-narrowed", cut.Find(".ftb-period-key").ClassName);
        // Later classes first here, so «зараз» is at the bottom: the line is the list's LAST child, right after
        // the rows where the feed lands (#6388), sharing the list box without being one of its rows.
        Assert.Null(line.Closest("[role=listitem]"));
        Assert.Equal("fd-period-line", cut.Find("[role=list]").LastElementChild!.ClassName);

        // The old period line's own «Усе» — the filter's line carries a «Скинути» of the same class (S2b), which also leaves the sub-view.
        await cut.InvokeAsync(() => cut.Find(".fd-period-line .fd-period-line-action").Click());

        cut.WaitForAssertion(() => Assert.Contains("Скасований клас", cut.Markup));
        Assert.Empty(cut.FindAll(".fd-period-line"));
        Assert.DoesNotContain("is-narrowed", cut.Find(".ftb-period-key").ClassName);
    }

    // A period that empties the list says so through period-filtered-empty instead — one statement, not two.
    [Fact]
    public async Task NarrowedPeriod_ThatEmptiesTheList_ShowsPeriodFilteredEmpty_AndNoLine()
    {
        var cut = RenderFeed(FlowOSRoles.Host, $"/me/feed?group={FeedGroupPolicy.StudioId}&view={FeedGroupPolicy.ViewAll}");
        cut.WaitForAssertion(() => Assert.Contains("Скасований клас", cut.Markup));

        await cut.InvokeAsync(() => cut.Find(".ftb-period-key").Click());
        await cut.InvokeAsync(() => cut.FindAll(".ftb-period .seg-item")[0].Click()); // «Сьогодні»

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd-empty-msg")));
        Assert.Empty(cut.FindAll(".fd-period-line"));
    }

    // Under a header search the period does not apply (the search reads the whole window), so nothing names
    // it — the same persisted «Тиждень» without the query is the control that shows the line does render.
    [Theory]
    [InlineData(null, true)]
    [InlineData("клас", false)]
    public void PersistedNarrowedPeriod_IsNamed_OnlyWhileNotSearching(string? query, bool expected)
    {
        var prefs = JSInterop.SetupModule($"./js/feed-prefs.js?v={AssetVersion.Current}");
        prefs.Setup<Dictionary<string, string>>("getPeriods").SetResult(new() { [FeedGroupPolicy.StudioId] = nameof(FeedPeriod.Week) });
        prefs.SetupVoid("setPeriod", _ => true).SetVoidResult();
        var q = query is null ? "" : $"&q={Uri.EscapeDataString(query)}";

        var cut = RenderFeed(FlowOSRoles.Host, $"/me/feed?group={FeedGroupPolicy.StudioId}&view={FeedGroupPolicy.ViewAll}{q}");

        cut.WaitForAssertion(() => Assert.Contains("Відкритий клас", cut.Markup));
        Assert.Equal(expected, cut.FindAll(".fd-period-line").Count == 1);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(string role, string url)
    {
        Services.AddScoped<IActiveFeedStore>(_ => new FoldedClassesFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(new NullAssist());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, TenantGuid.ToString()),
            new Claim(ClaimTypes.Role, role),
        ], "test"));

        Services.GetRequiredService<NavigationManager>().NavigateTo(url);

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());
    }

    private static SlotFeedItem Slot(string title, string status, int days) =>
        new(new ScheduleSlotDto(Guid.NewGuid(), title, DateTimeOffset.UtcNow.AddDays(days), DateTimeOffset.UtcNow.AddDays(days).AddHours(1),
            10, status, InstructorActorId: null, InstructorDisplayName: ""), status);

    // «Розклад» as the store folds it, per facet: the Host's `studio` or the Teacher's `schedule`, each with
    // «Відкриті» (its own role) and the two class-status views (FeedRole.Slots).
    private sealed class FoldedClassesFeedStore : IActiveFeedStore
    {
        private static readonly IReadOnlyList<IEventFeedItem> Open = [Slot("Відкритий клас", "BookingOpen", 2)];
        private static readonly IReadOnlyList<IEventFeedItem> Drafts = [Slot("Ранкова чернетка", "Draft", 3)];
        private static readonly IReadOnlyList<IEventFeedItem> All =
            [Slot("Ранкова чернетка", "Draft", 3), Slot("Відкритий клас", "BookingOpen", 2), Slot("Скасований клас", "Cancelled", -1)];

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
        {
            var (id, openRole) = roles.Contains(FlowOSRoles.Host) ? (FeedGroupPolicy.StudioId, FeedRole.Host)
                : roles.Contains(FlowOSRoles.Teacher) ? (FeedGroupPolicy.ScheduleId, FeedRole.Teacher)
                : (null, FeedRole.Student);
            if (id is null)
                return Task.FromResult<IReadOnlyList<FeedGroup>>([]);

            FeedGroup open = new(id, "Feed.ViewClassesOpen", true, openRole, (_, _) => Task.FromResult(Open), ViewId: FeedGroupPolicy.ViewOpen);
            FeedGroup drafts = new(id, "Feed.ViewClassesDrafts", false, FeedRole.Slots, (_, _) => Task.FromResult(Drafts), ViewId: FeedGroupPolicy.ViewDrafts);
            FeedGroup all = new(id, "Feed.ViewClassesAll", false, FeedRole.Slots, (_, _) => Task.FromResult(All), ViewId: FeedGroupPolicy.ViewAll);
            return Task.FromResult<IReadOnlyList<FeedGroup>>([
                open with { LabelKey = "Feed.GroupStudio", ViewId = null, SubViews = [open, drafts, all] },
            ]);
        }
    }

    private sealed class NoStudioStaffAuthorizationService : IAuthorizationService
    {
        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object? resource, IEnumerable<IAuthorizationRequirement> requirements)
            => Task.FromResult(AuthorizationResult.Success());

        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object? resource, string policyName)
            => Task.FromResult(policyName == AuthorizationPolicies.StudioStaff ? AuthorizationResult.Failed() : AuthorizationResult.Success());
    }

    private sealed class NullAssist : IFeedAssistProvider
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
        public Task<StudentProfileDto> SetTeacherContactDisclosureAsync(PlatformActorId actorId, TeacherContactDisclosureKind kind, string? rawValue, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudentFeedItemDto>>([]);
    }
}
