using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Feed;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// #6782 — two loads of one cell overlap (a facet switch landing while the requested group is still
// resolving, or a sub-view tapped mid-load); the slower, OLDER one used to finish last and write its rows
// under the newer sub-view, so a non-empty cell read as «нічого не знайдено».
public sealed class FeedPageStaleLoadTests : FlowOSTestContext
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private static readonly Guid TenantGuid = Guid.NewGuid();

    public FeedPageStaleLoadTests()
    {
        var feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
    }

    [Fact]
    public async Task SlowEarlierLoad_FinishingAfterASubViewSwitch_DoesNotOverwriteTheNewerSubView()
    {
        var slowOpen = new TaskCompletionSource<IReadOnlyList<IEventFeedItem>>();
        Services.AddScoped<IActiveFeedStore>(_ => new TwoViewFeedStore(slowOpen.Task));
        Services.AddSingleton<IFeedAssistProvider>(new NullAssist());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, TenantGuid.ToString()),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
        ], "test"));
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?group={FeedGroupPolicy.StudioId}");
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        // `cut` is the CascadingValue wrapper: a render of the child FeedPage does not refresh the wrapper's
        // DOM snapshot, so its FindAll can hand back handler ids the renderer has already replaced. Every read and click below goes through the child, the first one
        // included — it used to read the filter through `cut`, and a click on a replaced handler failed the test under load (#8754).
        var page = cut.FindComponent<FeedPage>();
        cut.WaitForAssertion(() => Assert.Equal(2, page.Options("view").Length), Wait);
        await page.PickAsync("view", 1);
        cut.WaitForAssertion(() => Assert.Contains("Ранкова чернетка", page.Markup), Wait);

        slowOpen.SetResult([Slot("Відкритий клас", "BookingOpen", 2)]);
        // The page has been awaiting `slowOpen` since its load began, so the continuation that would apply the stale result is already queued on the renderer's dispatcher by the time SetResult returns. An empty
        // InvokeAsync queues behind it: when it runs, the stale result has had its turn. The order is the dispatcher's, not a clock's (#8754).
        await cut.InvokeAsync(() => { });

        Assert.Contains("Ранкова чернетка", page.Markup);
        Assert.DoesNotContain("Відкритий клас", page.Markup);
    }

    private static SlotFeedItem Slot(string title, string status, int days) =>
        new(new ScheduleSlotDto(Guid.NewGuid(), title, DateTimeOffset.UtcNow.AddDays(days), DateTimeOffset.UtcNow.AddDays(days).AddHours(1),
            10, status, InstructorActorId: null, InstructorDisplayName: ""), status);

    private sealed class TwoViewFeedStore(Task<IReadOnlyList<IEventFeedItem>> open) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
        {
            FeedGroup first = new(FeedGroupPolicy.StudioId, "Feed.ViewClassesOpen", true, FeedRole.Host, (_, _) => open, ViewId: FeedGroupPolicy.ViewOpen);
            FeedGroup drafts = new(FeedGroupPolicy.StudioId, "Feed.ViewClassesDrafts", false, FeedRole.Slots,
                (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([Slot("Ранкова чернетка", "Draft", 3)]), ViewId: FeedGroupPolicy.ViewDrafts);
            return Task.FromResult<IReadOnlyList<FeedGroup>>([
                first with { LabelKey = "Feed.GroupStudio", ViewId = null, SubViews = [first, drafts] },
            ]);
        }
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
