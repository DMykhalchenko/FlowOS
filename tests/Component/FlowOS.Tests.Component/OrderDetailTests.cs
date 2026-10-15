using Bunit;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Shop;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #6726 — OrderDetail follows the detail-sheet grammar (docs/ui/components/DetailSheet/spec.md → The sheet grammar):
// the order's state is ONE outlined badge, never hero text, and the placed-at time is a labelled fact.
public sealed class OrderDetailTests : FlowOSTestContext
{
    private readonly IShopAdminClient _shop = Substitute.For<IShopAdminClient>();

    public OrderDetailTests() => Services.AddScoped(_ => _shop);

    private IRenderedComponent<OrderDetail> RenderDetail(string status, string statusLabel, params OrderLineItemDto[] items)
    {
        return Render<OrderDetail>(p => p
            .Add(c => c.Order, new TenantOrderView(Guid.NewGuid(), Guid.NewGuid(), "Daria Koval", status, 90000, DateTimeOffset.UtcNow, items))
            .Add(c => c.TenantId, Guid.NewGuid())
            .Add(c => c.ClientName, "Daria Koval")
            .Add(c => c.StatusLabel, statusLabel));
    }

    [Theory]
    [InlineData("Pending", "wait")]
    [InlineData("Confirmed", "ok")]
    [InlineData("Cancelled", "term")]
    public void ShowsOneBadge_ToneFollowingTheStatus_AndNoStatusInTheHero(string status, string tone)
    {
        var cut = RenderDetail(status, "Label");

        var badge = Assert.Single(cut.FindAll(".ord-badge"));
        Assert.Contains($"ord-badge--{tone}", badge.ClassList);
        Assert.Equal("Label", badge.TextContent.Trim());
        Assert.Empty(cut.FindAll(".ord-hero-sub"));
    }

    [Fact]
    public void PlacedAt_IsALabelledFact()
    {
        var cut = RenderDetail("Pending", "Label");

        Assert.Equal(AdminText.Get("Order.Fact.Placed"), Assert.Single(cut.FindAll(".ord-row-tx--label")).TextContent.Trim());
        Assert.Empty(cut.FindAll(".ord-row-ic"));
    }

    [Fact]
    public void LineItems_AreNameAndAmountRows_WithoutALabelOrAnIcon()
    {
        var cut = RenderDetail("Pending", "Label",
            new OrderLineItemDto(Guid.NewGuid(), "Yoga mat", 2, 30000, 60000));

        Assert.Equal(2, cut.FindAll(".ord-row").Count);
        var item = cut.FindAll(".ord-row")[1];
        Assert.Contains("Yoga mat", item.QuerySelector(".ord-row-tx")!.TextContent);
        Assert.Contains("×2", item.QuerySelector(".ord-row-tx")!.TextContent);
        Assert.DoesNotContain("ord-row-tx--label", item.QuerySelector(".ord-row-tx")!.ClassList);
    }

    // ── D41-F6a / D41-F6b (#7747) — cancelling an order is a STEP of this sheet, not a key that runs on the first press ──
    private ShellNotices Notices => Services.GetRequiredService<ShellNotices>();

    private IReadOnlyList<DockKey> Keys => Services.GetRequiredService<ShellDockState>().Current!.Keys!;

