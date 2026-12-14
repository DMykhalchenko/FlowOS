// SPDX-License-Identifier: Apache-2.0
using Bunit;
using Microsoft.Extensions.Localization;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Localization;
using FlowOS.Web.Feed;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Memberships;
using FlowOS.Web.Payments;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12603 (D52-X88; board TeacherGiftSaleDetail) — the teacher accepts the money for a gift (cash, terminal or transfer) or withdraws the order.
public sealed class TeacherGiftSaleTests : FlowOSTestContext
{
    private static readonly PlatformActorId Teacher = new(Guid.NewGuid());
    private static readonly DateTimeOffset OrderedAt = new(2026, 12, 13, 9, 0, 0, TimeSpan.Zero);
    private readonly ITeacherGiftSalesClient _sales = Substitute.For<ITeacherGiftSalesClient>();

    private static TeacherGiftSaleFeedItem Item() => new(
        new TeacherGiftSaleRow(
            new TeacherGiftOrderDto(Guid.NewGuid(), Teacher.Value, Guid.NewGuid(), 8, false, "Стандарт", 140_000, 6, "Марія", null,
                TeacherGiftOrderStatus.AwaitingPayment, OrderedAt, OrderedAt.AddDays(7), Guid.NewGuid(), 60),
            "Ірина Мороз"),
        "ask", "summary");

    public TeacherGiftSaleTests() =>
        _sales.GetBuyerReachAsync(default, default, default).ReturnsForAnyArgs(TeacherGiftBuyerReach.None);

    private IRenderedComponent<TeacherGiftSaleDetail> RenderDetail(TeacherGiftSaleFeedItem item, Action? onResolved = null)
    {
        Services.AddScoped(_ => _sales);
        return Render<TeacherGiftSaleDetail>(p => p
            .Add(c => c.Sale, item)
            .Add(c => c.TeacherId, Teacher)
            .Add(c => c.OnResolved, () => onResolved?.Invoke()));
    }

    private ShellDockState Dock => Services.GetRequiredService<ShellDockState>();

    private Task Press(IRenderedComponent<TeacherGiftSaleDetail> cut, string icon) =>
        cut.InvokeAsync(() => Dock.Current!.Keys!.Single(k => k.IconName == icon).OnClick.InvokeAsync());

    [Fact]
    public void TheSheet_SaysWhatAndForWhom_AndOffersThreeWaysWithAcceptOffUntilOneIsChosen()
    {
        var cut = RenderDetail(Item());

        Assert.Equal("Ірина Мороз", cut.Find(".tsd-name").TextContent);
        Assert.StartsWith("Стандарт · 8", cut.Find("[data-testid=teacher-gift-plan]").TextContent);
        Assert.Equal("Марія", cut.Find("[data-testid=teacher-gift-recipient]").TextContent);
        Assert.Equal(3, cut.FindAll("[data-testid=teacher-gift-method]").Count);
        Assert.Contains(Dock.Current!.Keys!, k => k.IconName == "check" && !k.Enabled);
    }

    // Board TeacherPaymentsGift: the row asks to confirm, naming the sum, the buyer and who it is for; dark without Release.Memberships.TeacherGift.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheFeed_AsksToConfirmTheGift_OnlyWithTheFlag(bool flagOn)
    {
        var item = Item();
        _sales.GetAwaitingAsync(default, default).ReturnsForAnyArgs([item.Row]);
        var source = new TeacherPaymentsFeedSource(Substitute.For<ITeacherPaymentClient>(), Substitute.For<ITeacherMembershipSalesClient>(),
            new OnlyReleaseFlagGate(flagOn ? [ReleaseFlags.MembershipsTeacherGift] : []), _sales, Services.GetRequiredService<IStringLocalizer<PublicResource>>());

        var items = await source.GetAsync(Teacher.Value, OrderedAt.AddDays(-7), OrderedAt.AddDays(7), CancellationToken.None);

        if (!flagOn)
        {
            Assert.Empty(items);
            return;
        }

        var facts = Assert.IsType<TeacherGiftSaleFeedItem>(Assert.Single(items)).Ask;
        Assert.StartsWith("Confirm the gift payment", facts);
        Assert.Contains("Ірина Мороз", ((TeacherGiftSaleFeedItem)items[0]).Summary);
        Assert.Contains("Марія", ((TeacherGiftSaleFeedItem)items[0]).Summary);
    }

    // The feed drops the row and the sheet with it while «Прийняти» still runs: no key of the sheet may stay on the dock.
    [Fact]
    public async Task AfterTheSheetIsGone_ItsKeysDoNotComeBack()
    {
        IRenderedComponent<TeacherGiftSaleDetail>? cut = null;
        cut = RenderDetail(Item(), () => cut!.Instance.Dispose());

        await Press(cut, "cancel");

        Assert.Null(Dock.Current);
    }

    [Fact]
    public void OnlyTheSharedChannelsAreKeys()
    {
        var item = Item();
        _sales.GetBuyerReachAsync(Teacher, item.Row.Order.BuyerId, Arg.Any<CancellationToken>())
            .Returns(new TeacherGiftBuyerReach("+999 00 000", null, false));

        var cut = RenderDetail(item);

        var keys = cut.FindAll("[data-testid=teacher-gift-reach] a");
        Assert.StartsWith("tel:", Assert.Single(keys).GetAttribute("href"));
    }

    [Fact]
    public async Task Accept_ByTransfer_ConfirmsThatOrder_AndTheRowLeaves()
    {
        var item = Item();
        var resolved = false;
        var cut = RenderDetail(item, () => resolved = true);

        cut.FindAll("[data-testid=teacher-gift-method]")[2].Click();
        await Press(cut, "check");

        await _sales.Received(1).AcceptAsync(Teacher, item.Row.Order.Id, TeacherSalePaymentMethod.Transfer, Arg.Any<CancellationToken>());
        Assert.True(resolved);
    }

    [Fact]
    public async Task Cancel_WithdrawsThatOrder()
    {
        var item = Item();
        var cut = RenderDetail(item);

        await Press(cut, "cancel");

        await _sales.Received(1).CancelAsync(Teacher, item.Row.Order.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ARefusedPress_KeepsTheSheetAndSaysSo()
    {
        _sales.CancelAsync(default, default, default).ReturnsForAnyArgs(
            Task.FromException(new InvalidOperationException("membership.gift_order_not_awaiting_payment")));
        var resolved = false;
        var cut = RenderDetail(Item(), () => resolved = true);

        await Press(cut, "cancel");

        Assert.False(resolved);
        Assert.NotEmpty(cut.Find("[data-testid=teacher-gift-error]").TextContent);
    }
}
