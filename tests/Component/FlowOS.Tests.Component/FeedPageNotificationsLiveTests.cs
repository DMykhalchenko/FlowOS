using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.LiveSignals;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Notifications;
using FlowOS.Web.Notifications.ActionItems;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #8468 — the feed «Повідомлення» cell re-reads when a notification is requested while it is open.
public sealed class FeedPageNotificationsLiveTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();

    [Fact]
    public async Task ANotificationRequestedWhileTheCellIsOpen_AppearsOnItsInboxChangedSignal()
    {
        var actor = Guid.NewGuid();
        var store = new NotificationsStore();
        var cut = RenderFeed(store, actor);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd-empty-msg")));
        Assert.Empty(cut.FindAll(".fd-item"));

        store.Items = [Row("booking.confirmed")];
        await LiveBroker.PublishAsync(
            LiveSignalScope.ForActor(new PlatformActorId(actor)),
            new LiveSignal(LiveSignalKind.InboxChanged, Guid.NewGuid()),
            CancellationToken.None);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd-item")));
    }

    private static NotificationFeedItem Row(string templateKey) =>
        new(new TenantNotificationView(Guid.NewGuid(), "Email", templateKey, "client:1", "Olena", "Requested", DateTimeOffset.UtcNow),
            "Booking confirmed", "Requested", "Olena");

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(NotificationsStore store, Guid actorId)
    {
        Services.AddScoped<IActiveFeedStore>(_ => store);
        Services.AddScoped<IActionItemsClient>(_ => new NoActionItems());
        Services.AddSingleton<IFeedAssistProvider>(new NullAssist());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, actorId.ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, TenantGuid.ToString()),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
        ], "test"));

        Services.AddSingleton(new FlowOS.Web.LiveSignals.CircuitLiveSignals(
            LiveBroker, new FixedAuthStateProvider(Task.FromResult(new AuthenticationState(user))),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<FlowOS.Web.LiveSignals.CircuitLiveSignals>.Instance));

        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?group={FeedGroupPolicy.NotificationsId}");

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());
    }

    private sealed class NoActionItems : IActionItemsClient
    {
        public Task<IReadOnlyList<ActionItemRow>> GetOpenAsync(Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ActionItemRow>>([]);
    }

    private sealed class NotificationsStore : IActiveFeedStore
    {
        public IReadOnlyList<IEventFeedItem> Items { get; set; } = [];

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult(Items);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
                new FeedGroup(FeedGroupPolicy.NotificationsId, "Feed.GroupNotifications", false, FeedRole.Notifications, (_, _) => Task.FromResult(Items)),
            ]);
    }

    private sealed class NullAssist : IFeedAssistProvider
    {
        public FeedAssistSet? GetAssist(FeedRole role, string feedGroupId, FeedAssistContext context, FeedEmptyReason reason = FeedEmptyReason.Unknown) => null;
    }
}
