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
using FlowOS.Web.Localization;
using FlowOS.Web.Payments;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Shop;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using NSubstitute;
using Xunit;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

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
        // An open order opens the shop's panel, which is a sheet: its focus and swipe modules answer.
        JSInterop.SetupModule($"./js/sheet-focus.js?v={AssetVersion.Current}").Mode = JSRuntimeMode.Loose;
        JSInterop.SetupModule($"./js/sheet-swipe.js?v={AssetVersion.Current}").Mode = JSRuntimeMode.Loose;
    }

    private OrdersFeedStore _store = null!;
    private Task<AuthenticationState> _auth = null!;

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(string url, params OrderFeedItem[] orders)
        => RenderFeed(url, withOrdersCell: true, orders);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(string url, bool withOrdersCell, params OrderFeedItem[] orders)
        => RenderFeed(url, withOrdersCell, orders, payments: []);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(
        string url, bool withOrdersCell, IReadOnlyList<OrderFeedItem> orders, IReadOnlyList<PaymentFeedItem> payments)
    {
        _store = new OrdersFeedStore(orders, withOrdersCell, payments);
        Services.AddScoped<IActiveFeedStore>(_ => _store);
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.AddScoped(_ => Substitute.For<IShopAdminClient>());
        Services.AddScoped(_ => Substitute.For<FlowOS.Web.Payments.IShopOrderCheckoutClient>());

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

    // #10828 layer 4b — an order still to hand over opens the shop's own panel (ShopOrderFlow), not the read-only sheet.
    [Fact]
    public void ItemLink_OfAnOpenOrder_OpensTheShopPanel_AndOfAHandedOverOneTheReadOnlySheet()
    {
        var open = OpenOrder("Confirmed");
        var cut = RenderFeed($"/me/feed?group={FeedGroupPolicy.OrdersId}&item={open.Order.OrderId}", open);

        cut.WaitForAssertion(() => Assert.Equal(open.Order.OrderId, Assert.Single(cut.FindComponents<ShopOrderFlow>()).Instance.OrderId));
        Assert.Empty(cut.FindComponents<OrderDetail>());
    }

    // #7357, boards FeedOrders / DeskFeedOrders: the cell reads by state — «Нові», «Видані», «Скасовані», each head with the count of its rows.
    [Fact]
    public void TheOrdersCell_IsGroupedByState_EachHeadWithItsCount_AndAnEmptyGroupHasNoHead()
    {
        var cut = RenderFeed($"/me/feed?group={FeedGroupPolicy.OrdersId}",
            OpenOrder("Confirmed"), OpenOrder("Issued"), OpenOrder("Cancelled"), OpenOrder("Pending"));

        cut.WaitForAssertion(() => Assert.Equal(["1", "1", "1", "1"], cut.FindAll("[data-testid=order-group] .fd-group-count").Select(c => c.TextContent.Trim())));
        var heads = cut.FindAll("[data-testid=order-group] .fd-group-title").Select(t => t.TextContent.Trim()).ToList();
        var words = Services.GetRequiredService<IStringLocalizer<PublicResource>>();
        Assert.Equal([words["Feed.Orders.Waiting"].Value, words["Feed.Orders.New"].Value, words["Feed.Orders.Issued"].Value, words["Feed.Orders.Cancelled"].Value], heads);
        Assert.Equal(4, cut.FindAll(".fd .fd-item").Count);
        Assert.Empty(cut.FindAll(".fd .fd-day"));
    }

    [Fact]
    public void TheOrdersCell_WithOnlyHandedOverOrders_ShowsThatGroupAlone()
    {
        var cut = RenderFeed($"/me/feed?group={FeedGroupPolicy.OrdersId}", OpenOrder("Issued"));

        cut.WaitForAssertion(() => Assert.Equal("1", Assert.Single(cut.FindAll("[data-testid=order-group] .fd-group-count")).TextContent.Trim()));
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

        // Away and back the way a person does it now — the Меню's tile, `?group=<id>` — not through a ring that «Актуальне» no longer has (owner 2026-10-22).
        var nav = Services.GetRequiredService<NavigationManager>();
        await cut.InvokeAsync(() => nav.NavigateTo($"/me/feed?group={FeedGroupPolicy.SlotsId}"));
        await cut.InvokeAsync(() => nav.NavigateTo($"/me/feed?group={FeedGroupPolicy.OrdersId}"));

        cut.WaitForAssertion(() => Assert.Empty(cut.FindComponents<OrderDetail>()));
    }

    // Code review (#6322): a link that lands on a cell unable to open it — «Замовлення» is Pro-gated, so a
    // lapsed studio has no such cell — must still be spent. Unspent, every later parameter pass read it as a
    // new request and re-resolved the whole ring.
    [Fact]
    public void ItemLink_LandingWhereTheCellIsAbsent_IsSpent_AndDoesNotReloadTheRingAgain()
    {
        var cut = RenderFeed($"/me/feed?group={FeedGroupPolicy.OrdersId}&item={Guid.NewGuid()}", withOrdersCell: false, Order());
        cut.WaitForState(() => _store.GroupResolutions > 0 && cut.FindAll(".me-feed-title, .fr").Count > 0);
        var resolutions = _store.GroupResolutions;

        // A parent re-render: an ordinary parameter pass carrying the same URL.
        cut.Render(parameters => parameters.Add(p => p.Value, _auth));
        cut.Render(parameters => parameters.Add(p => p.Value, _auth));

        Assert.Equal(resolutions, _store.GroupResolutions);
        Assert.Empty(cut.FindComponents<OrderDetail>());
    }

    // #6436 — «Чек» lands on the payment it created (#6435): `?group=payments&item=<PaymentId>` opens its
    // PaymentDetail, not just the cell.
    [Fact]
    public void ItemLink_InPayments_OpensThatPaymentsSheet()
    {
        var other = Payment();
        var named = Payment();

        var cut = RenderFeed($"/me/feed?group={FeedGroupPolicy.PaymentsId}&item={named.Payment.Id}",
            withOrdersCell: true, orders: [], payments: [other, named]);

        cut.WaitForAssertion(() => Assert.Equal(named.Payment.Id, Assert.Single(cut.FindComponents<PaymentDetail>()).Instance.Payment.Payment.Id));
    }

    private static PaymentFeedItem Payment() => new(
        new PaymentDto(
            Guid.NewGuid(), $"order-{Guid.NewGuid():N}", Guid.Empty, 40000, "Checkout", "Pending", DateTimeOffset.UtcNow,
            null, null, null, "Дарія Коваль", null, null, null, null, null, "Charge", "Monobank"));

    private static OrderFeedItem OpenOrder(string status)
    {
        var order = Order();
        return order with { Order = order.Order with { Status = status } };
    }

    private static OrderFeedItem Order() => new(
        new TenantOrderView(Guid.NewGuid(), Guid.NewGuid(), "Дарія Коваль", "Paid", 45000, DateTimeOffset.UtcNow.AddHours(-2), []),
        "Килимок", "Оплачено", "Дарія Коваль");

    private sealed class OrdersFeedStore(IReadOnlyList<OrderFeedItem> items, bool withOrdersCell, IReadOnlyList<PaymentFeedItem> payments) : IActiveFeedStore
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
            var paymentsCell = new FeedGroup(FeedGroupPolicy.PaymentsId, "Feed.GroupPayments", AllowsCreate: false, FeedRole.Payments,
                (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. payments]));
            IReadOnlyList<FeedGroup> ring = withOrdersCell ? [orders, slots] : [slots, spaces];
            return Task.FromResult<IReadOnlyList<FeedGroup>>(payments.Count > 0 ? [.. ring, paymentsCell] : ring);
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
