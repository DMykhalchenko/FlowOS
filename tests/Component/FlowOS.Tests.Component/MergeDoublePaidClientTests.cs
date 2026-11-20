using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Notifications.ActionItems;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #7486 layer 8d — the keys of the «Подвійна оплата після злиття» sheet, through the real handlers and the real action-item repository: «Повернути одну» marks the payment settled LATER owed
// back and closes the merge item at once (one open item about the money, never two); «Залишити як переплату» closes the item and touches no payment.
public sealed class MergeDoublePaidClientTests : IDisposable
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

    private readonly NotificationsDbContext _db = new(
        new DbContextOptionsBuilder<NotificationsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private readonly Order _order = Order.Create(Studio, ConnectionOwner.Studio(Studio), PaymentClientId.ForCrmClient(Guid.NewGuid()), "booking-1", 35000, "Yoga class", Now);
    private readonly Payment _card;
    private readonly Payment _cash;
    private readonly IPaymentRepository _payments = Substitute.For<IPaymentRepository>();
    private readonly IOrderRepository _orders = Substitute.For<IOrderRepository>();

    public MergeDoublePaidClientTests()
    {
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        _card = Payment.Create(Studio, _order.Id, client, "card-1", 35000, "Yoga class", provider: PaymentProvider.Monobank);
        _card.MarkCompleted("callback", Now.AddDays(-2));
        _cash = Payment.Create(Studio, _order.Id, client, "cash-1", 35000, "Yoga class", SettlementKind.Cash);
        _cash.Accept("cash", Now.AddDays(-1));

        _orders.FindAsync(_order.Id, Studio, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Order?>(_order));
        _payments.GetByOrderAsync(_order.Id, Studio, Arg.Any<CancellationToken>()).Returns(_ => new List<Payment> { _card, _cash });
    }

    public void Dispose() => _db.Dispose();

    private MergeDoublePaidClient Client()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_payments);
        services.AddSingleton(_orders);
        services.AddScoped<IActionItemRepository>(_ => new ActionItemRepository(_db));
        services.AddScoped(sp => new ResolveActionItemsHandler(sp.GetRequiredService<IActionItemRepository>()));
        services.AddScoped(sp => new MarkMergeDuplicateRefundOwedHandler(sp.GetRequiredService<IPaymentRepository>(), sp.GetRequiredService<IOrderRepository>()));
        return new MergeDoublePaidClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), new FixedTime(Now));
    }

    private async Task OpenItemAsync() =>
        await new CreateActionItemHandler(new ActionItemRepository(_db)).HandleAsync(
            new CreateActionItemCommand(Studio, ActionItemRecipient.ForSpace(Studio), ActionItemType.MergeDoublePaid, ActionItemSubjectKind.Order, _order.Id.Value, Now, null, null, Now),
            CancellationToken.None);

    private Task<List<ActionItem>> ItemsAsync() => _db.ActionItems.AsNoTracking().ToListAsync();

    [Fact]
    public async Task ReturnOne_MarksThePaymentSettledLaterOwedBack_AndClosesTheMergeItemAtOnce()
    {
        await OpenItemAsync();

        var returned = await Client().ReturnOneAsync(Studio.Value, _order.Id.Value, CancellationToken.None);

        Assert.Equal(_cash.Id.Value, returned.Id);
        Assert.Equal(PaymentStatus.RefundOwed, _cash.Status);
        Assert.Equal(RefundOwedReason.MergeDuplicate, _cash.RefundReason);
        Assert.Equal(PaymentStatus.Completed, _card.Status);
        var item = Assert.Single(await ItemsAsync());
        Assert.Equal(ActionItemStatus.Done, item.Status);
        Assert.Equal(ActionItemClosedBy.Person, item.ClosedBy);
    }

    [Fact]
    public async Task ReturnOne_PressedTwice_MarksNothingTwice_AndStillLeavesTheItemClosed()
    {
        await OpenItemAsync();
        var client = Client();

        await client.ReturnOneAsync(Studio.Value, _order.Id.Value, CancellationToken.None);
        var again = await client.ReturnOneAsync(Studio.Value, _order.Id.Value, CancellationToken.None);

        Assert.Equal(_cash.Id.Value, again.Id);
        await _payments.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        Assert.Equal(ActionItemStatus.Done, Assert.Single(await ItemsAsync()).Status);
    }

    [Fact]
    public async Task KeepAsOverpayment_ClosesTheItem_AndTouchesNoPayment()
    {
        await OpenItemAsync();

        await Client().KeepAsOverpaymentAsync(Studio.Value, _order.Id.Value, CancellationToken.None);

        var item = Assert.Single(await ItemsAsync());
        Assert.Equal(ActionItemStatus.Done, item.Status);
        Assert.Equal(ActionItemClosedBy.Person, item.ClosedBy);
        Assert.Equal(PaymentStatus.Accepted, _cash.Status);
        Assert.Equal(PaymentStatus.Completed, _card.Status);
        await _payments.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheSheetListsTheTwoPayments_TheOneSettledFirstFirst_AndNamesTheLaterOneTheDuplicate()
    {
        var payments = await Client().GetPaymentsAsync(Studio.Value, _order.Id.Value, CancellationToken.None);

        Assert.Equal([_card.Id.Value, _cash.Id.Value], payments.Select(p => p.PaymentId));
        Assert.Equal([false, true], payments.Select(p => p.IsDuplicate));
        Assert.Equal("cash", payments[1].AcceptedMethod);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
