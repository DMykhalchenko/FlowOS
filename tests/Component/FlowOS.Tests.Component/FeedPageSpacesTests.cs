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
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// #2322/#2429 — «Простори»: unclaimed-slot feed items render through the standard .fd drum + FlowCard;
// a tap opens SpaceDetail, whose dock «Зайняти» key claims the slot and drops the row in place.
public sealed class FeedPageSpacesTests : FlowOSTestContext
{
    // #2557 — the REAL cause of this file's flake, found after my first fix was wrong.
    //
    // I raised these waits to 10s believing the test was timeout-sensitive under CI load. It went green,
    // CI went green, and I said it was de-flaked. It was not: main went red again on the same test, and
    // the .trx finally named the cause — bUnit's `SetupVoid("centreNow", …)` only PLANS the invocation.
    // Until `SetVoidResult()` completes it, the call HANGS FOREVER (JSRuntimeInvocationNotSetException),
    // and FeedPage awaits it in OnAfterRenderAsync. The longer wait merely widened the window in which
    // the render happened to finish first.
    //
    // So the timeout was never the defect — it was the thing that hid it. A fix that makes the symptom
    // go away without naming the cause is how a flake survives being "fixed". The waits stay generous
    // (they cost nothing and a genuine hang should still trip them), but the invocation is now completed,
    // which is what actually makes the test deterministic.
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private static readonly TenantId TenantIdValue = new(Guid.NewGuid());
    private readonly BunitJSModuleInterop _feedFocus;

    public FeedPageSpacesTests()
    {
        _feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        _feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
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
    public void SpacesGroup_RendersUnclaimedSlots_ThroughTheStandardDrum()
    {
        var store = new SpacesOnlyFeedStore([Item("Morning Vinyasa", "Studio A")]);
        var scheduleClient = new FakeClaimScheduleClient();

        var cut = RenderFeed(store, scheduleClient);

        // The standard row law (#2429): a .fd drum of .fd-item/FlowCard rows, no bespoke fd-sp-* markup.
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd .fd-item")), Wait);
        Assert.Empty(cut.FindAll(".fd-sp-card"));
        Assert.Single(cut.FindAll(".fc-card--clickable"));
        Assert.Contains("Morning Vinyasa", cut.Markup);
        Assert.Contains("Studio A", cut.Markup);
    }

    [Fact]
    public void TappingRow_OpensSpaceDetail_NotEventDetail()
    {
        var store = new SpacesOnlyFeedStore([Item("Morning Vinyasa", "Studio A")]);
        var cut = RenderFeed(store, new FakeClaimScheduleClient());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fc-card--clickable")), Wait);
        cut.Find(".fc-card--clickable").Click();

        // SpaceDetail (claim), not EventDetail (booking) — an unclaimed slot has no booking next-move
        // for the practitioner being asked to teach it.
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<SpaceDetail>()), Wait);
        Assert.Empty(cut.FindComponents<EventDetail>());
    }

    [Fact]
    public async Task ClaimFromDetail_OnSuccess_RemovesRow_AndClosesTheSheet()
    {
        var store = new SpacesOnlyFeedStore([Item("Morning Vinyasa", "Studio A")]);
        var scheduleClient = new FakeClaimScheduleClient();
        var cut = RenderFeed(store, scheduleClient);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fc-card--clickable")), Wait);
        cut.Find(".fc-card--clickable").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<SpaceDetail>()), Wait);

        var dock = Services.GetRequiredService<ShellDockState>();
        var claimKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        await cut.InvokeAsync(() => claimKey.OnClick.InvokeAsync());

        cut.WaitForAssertion(() =>
        {
            Assert.True(scheduleClient.ClaimCalled);
            Assert.Equal(TenantIdValue, scheduleClient.LastTenantId);
            Assert.Empty(cut.FindAll(".fd .fd-item"));      // the claimed row is gone
            Assert.Empty(cut.FindComponents<SpaceDetail>()); // and the sheet closed with it
        }, Wait);
    }

    [Fact]
    public async Task ClaimFromDetail_WhenClientThrows_KeepsRow_AndShowsErrorInTheSheet()
    {
        var store = new SpacesOnlyFeedStore([Item("Morning Vinyasa", "Studio A")]);
        var scheduleClient = new FakeClaimScheduleClient(
            claimException: new InvalidOperationException("schedule.slot_already_claimed"));
        var cut = RenderFeed(store, scheduleClient);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fc-card--clickable")), Wait);
        cut.Find(".fc-card--clickable").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<SpaceDetail>()), Wait);

        var dock = Services.GetRequiredService<ShellDockState>();
        var claimKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        await cut.InvokeAsync(() => claimKey.OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup), Wait);
        Assert.Single(cut.FindAll(".fd .fd-item"));     // still there — claim failed, not removed
        Assert.Single(cut.FindComponents<SpaceDetail>()); // sheet stays open with the error
    }

    // #4446 — the branch used to render straight off `_items`, bypassing the `Visible` search filter
    // every other Visible-based branch (Slots, Bookings, ...) already applies.
    [Fact]
    public void SpacesGroup_Search_FiltersRowsByTitle()
    {
        var store = new SpacesOnlyFeedStore([Item("Morning Vinyasa", "Studio A"), Item("Evening Hatha", "Studio B")]);
        var cut = RenderFeed(store, new FakeClaimScheduleClient());

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fd .fd-item").Count), Wait);

        SearchFeedFor("Morning");

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Morning Vinyasa", cut.Markup);
            Assert.DoesNotContain("Evening Hatha", cut.Markup);
        }, Wait);

        SearchFeedFor("zzzznonexistentxyz");

        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("Morning Vinyasa", cut.Markup);
            Assert.DoesNotContain("Evening Hatha", cut.Markup);
        }, Wait);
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

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
            new FeedGroup(FeedGroupPolicy.SpacesId, "Feed.GroupSpaces", AllowsCreate: false, FeedRole.Spaces,
                (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. items])),
        ]);
    }

    private sealed class FakeClaimScheduleClient(Exception? claimException = null) : IPractitionerScheduleClient
    {
        public bool ClaimCalled { get; private set; }
        public TenantId? LastTenantId { get; private set; }

        public Task<IReadOnlyList<PractitionerCalendarDayDto>> GetCalendarAsync(
            PlatformActorId actorId, IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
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
}
