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
using FlowOS.Web.Shop;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #6322 — `?item=` opens one row's sheet in the requested cell: the way PaymentDetail's «За що» row reaches
// the shop order a payment paid for, without a sheet opening over a sheet (component-canon §6b).
public sealed class FeedPageItemDeepLinkTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();

    public FeedPageItemDeepLinkTests()
    {
        var feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
        // A parent re-render lets FlowRing's attach/detach calls surface, which a single render finishes before.
        JSInterop.SetupModule($"./js/flow-ring.js?v={AssetVersion.Current}").Mode = JSRuntimeMode.Loose;
    }

    private OrdersFeedStore _store = null!;
    private Task<AuthenticationState> _auth = null!;

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(string url, params OrderFeedItem[] orders)
        => RenderFeed(url, withOrdersCell: true, orders);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(string url, bool withOrdersCell, params OrderFeedItem[] orders)
    {
        _store = new OrdersFeedStore(orders, withOrdersCell);
        Services.AddScoped<IActiveFeedStore>(_ => _store);
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.AddScoped(_ => Substitute.For<IShopAdminClient>());

        Services.GetRequiredService<NavigationManager>().NavigateTo(url);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, TenantGuid.ToString()),
        ], "test"));

        _auth = Task.FromResult(new AuthenticationState(user));
        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, _auth)
            .AddChildContent<FeedPage>());
    }

    [Fact]
    public void ItemLink_OpensThatOrdersSheet()
    {
        var first = Order();
        var named = Order();

        var cut = RenderFeed($"/me/feed?group={FeedGroupPolicy.OrdersId}&item={named.Order.OrderId}", first, named);

        cut.WaitForAssertion(() => Assert.Equal(named.Order.OrderId, Assert.Single(cut.FindComponents<OrderDetail>()).Instance.Order.OrderId));
    }

    // Followed from inside the feed (PaymentDetail sits in «Оплати»): the page stays mounted, so the link
    // arrives as a parameter change and must still switch the cell AND open the row.
    [Fact]
    public void ItemLink_FollowedWhileMounted_SwitchesCellAndOpensTheRow()
    {
        var order = Order();
        var cut = RenderFeed($"/me/feed?group={FeedGroupPolicy.SlotsId}", order);
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".fd")));
        Assert.Empty(cut.FindComponents<OrderDetail>());

        cut.InvokeAsync(() => Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"/me/feed?group={FeedGroupPolicy.OrdersId}&item={order.Order.OrderId}"));

        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<OrderDetail>()));
    }

    // Same limit as ?client=: a row the cell is not showing does not open, and nothing is invented for it.
    [Fact]
    public void ItemLink_NamingARowOutsideTheWindow_OpensNothing()
    {
        var cut = RenderFeed($"/me/feed?group={FeedGroupPolicy.OrdersId}&item={Guid.NewGuid()}", Order());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd .fd-item")));
        Assert.Empty(cut.FindComponents<OrderDetail>());
    }

    // Honoured once (#2973's lesson): closing the sheet and reloading the cell must not re-open it.
    [Fact]
    public async Task ItemLink_OpensOnce_AndDoesNotReopenAfterClosing()
    {
        var order = Order();
        var cut = RenderFeed($"/me/feed?group={FeedGroupPolicy.OrdersId}&item={order.Order.OrderId}", order);
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<OrderDetail>()));

        var dock = Services.GetRequiredService<ShellDockState>();
        await cut.InvokeAsync(() => dock.Current!.Keys!.Single(k => k.IconName == "back-arrow").OnClick.InvokeAsync());
        cut.WaitForAssertion(() => Assert.Empty(cut.FindComponents<OrderDetail>()));

        var bar = cut.FindComponent<FlowFeedGroupBar>();
        await cut.InvokeAsync(() => bar.Instance.OnActivate.InvokeAsync(FeedGroupPolicy.SlotsId));
        await cut.InvokeAsync(() => bar.Instance.OnActivate.InvokeAsync(FeedGroupPolicy.OrdersId));

        cut.WaitForAssertion(() => Assert.Empty(cut.FindComponents<OrderDetail>()));
    }

    // Code review (#6322): a link that lands on a cell unable to open it — «Замовлення» is Pro-gated, so a
    // lapsed studio has no such cell — must still be spent. Unspent, every later parameter pass read it as a
    // new request and re-resolved the whole ring.
    [Fact]
    public void ItemLink_LandingWhereTheCellIsAbsent_IsSpent_AndDoesNotReloadTheRingAgain()
    {
        var cut = RenderFeed($"/me/feed?group={FeedGroupPolicy.OrdersId}&item={Guid.NewGuid()}", withOrdersCell: false, Order());
        cut.WaitForState(() => _store.GroupResolutions > 0 && cut.FindAll(".fr").Count > 0);
        var resolutions = _store.GroupResolutions;

        // A parent re-render: an ordinary parameter pass carrying the same URL.
        cut.Render(parameters => parameters.Add(p => p.Value, _auth));
        cut.Render(parameters => parameters.Add(p => p.Value, _auth));

        Assert.Equal(resolutions, _store.GroupResolutions);
        Assert.Empty(cut.FindComponents<OrderDetail>());
    }

    private static OrderFeedItem Order() => new(
        new TenantOrderView(Guid.NewGuid(), Guid.NewGuid(), "Дарія Коваль", "Paid", 45000, DateTimeOffset.UtcNow.AddHours(-2), []),
        "Килимок", "Оплачено", "Дарія Коваль");

    private sealed class OrdersFeedStore(IReadOnlyList<OrderFeedItem> items, bool withOrdersCell) : IActiveFeedStore
    {
        public int GroupResolutions { get; private set; }

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. items]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
        {
            GroupResolutions++;
            var slots = new FeedGroup(FeedGroupPolicy.SlotsId, "Feed.GroupSlots", AllowsCreate: false, FeedRole.Slots,
                (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]));
            var orders = new FeedGroup(FeedGroupPolicy.OrdersId, "Feed.GroupOrders", AllowsCreate: false, FeedRole.Orders,
                (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. items]));
            // Without «Замовлення» a second cell still stands in, so the ring keeps the shape every test here renders.
            var spaces = new FeedGroup(FeedGroupPolicy.SpacesId, "Feed.GroupSpaces", AllowsCreate: false, FeedRole.Slots,
                (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]));
            return Task.FromResult<IReadOnlyList<FeedGroup>>(withOrdersCell ? [orders, slots] : [slots, spaces]);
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
        public Task<StudentProfileDto> SetDisciplinePreferencesAsync(PlatformActorId actorId, string displayName, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<StudentProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudentFeedItemDto>>([]);
    }
}
