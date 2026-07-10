using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2322 — «Простори»: unclaimed-slot feed items render as fd-sp-* rows (not the generic FlowCard
// drill-in) with an inline «Зайняти» claim action that removes the row in place on success.
public sealed class FeedPageSpacesTests : FlowOSTestContext
{
    private static readonly TenantId TenantIdValue = new(Guid.NewGuid());
    private readonly BunitJSModuleInterop _feedFocus;

    public FeedPageSpacesTests()
    {
        _feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        _feedFocus.SetupVoid("centreNow", _ => true);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(
        SpacesOnlyFeedStore store, FakeClaimScheduleClient scheduleClient)
    {
        Services.AddScoped<IActiveFeedStore>(_ => store);
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.AddScoped<IPractitionerScheduleClient>(_ => scheduleClient);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());
    }

    [Fact]
    public void SpacesGroup_RendersUnclaimedSlots_AsCardRows_NotGenericFlowCard()
    {
        var store = new SpacesOnlyFeedStore([Item("Morning Vinyasa", "Studio A")]);
        var scheduleClient = new FakeClaimScheduleClient();

        var cut = RenderFeed(store, scheduleClient);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd-sp-card")));
        Assert.Contains("Morning Vinyasa", cut.Markup);
        Assert.Contains("Studio A", cut.Markup);
        // Not rendered via the generic drill-in path.
        Assert.Empty(cut.FindAll(".fc-open"));
    }

    [Fact]
    public void ClickingClaim_OnSuccess_CallsClaimSlotAsync_AndRemovesRow()
    {
        var item = Item("Morning Vinyasa", "Studio A");
        var store = new SpacesOnlyFeedStore([item]);
        var scheduleClient = new FakeClaimScheduleClient();

        var cut = RenderFeed(store, scheduleClient);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd-sp-claim")));
        cut.Find(".fd-sp-claim").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.True(scheduleClient.ClaimCalled);
            Assert.Equal(TenantIdValue, scheduleClient.LastTenantId);
            Assert.Empty(cut.FindAll(".fd-sp-card")); // claimed row is gone
        });
    }

    [Fact]
    public void ClickingClaim_WhenClientThrows_ShowsLocalizedInlineError_RowStays()
    {
        var item = Item("Morning Vinyasa", "Studio A");
        var store = new SpacesOnlyFeedStore([item]);
        var scheduleClient = new FakeClaimScheduleClient(claimException: new InvalidOperationException("schedule.slot_already_claimed"));

        var cut = RenderFeed(store, scheduleClient);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd-sp-claim")));
        cut.Find(".fd-sp-claim").Click();

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.Single(cut.FindAll(".fd-sp-card")); // still there — claim failed, not removed
    }

    private static FeedEventItemDto Item(string title, string studioName) => new(
        Guid.NewGuid(), title, DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
        studioName, InstructorDisplayName: string.Empty, CapacityTotal: 10, StudioTenantId: TenantIdValue);

    private sealed class SpacesOnlyFeedStore(IReadOnlyList<FeedEventItemDto> items) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. items]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public IReadOnlyList<FeedGroup> GetGroups(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles) =>
        [
            new FeedGroup(FeedGroupPolicy.SpacesId, "Feed.GroupSpaces", AllowsCreate: false, FeedRole.Spaces,
                (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. items])),
        ];
    }

    private sealed class FakeClaimScheduleClient(Exception? claimException = null) : IPractitionerScheduleClient
    {
        public bool ClaimCalled { get; private set; }
        public TenantId? LastTenantId { get; private set; }

        public Task<IReadOnlyList<PractitionerCalendarDayDto>> GetCalendarAsync(
            IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PractitionerCalendarDayDto>>([]);

        public Task<IReadOnlyList<ScheduleSlotDto>> GetUnclaimedOpenSlotsAsync(
            TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ScheduleSlotDto>>([]);

        public Task<ScheduleSlotDto> ClaimSlotAsync(
            TenantId tenantId, Guid slotId, PlatformActorId practitionerActorId, CancellationToken cancellationToken)
        {
            ClaimCalled = true;
            LastTenantId = tenantId;
            if (claimException is not null) throw claimException;
            return Task.FromResult(new ScheduleSlotDto(slotId, "Morning Vinyasa", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(1), 10, "BookingOpen"));
        }
    }

    private sealed class NullFeedAssistProvider : IFeedAssistProvider
    {
        public FeedAssistSet? GetAssist(FeedRole role, string feedGroupId, FeedAssistContext context) => null;
    }

    private sealed class NullStudentClient : IStudentClient
    {
        public Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<StudentProfileDto?>(null);

        public Task<StudentProfileDto> SetDisciplinePreferencesAsync(
            PlatformActorId actorId, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<StudentProfileDto> SetLocationAsync(
            PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(
            PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudentFeedItemDto>>([]);
    }
}