    private IRenderedComponent<OrderDetail> RenderCancellable(Guid orderId, Action? onCancelled = null)
    {
        return Render<OrderDetail>(p => p
            .Add(c => c.Order, new TenantOrderView(orderId, Guid.NewGuid(), "Daria Koval", "Confirmed", 90000, DateTimeOffset.UtcNow, []))
            .Add(c => c.TenantId, Guid.NewGuid())
            .Add(c => c.ClientName, "Daria Koval")
            .Add(c => c.StatusLabel, "Confirmed")
            .Add(c => c.CanCancel, true)
            .Add(c => c.OnCancelled, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => onCancelled?.Invoke())));
    }

    private async Task OpenTheStepAsync(IRenderedComponent<OrderDetail> cut)
    {
        cut.WaitForAssertion(() => Assert.Contains(Keys, k => k.Role == DockRoles.ConfirmOpener));
        await cut.InvokeAsync(Keys.Single(k => k.Role == DockRoles.ConfirmOpener).OnClick.InvokeAsync);
        cut.WaitForAssertion(() => Assert.Contains(Keys, k => k.Role == DockRoles.Confirm));
    }

    [Fact]
    public async Task TheCancelKey_OnlyOpensTheStep_AndIsNotDanger_AndCancelsNothing()
    {
        var cut = RenderCancellable(Guid.NewGuid());
        cut.WaitForAssertion(() => Assert.Contains(Keys, k => k.Role == DockRoles.ConfirmOpener));
        Assert.Equal(DockKeyKind.Default, Keys.Single(k => k.Role == DockRoles.ConfirmOpener).Kind);
        Assert.DoesNotContain(Keys, k => k.Kind == DockKeyKind.Danger);

        await OpenTheStepAsync(cut);

        await _shop.DidNotReceiveWithAnyArgs().CancelOrderAsync(default, default, default);
    }

    [Fact]
    public async Task TheStep_ReplacesTheBody_AndTheDockIsBackAndTheDestructiveKey_WithNoReasonAsked()
    {
        var cut = RenderCancellable(Guid.NewGuid());

        await OpenTheStepAsync(cut);

        Assert.Contains("Cancel this order?", cut.Markup);
        Assert.Empty(cut.FindAll(".ord-hero"));
        Assert.Equal([DockRoles.Back, DockRoles.Confirm], Keys.Select(k => k.Role));
        Assert.Equal("Cancel the order", Keys[1].Label);
        Assert.Equal(DockKeyKind.Danger, Keys[1].Kind);
        Assert.True(Keys[1].Enabled);
        Assert.Empty(cut.FindAll("[data-confirm-required]"));
    }

    [Fact]
    public async Task TheStep_SaysWhatTheCancelDoes_AndThatTheClientIsNotNotified()
    {
        var cut = RenderCancellable(Guid.NewGuid());

        await OpenTheStepAsync(cut);

        var text = cut.Find(".fcs-consequences").TextContent;
        Assert.Contains("cannot be restored", text);
        Assert.Contains("owed back", text);
        Assert.Contains("not notified", text);
        Assert.Contains("Daria Koval", cut.Find(".fcs-facts").TextContent);
    }

    [Fact]
    public async Task Confirming_CancelsTheOrder_ClosesTheSheet_AndAnnouncesIt()
    {
        var orderId = Guid.NewGuid();
        var cancelled = 0;
        var cut = RenderCancellable(orderId, () => cancelled++);
        await OpenTheStepAsync(cut);

        await cut.InvokeAsync(Keys.Single(k => k.Role == DockRoles.Confirm).OnClick.InvokeAsync);

        await _shop.Received(1).CancelOrderAsync(Arg.Any<TenantId>(), orderId, Arg.Any<CancellationToken>());
        Assert.Equal(1, cancelled);
        Assert.Equal("Order cancelled", Notices.Announcement);
    }

    [Fact]
    public async Task Back_ReturnsTheBody_AndTheSheetsOwnDock_WithoutCancellingAnything()
    {
        var cut = RenderCancellable(Guid.NewGuid());
        await OpenTheStepAsync(cut);

        await cut.InvokeAsync(Keys.Single(k => k.Role == DockRoles.Back).OnClick.InvokeAsync);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ord-hero")));
        Assert.Contains(Keys, k => k.Role == DockRoles.ConfirmOpener);
        Assert.DoesNotContain(Keys, k => k.Role == DockRoles.Confirm);
        await _shop.DidNotReceiveWithAnyArgs().CancelOrderAsync(default, default, default);
        Assert.Null(Notices.Announcement);
    }

    [Fact]
    public async Task ARefusal_StaysOnTheStep_SaysSo_AnnouncesNothing_AndTheKeyStaysEnabled()
    {
        _shop.CancelOrderAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("shop.order_not_cancellable"));
        var cancelled = 0;
        var cut = RenderCancellable(Guid.NewGuid(), () => cancelled++);
        await OpenTheStepAsync(cut);

        await cut.InvokeAsync(Keys.Single(k => k.Role == DockRoles.Confirm).OnClick.InvokeAsync);

        cut.WaitForAssertion(() => Assert.Equal("alert", cut.Find(".flow-inline-message").GetAttribute("role")));
        Assert.Contains("Cancel this order?", cut.Markup);
        Assert.Equal(0, cancelled);
        Assert.Null(Notices.Announcement);
        // A disabled button drops the focus to the document: after a refusal nobody would put it back (#7752).
        Assert.True(Keys.Single(k => k.Role == DockRoles.Confirm).Enabled);
    }

    [Fact]
    public void AnOrderThatCannotBeCancelled_OffersNoCancelKey()
    {
        var cut = Render<OrderDetail>(p => p
            .Add(c => c.Order, new TenantOrderView(Guid.NewGuid(), Guid.NewGuid(), "Daria Koval", "Cancelled", 90000, DateTimeOffset.UtcNow, []))
            .Add(c => c.TenantId, Guid.NewGuid())
            .Add(c => c.ClientName, "Daria Koval")
            .Add(c => c.StatusLabel, "Cancelled"));

        cut.WaitForAssertion(() => Assert.NotEmpty(Keys));
        Assert.DoesNotContain(Keys, k => k.Role == DockRoles.ConfirmOpener);
        Assert.DoesNotContain(Keys, k => k.Kind == DockKeyKind.Danger);
    }
}
