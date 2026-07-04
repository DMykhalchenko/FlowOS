using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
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

// TRC-FEED-PROJECTION-001 / #1896 — a feed card's open action must land on the item's own detail.
public sealed class FeedPageTests : FlowOSTestContext
{
    [Fact]
    public void OpenItem_NavigatesToEventDetail_WithTheItemsSlotId()
    {
        var slotId = Guid.NewGuid();
        Services.AddScoped<IActiveFeedStore>(_ => new SingleItemFeedStore(slotId));
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fc-open")));
        cut.Find(".fc-open").Click();

        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.EndsWith($"/me/event/{slotId}", nav.Uri);
    }

    // TRC-FEED-PROJECTION-001 / #1984 — the feed drum must render its items on first load, driven only
    // by the default group auto-selection; it must NOT wait for a ring/tab click. Locks the staging
    // regression "feed appears only after clicking the ring".
    [Fact]
    public void Feed_RendersItemsByDefault_WithoutRingInteraction()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new MultiItemFeedStore(3));
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<FeedPage>());

        // No .Click() on the ring/group-bar — the drum and its rows must be present from the first render.
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".fd .fd-item").Count));
        Assert.Single(cut.FindAll(".fd"));
    }

    // TRC-FEED-PROJECTION-001 / #1947 — Актуальне must load a week ± window (page-canon.md §6), not
    // a forward-only range, so recent past events remain visible alongside upcoming ones.
    [Fact]
    public void ActualGroup_LoadsWeekPlusMinusWindow_NotForwardOnly()
    {
        var store = new WindowCapturingFeedStore();
        Services.AddScoped<IActiveFeedStore>(_ => store);
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var beforeLoad = DateTimeOffset.UtcNow;
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<FeedPage>());

        cut.WaitForAssertion(() => Assert.NotNull(store.CapturedFrom));

        var span = store.CapturedTo!.Value - store.CapturedFrom!.Value;
        Assert.True(store.CapturedFrom!.Value <= beforeLoad, "window must start in the past, not at now");
        Assert.InRange(span.TotalDays, 13, 15); // ~7 days back + ~7 days forward
    }

    private sealed class SingleItemFeedStore(Guid slotId) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([MakeItem()]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public IReadOnlyList<FeedGroup> GetGroups(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles) =>
        [
            new FeedGroup(FeedGroupPolicy.ActualId, "Feed.GroupActual", AllowsCreate: false, FeedRole.Student,
                (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([MakeItem()])),
        ];

        private TestEventItem MakeItem() =>
            new(slotId, "Yoga Flow", DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(2),
                "My Studio", DisciplineElement: null, CapacityTotal: 0, CapacityBooked: null, BookingId: null);
    }

    private sealed class MultiItemFeedStore(int count) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult(Items());

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public IReadOnlyList<FeedGroup> GetGroups(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles) =>
        [
            new FeedGroup(FeedGroupPolicy.ActualId, "Feed.GroupActual", AllowsCreate: false, FeedRole.Student,
                (_, _) => Task.FromResult(Items())),
        ];

        private IReadOnlyList<IEventFeedItem> Items() =>
        [
            .. Enumerable.Range(0, count).Select(i => new TestEventItem(
                Guid.NewGuid(), $"Yoga Flow {i}",
                DateTimeOffset.UtcNow.AddHours(i + 1), DateTimeOffset.UtcNow.AddHours(i + 2),
                "My Studio", DisciplineElement: null, CapacityTotal: 0, CapacityBooked: null, BookingId: null)),
        ];
    }

    private sealed class WindowCapturingFeedStore : IActiveFeedStore
    {
        public DateTimeOffset? CapturedFrom { get; private set; }
        public DateTimeOffset? CapturedTo { get; private set; }

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public IReadOnlyList<FeedGroup> GetGroups(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles) =>
        [
            new FeedGroup(FeedGroupPolicy.ActualId, "Feed.GroupActual", AllowsCreate: false, FeedRole.Student,
                (from, to) =>
                {
                    CapturedFrom = from;
                    CapturedTo = to;
                    return Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);
                }),
        ];
    }

    private sealed record TestEventItem(
        Guid Id, string Title,
        DateTimeOffset StartUtc, DateTimeOffset EndUtc,
        string StudioName, string? DisciplineElement,
        int CapacityTotal, int? CapacityBooked,
        Guid? BookingId) : IEventFeedItem
    {
        DateTimeOffset IFeedItem.FeedTime => StartUtc;
        string? IFeedItem.AccentElement => DisciplineElement;
        FeedItemKind IFeedItem.Kind => FeedItemKind.Schedule;
        string? IEventFeedItem.InstructorName => null;
        string? IEventFeedItem.InstructorPhotoUrl => null;
        string? IEventFeedItem.StudioPhotoUrl => null;
        string? IEventFeedItem.Location => null;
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
