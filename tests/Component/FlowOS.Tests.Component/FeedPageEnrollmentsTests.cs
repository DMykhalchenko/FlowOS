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
    }

    [Fact]
    public void EnrollmentsCell_PutsActiveAboveZaraz_AndSettledBelow()
    {
        var staleActive = Item("Half-finished path", "Active", enrolledDaysAgo: 30);
        var freshCompleted = Item("Finished path", "Completed", enrolledDaysAgo: 1, completedDaysAgo: 1);
        var oldCompleted = Item("Old path", "Completed", enrolledDaysAgo: 10, completedDaysAgo: 5);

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

    [Fact]
    public void EnrollmentsCell_RowOpensEnrollmentDetail_NotANavigation()
    {
        var item = Item("Yoga for beginners", "Active", enrolledDaysAgo: 1);
        var cut = RenderFeed(new EnrollmentsOnlyFeedStore([item]));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fc-card")));
        var nav = Services.GetRequiredService<NavigationManager>();
        var uriBeforeClick = nav.Uri;

        cut.Find(".fc-card").Click();

        // It opens the drill-in sheet in place — no navigation, unlike ContentPage's own row.
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".end-shell")));
        Assert.Equal(uriBeforeClick, nav.Uri);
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

    [Fact]
    public void EnrollmentsCell_Search_FiltersRowsByTitle()
    {
        var yoga = Item("Yoga for beginners", "Active", enrolledDaysAgo: 1);
        var ashtanga = Item("Ashtanga: year one", "Active", enrolledDaysAgo: 2);
        var cut = RenderFeed(new EnrollmentsOnlyFeedStore([yoga, ashtanga]));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fd .fd-item").Count));

        cut.Find(".ftb-icon").Click();
        cut.Find(".ftb-input").Input("Yoga");

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Yoga for beginners", cut.Markup);
            Assert.DoesNotContain("Ashtanga", cut.Markup);
        });
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(EnrollmentsOnlyFeedStore store)
    {
        Services.AddScoped<IActiveFeedStore>(_ => store);
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        // EnrollmentDetail's own load, once opened — a fixed empty answer is enough for these cell-level
        // tests, which assert only that the sheet OPENS, not its own internal behaviour (EnrollmentDetailTests).
        Services.AddSingleton<ILearningPathClient>(new NullLearningPathClient());
        Services.AddSingleton<IEnrollmentClient>(new NullEnrollmentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, ActorGuid.ToString()),
        ], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());
    }

    private static EnrollmentFeedItem Item(
        string title, string status, int enrolledDaysAgo, int? completedDaysAgo = null) =>
        new(new StudentEnrollmentSummary(
            Guid.NewGuid(), "Flow Studio", Guid.NewGuid(), Guid.NewGuid(), title, status,
            DateTimeOffset.UtcNow.AddDays(-enrolledDaysAgo),
            completedDaysAgo is { } d ? DateTimeOffset.UtcNow.AddDays(-d) : null,
            RequiredTotal: 5, RequiredComplete: 2));

    private sealed class EnrollmentsOnlyFeedStore(IReadOnlyList<EnrollmentFeedItem> items) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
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

        public Task<IReadOnlyList<LearningPathEnrollmentView>> GetEnrollmentsForPathAsync(
            TenantId tenantId, Guid learningPathId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<LearningPathEnrollmentView>>([]);

        public Task<IReadOnlyList<FlowOS.Modules.LearningPaths.Application.Queries.PublishedStepDto>?> GetStepsAsync(
            TenantId tenantId, Guid learningPathId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Modules.LearningPaths.Application.Queries.PublishedStepDto>?>([]);

        // #5244's editor-write surface — not exercised by these cell-level tests, which never open the
        // editor route.
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto?> GetAsync(
            TenantId tenantId, Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> CreateAsync(
            TenantId tenantId, string slug, string title, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> AddStepAsync(
            TenantId tenantId, Guid pathId, string title, Guid? contentPageId, Guid? classTypeId, bool isRequired,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> RemoveStepAsync(
            TenantId tenantId, Guid pathId, Guid stepId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> ReorderStepsAsync(
            TenantId tenantId, Guid pathId, IReadOnlyList<Guid> orderedStepIds, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> PublishAsync(
            TenantId tenantId, Guid pathId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> UnpublishAsync(
            TenantId tenantId, Guid pathId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> ArchiveAsync(
            TenantId tenantId, Guid pathId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class NullEnrollmentClient : IEnrollmentClient
    {
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.StudentEnrollmentView> EnrolAsync(
            TenantId tenantId, Guid learningPathId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Modules.LearningPaths.Application.Queries.EnrollmentProgressView> WithdrawAsync(
            TenantId tenantId, Guid enrollmentId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Modules.LearningPaths.Application.Queries.EnrollmentProgressView> MarkStepCompleteAsync(
            TenantId tenantId, Guid enrollmentId, Guid stepId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<FlowOS.Modules.LearningPaths.Application.Queries.StudentEnrollmentView>> GetStudentEnrollmentsAsync(
            TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Modules.LearningPaths.Application.Queries.StudentEnrollmentView>>([]);

        public Task<FlowOS.Modules.LearningPaths.Application.Queries.EnrollmentProgressView> GetProgressAsync(
            TenantId tenantId, Guid enrollmentId, CancellationToken cancellationToken)
            => Task.FromResult(new FlowOS.Modules.LearningPaths.Application.Queries.EnrollmentProgressView(
                enrollmentId, Guid.NewGuid(), Guid.NewGuid(), "Active", DateTimeOffset.UtcNow, null, []));

        public Task<IReadOnlyList<StudentEnrollmentSummary>> GetEnrollmentsForActorAsync(
            PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudentEnrollmentSummary>>([]);
    }
}
