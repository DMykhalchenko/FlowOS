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
using FlowOS.Web.LearningPaths;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// #5246 — «Навчання», the student's own enrollments cell, cross-tenant. What must hold: an ACTIVE
// enrollment sits above «зараз» (unfinished business), the row opens EnrollmentDetail (not a navigation —
// it is the student's own working surface, not a document to edit), and — unlike «Шляхи»/«Сторінки» — no
// create trigger exists here at all: where a student enrols FROM is a genuinely separate, not-yet-specced
// question (docs/ui/pages/me/feed/spec.md → «Навчання», Discrepancies).
public sealed class FeedPageEnrollmentsTests : FlowOSTestContext
{
    private static readonly Guid ActorGuid = Guid.NewGuid();

    public FeedPageEnrollmentsTests()
    {
        var feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
        Services.AddSingleton(EmptyAchievementsOverview.Reader());
        var memberships = NSubstitute.Substitute.For<FlowOS.Web.Memberships.IStudentMembershipsClient>();
        NSubstitute.SubstituteExtensions.ReturnsForAnyArgs(memberships.GetMineAsync(default, default), Task.FromResult<IReadOnlyList<FlowOS.Web.Memberships.StudentMembershipView>>([]));
        Services.AddSingleton(memberships);
    }

    [Fact]
    public void EnrollmentsCell_PutsActiveAboveZaraz_AndSettledBelow()
    {
        // #6108 code review — settledLabel is what EnrollmentsFeedSource always supplies for a non-Active
        // status in production; omitting it here would leave these Completed fixtures shaped unlike a
        // real row (StatusSuffix silently null) without any assertion below catching the mismatch.
        var staleActive = Item("Half-finished path", "Active", enrolledDaysAgo: 30);
        var freshCompleted = Item("Finished path", "Completed", enrolledDaysAgo: 1, completedDaysAgo: 1, settledLabel: "Завершено");
        var oldCompleted = Item("Old path", "Completed", enrolledDaysAgo: 10, completedDaysAgo: 5, settledLabel: "Завершено");

        var cut = RenderFeed(new EnrollmentsOnlyFeedStore([freshCompleted, oldCompleted, staleActive]));

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".fd .fd-item").Count));
        var rows = cut.FindAll(".fd .fd-item");

        // Active leads (unfinished business), even though the other two rows are more recently touched.
        Assert.Contains("Half-finished path", rows[0].TextContent);
        Assert.Contains("Finished path", rows[1].TextContent);
        Assert.Contains("Old path", rows[2].TextContent);

        // «зараз» is the boundary: the first non-Active row is the top of the settled half.
        Assert.Equal("true", rows[1].GetAttribute("data-fd-now"));
        Assert.Null(rows[0].GetAttribute("data-fd-now"));
    }

    // #6108 — the bug this closes: an Active, a Completed and a Withdrawn row read pixel-identical apart
    // from where they sat. The status label is the fix; this asserts it actually renders, not only that
    // the record carries the string. It lives in the row's RIGHT column (fc-status-label), not the
    // eyebrow — an eyebrow suffix was tried first and truncated off-screen behind a long real studio
    // name in live verification (docs/ui/components/FlowFeedItem/spec.md → Status-word marker).
    [Fact]
    public void EnrollmentsCell_SettledRowsCarryAStatusLabel_ActiveCarriesNone()
    {
        var active = Item("Half-finished path", "Active", enrolledDaysAgo: 3);
        var completed = Item("Finished path", "Completed", enrolledDaysAgo: 10, completedDaysAgo: 1, settledLabel: "Завершено");
        var withdrawn = Item("Dropped path", "Withdrawn", enrolledDaysAgo: 10, settledLabel: "Відкликано");

        var cut = RenderFeed(new EnrollmentsOnlyFeedStore([active, completed, withdrawn]));

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".fd .fd-item").Count));

        var activeRow = cut.FindAll(".fd .fd-item").Single(r => r.TextContent.Contains("Half-finished path"));
        var completedRow = cut.FindAll(".fd .fd-item").Single(r => r.TextContent.Contains("Finished path"));
        var withdrawnRow = cut.FindAll(".fd .fd-item").Single(r => r.TextContent.Contains("Dropped path"));

        Assert.Empty(activeRow.QuerySelectorAll(".epr-status"));
        Assert.Contains("Завершено", completedRow.QuerySelector(".epr-status")!.TextContent);
        Assert.Contains("Відкликано", withdrawnRow.QuerySelector(".epr-status")!.TextContent);
    }

    [Fact]
    public void EnrollmentsCell_RowOpensEnrollmentDetail_NotANavigation()
    {
        var item = Item("Yoga for beginners", "Active", enrolledDaysAgo: 1);
        var cut = RenderFeed(new EnrollmentsOnlyFeedStore([item]));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".epr")));
        var nav = Services.GetRequiredService<NavigationManager>();
        var uriBeforeClick = nav.Uri;

        cut.Find(".epr").Click();

        // It opens the drill-in sheet in place — no navigation, unlike ContentPage's own row.
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".end-shell")));
        Assert.Equal(uriBeforeClick, nav.Uri);
    }

    // #13924: the answer to «leave plan A» may arrive when plan B's sheet is open; A's row is settled and B stays.
    [Fact]
    public async Task ALateAnswerOfAnotherPlan_SettlesItsRow_AndLeavesTheOpenSheet()
    {
        var open = Item("Yoga for beginners", "Active", enrolledDaysAgo: 1);
        var left = Item("Ashtanga: year one", "Active", enrolledDaysAgo: 2);
        var cut = RenderFeed(new EnrollmentsOnlyFeedStore([open, left]), $"/me/feed?group=enrollments&item={open.Summary.EnrollmentId}");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".end-shell")));
        var sheet = cut.FindComponent<EnrollmentDetail>();
        Assert.Equal(2, cut.FindAll(".epr-dot--active").Count);

        await cut.InvokeAsync(() => sheet.Instance.OnResolved.InvokeAsync(Withdrawn(left)));

        Assert.NotEmpty(cut.FindAll(".end-shell"));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".epr-dot--active")));

        await cut.InvokeAsync(() => sheet.Instance.OnResolved.InvokeAsync(Withdrawn(open)));

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".end-shell")));
    }

    private static FlowOS.Modules.LearningPaths.Application.Queries.EnrollmentProgressView Withdrawn(EnrollmentFeedItem item) =>
        new(item.Summary.EnrollmentId, item.Summary.LearningPathId, Guid.NewGuid(), "Withdrawn", item.Summary.EnrolledAt, null, []);

    // #9343 (D52-N13): the band of a plan in «Меню» links to `?group=enrollments&item=<enrollment id>` — it opens THAT plan's card with no tap.
    [Fact]
    public void EnrollmentsCell_ALinkWithTheItemOfAPlan_OpensThatPlansCard_AndAnUnknownItemOpensNothing()
    {
        var item = Item("Yoga for beginners", "Active", enrolledDaysAgo: 1);
        var cut = RenderFeed(new EnrollmentsOnlyFeedStore([item]), $"/me/feed?group=enrollments&item={item.Summary.EnrollmentId}");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".end-shell")));
    }

    [Fact]
    public void EnrollmentsCell_ALinkWithAnItemThatIsNotAPlan_OpensNoCard()
    {
        var item = Item("Yoga for beginners", "Active", enrolledDaysAgo: 1);
        var cut = RenderFeed(new EnrollmentsOnlyFeedStore([item]), $"/me/feed?group=enrollments&item={Guid.NewGuid()}");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".epr")));          // the cell is up (the positive half) …
        Assert.Empty(cut.FindAll(".end-shell"));                                       // … and no card opened for an id that is none of its plans
    }

    // #13925: «Навчання» is only in the learner's ring; the link to a plan opens it for someone who also teaches or owns a space.
    [Fact]
    public void EnrollmentsCell_ALinkToAPlan_OpensItForSomeoneWhoAlsoTeachesOrOwnsASpace()
    {
        var item = Item("Yoga for beginners", "Active", enrolledDaysAgo: 1);
        var cut = RenderFeed(
            new EnrollmentsOnlyFeedStore([item], onlyForTheRolesThatHoldIt: true),
            $"/me/feed?group=enrollments&item={item.Summary.EnrollmentId}");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".end-shell")));
    }

    [Fact]
    public void EnrollmentsCell_NoCreateTrigger_EvenWhenEmpty()
    {
        var cut = RenderFeed(new EnrollmentsOnlyFeedStore([]));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fd-empty-msg")));
        // Unlike «Шляхи»/«Сторінки», this cell offers no .fd-ct assist row at all — enrolling is not
        // something this surface starts.
        Assert.Empty(cut.FindAll(".fd-ct"));
        Assert.Empty(cut.FindAll("a.asr"));
    }

    // #8307 — board Learning, «Плани»: a label over the rows; a row is title · progress in words · «from whom · kind»
    // · the bar; and no time of the last change (owner, 22.10).
    [Fact]
    public void EnrollmentsCell_PlanRow_ShowsTitleProgressFromWhomAndKind_AndBarSegments_NoTime()
    {
        var item = Item("Основи віньяси", "Active", enrolledDaysAgo: 0);
        var cut = RenderFeed(new EnrollmentsOnlyFeedStore([item]));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".epr")));
        Assert.Equal("Plans", cut.Find(".fd-plans-label").TextContent.Trim());
        var row = cut.Find(".epr");
        Assert.Equal("Основи віньяси", row.QuerySelector(".epr-title")!.TextContent.Trim());
        Assert.Equal("2 of 5", row.QuerySelector(".epr-progress")!.TextContent.Trim());
        Assert.Equal("Flow Studio · steps", row.QuerySelector(".epr-sub")!.TextContent.Trim());
        Assert.Equal(5, row.QuerySelectorAll(".epr-seg").Length);
        Assert.Equal(2, row.QuerySelectorAll(".epr-seg--done").Length);
        Assert.Empty(cut.FindAll(".fd-day"));
        Assert.DoesNotMatch(@"\d{1,2}:\d{2}", row.TextContent);
    }

    [Fact]
    public void EnrollmentsCell_PlanRow_WithManySteps_DrawsAContinuousBar()
    {
        var tenantId = TenantId.New();
        var item = new EnrollmentFeedItem(new StudentEnrollmentSummary(
            tenantId.Value, "Flow Studio",
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner.Studio(tenantId),
            Guid.NewGuid(), Guid.NewGuid(), "Long plan", "Active",
            new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero), null, RequiredTotal: 40, RequiredComplete: 12, OwnerName: "Олена Коваль"));
        var cut = RenderFeed(new EnrollmentsOnlyFeedStore([item]));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".epr")));
        var row = cut.Find(".epr");
        Assert.Empty(row.QuerySelectorAll(".epr-seg"));
        Assert.Equal("12", row.QuerySelector("progress.epr-bar")!.GetAttribute("value"));
        Assert.Equal("Олена Коваль · steps", row.QuerySelector(".epr-sub")!.TextContent.Trim());
    }

    private static EnrollmentFeedItem FormItem(string form, string title, string status = "Active", int? levelIndex = null, IReadOnlyList<string>? levels = null,
        int hoursMinutes = 0, int? goalMinutes = null)
    {
        var tenantId = TenantId.New();
        return new EnrollmentFeedItem(new StudentEnrollmentSummary(
            tenantId.Value, "Flow Studio",
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner.Studio(tenantId),
            Guid.NewGuid(), Guid.NewGuid(), title, status,
            new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero), null, RequiredTotal: 0, RequiredComplete: 0, OwnerName: "Марія Бондар",
            Form: form, LevelName: levelIndex is { } i && levels is not null ? levels[i] : null, LevelIndex: levelIndex, LevelCount: levels?.Count ?? 0,
            HoursMinutes: hoursMinutes, HoursGoalMinutes: goalMinutes, Levels: levels));
    }

    // #9736 — board Learning, the LEVELS form: the current level's name at the right, «who · kind», every level as a labelled cell — the earlier
    // ones full, the current one part-filled and bold, the later ones empty.
    [Fact]
    public void EnrollmentsCell_LevelsPlanRow_NamesTheCurrentLevel_AndDrawsEveryLevelWithTheCurrentOneMarked()
    {
        var item = FormItem("Levels", "Скрипка для дорослих", levelIndex: 1, levels: ["Початковий", "Базовий", "Середній"]);
        var cut = RenderFeed(new EnrollmentsOnlyFeedStore([item]));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".epr")));
        var row = cut.Find(".epr");
        Assert.Equal("Базовий", row.QuerySelector(".epr-progress")!.TextContent.Trim());
        Assert.Equal("Марія Бондар · levels", row.QuerySelector(".epr-sub")!.TextContent.Trim());
        var levels = row.QuerySelectorAll(".epr-level");
        Assert.Equal(["Початковий", "Базовий", "Середній"], levels.Select(l => l.QuerySelector(".epr-level-name")!.TextContent.Trim()));
        Assert.Contains("epr-level--done", levels[0].ClassName);
        Assert.Contains("epr-level--now", levels[1].ClassName);
        Assert.Contains("epr-level--next", levels[2].ClassName);
        Assert.Empty(row.QuerySelectorAll(".epr-seg"));
        Assert.Empty(row.QuerySelectorAll("progress"));
    }

    [Fact]
    public void EnrollmentsCell_LevelsPlanRow_OfAFinishedPlan_IsFullThroughout()
    {
        var item = FormItem("Levels", "Скрипка", status: "Completed", levelIndex: 2, levels: ["Початковий", "Базовий", "Середній"]);
        var cut = RenderFeed(new EnrollmentsOnlyFeedStore([item]));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".epr")));
        Assert.Equal(3, cut.Find(".epr").QuerySelectorAll(".epr-level--done").Length);
    }

    // #9736 — the HOURS form: «12 з 40 год» at the right, «who · kind», one continuous bar.
    [Fact]
    public void EnrollmentsCell_HoursPlanRow_ShowsHoursDoneOfTheGoal_AndAContinuousBar()
    {
        var item = FormItem("Hours", "Медитація: 40 годин", hoursMinutes: 12 * 60, goalMinutes: 40 * 60);
        var cut = RenderFeed(new EnrollmentsOnlyFeedStore([item]));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".epr")));
        var row = cut.Find(".epr");
        Assert.Equal("12 of 40 h", row.QuerySelector(".epr-progress")!.TextContent.Trim());
        Assert.Equal("Марія Бондар · practice hours", row.QuerySelector(".epr-sub")!.TextContent.Trim());
        var bar = row.QuerySelector("progress.epr-bar")!;
        Assert.Equal("2400", bar.GetAttribute("max"));
        Assert.Equal("720", bar.GetAttribute("value"));
        Assert.Empty(row.QuerySelectorAll(".epr-seg"));
        Assert.Empty(row.QuerySelectorAll(".epr-level"));
    }

    [Fact]
    public void EnrollmentsCell_Search_FiltersRowsByTitle()
    {
        var yoga = Item("Yoga for beginners", "Active", enrolledDaysAgo: 1);
        var ashtanga = Item("Ashtanga: year one", "Active", enrolledDaysAgo: 2);
        var cut = RenderFeed(new EnrollmentsOnlyFeedStore([yoga, ashtanga]));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fd .fd-item").Count));

        SearchFeedFor("Yoga");

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Yoga for beginners", cut.Markup);
            Assert.DoesNotContain("Ashtanga", cut.Markup);
        });
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(EnrollmentsOnlyFeedStore store, string? uri = null)
    {
        Services.AddScoped<IActiveFeedStore>(_ => store);
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        // EnrollmentDetail's own load, once opened — a fixed empty answer is enough for these cell-level
        // tests, which assert only that the sheet OPENS, not its own internal behaviour (EnrollmentDetailTests).
        Services.AddSingleton<ILearningPathClient>(new NullLearningPathClient());
        Services.AddSingleton<IEnrollmentClient>(new NullEnrollmentClient());
        if (uri is not null)
            Services.GetRequiredService<NavigationManager>().NavigateTo(uri);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, ActorGuid.ToString()),
        ], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());
    }

    private static EnrollmentFeedItem Item(
        string title, string status, int enrolledDaysAgo, int? completedDaysAgo = null, string? settledLabel = null)
    {
        var tenantId = TenantId.New();
        return new(new StudentEnrollmentSummary(
            tenantId.Value, "Flow Studio",
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner.Studio(tenantId),
            Guid.NewGuid(), Guid.NewGuid(), title, status,
            DateTimeOffset.UtcNow.AddDays(-enrolledDaysAgo),
            completedDaysAgo is { } d ? DateTimeOffset.UtcNow.AddDays(-d) : null,
            RequiredTotal: 5, RequiredComplete: 2),
            settledLabel);
    }

    private sealed class EnrollmentsOnlyFeedStore(IReadOnlyList<EnrollmentFeedItem> items, bool onlyForTheRolesThatHoldIt = false) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>(onlyForTheRolesThatHoldIt && FeedGroupPolicy.Resolve(roles).All(g => g.Id != FeedGroupPolicy.EnrollmentsId)
            ? []
            : [
                new(FeedGroupPolicy.EnrollmentsId, "Feed.GroupEnrollments", AllowsCreate: false, FeedRole.Enrollments,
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

    private sealed class NullLearningPathClient : ILearningPathClient
    {
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.PublishedLearningPathDto?> GetPublishedAsync(
            TenantId tenantId, string slug, CancellationToken cancellationToken)
            => Task.FromResult<FlowOS.Modules.LearningPaths.Application.Queries.PublishedLearningPathDto?>(null);

        public Task<FlowOS.BuildingBlocks.Application.Pagination.PagedResult<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathListItemDto>> GetTenantPathsAsync(
            TenantId tenantId, FlowOS.Modules.LearningPaths.Domain.Aggregates.LearningPathStatus? statusFilter,
            FlowOS.BuildingBlocks.Application.Pagination.PageRequest page, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.BuildingBlocks.Application.Pagination.PagedResult<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathListItemDto>.From([], 0, page));

        public Task<FlowOS.BuildingBlocks.Application.Pagination.PagedResult<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathListItemDto>> GetOwnedPathsAsync(
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, FlowOS.Modules.LearningPaths.Domain.Aggregates.LearningPathStatus? statusFilter,
            FlowOS.BuildingBlocks.Application.Pagination.PageRequest page, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.BuildingBlocks.Application.Pagination.PagedResult<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathListItemDto>.From([], 0, page));

        public Task<IReadOnlyList<LearningPathEnrollmentView>> GetEnrollmentsForPathAsync(
            TenantId tenantId, Guid learningPathId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<LearningPathEnrollmentView>>([]);

        public Task<IReadOnlyList<FlowOS.Modules.LearningPaths.Application.Queries.PublishedStepDto>?> GetStepsAsync(
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid learningPathId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Modules.LearningPaths.Application.Queries.PublishedStepDto>?>([]);

        // #5244's editor-write surface — not exercised by these cell-level tests, which never open the
        // editor route.
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto?> GetAsync(
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> CreateAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, string slug, string title, FlowOS.Modules.LearningPaths.Domain.ValueObjects.PathFormSpec form, FlowOS.Modules.LearningPaths.Domain.ValueObjects.EnrollmentSubject? audience, string? disciplineKey, string? secondDisciplineKey, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> SetDisciplinesAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, string? disciplineKey, string? secondDisciplineKey, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> ChangeFormAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, FlowOS.Modules.LearningPaths.Domain.ValueObjects.PathFormSpec form, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> CreateAsync(
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, string slug, string title, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> AddStepAsync(
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, string title, Guid? contentPageId, bool isRequired,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> RemoveStepAsync(
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, Guid stepId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> ReorderStepsAsync(
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, IReadOnlyList<Guid> orderedStepIds, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> PublishAsync(
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> UnpublishAsync(
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> ArchiveAsync(
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class NullEnrollmentClient : IEnrollmentClient
    {
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.StudentEnrollmentView> EnrolAsync(
            TenantId tenantId, Guid learningPathId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Modules.LearningPaths.Application.Queries.StudentEnrollmentView> EnrolIntoTeacherPlanAsync(
            PlatformActorId teacherId, Guid learningPathId, PlatformActorId studentId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Modules.LearningPaths.Application.Queries.EnrollmentProgressView> WithdrawAsync(
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid enrollmentId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Modules.LearningPaths.Application.Queries.EnrollmentProgressView> MarkStepCompleteAsync(
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid enrollmentId, Guid stepId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<FlowOS.Modules.LearningPaths.Application.Queries.StudentEnrollmentView>> GetStudentEnrollmentsAsync(
            TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Modules.LearningPaths.Application.Queries.StudentEnrollmentView>>([]);

        public Task<FlowOS.Modules.LearningPaths.Application.Queries.EnrollmentProgressView> GetProgressAsync(
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid enrollmentId, CancellationToken cancellationToken)
            => Task.FromResult(new FlowOS.Modules.LearningPaths.Application.Queries.EnrollmentProgressView(
                enrollmentId, Guid.NewGuid(), Guid.NewGuid(), "Active", DateTimeOffset.UtcNow, null, []));

        public Task<IReadOnlyList<StudentEnrollmentSummary>> GetEnrollmentsForActorAsync(
            PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudentEnrollmentSummary>>([]);
    }
}
