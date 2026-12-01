// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Notifications.ActionItems;
using FlowOS.Web.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #11704 (D52-X47) — the rows of a space about a practitioner's money, opened before #11710, are removed. What matters is what stays: the studio's own money, a row whose order cannot be found,
// a person's own row, and a row that is not about money.
public sealed class PractitionerMoneySpaceItemSweeperTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    private readonly TenantId _studio = TenantId.New();
    private readonly NotificationsDbContext _db = new(
        new DbContextOptionsBuilder<NotificationsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly IPaymentRepository _payments = Substitute.For<IPaymentRepository>();
    private readonly IOrderRepository _orders = Substitute.For<IOrderRepository>();

    public void Dispose() => _db.Dispose();

    private PractitionerMoneySpaceItemSweeper Sweeper() =>
        new(new ActionItemRepository(_db), _payments, _orders, NullLogger<PractitionerMoneySpaceItemSweeper>.Instance);

    // One order of each way a money row names its subject; returns the (type, kind, subject) of the four rows.
    private (ActionItemType Type, ActionItemSubjectKind Kind, Guid Subject)[] Money(ConnectionOwner payee)
    {
        Order AnOrder(string reference)
        {
            var order = Order.Create(_studio, payee, PaymentClientId.ForCrmClient(Guid.NewGuid()), reference, 50000, "Yoga class", Now);
            _orders.FindAsync(order.Id, _studio, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Order?>(order));
            _orders.FindBySubjectRefAsync(_studio, reference, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Order?>(order));
            return order;
        }

        var booking = Guid.NewGuid();
        AnOrder(BookingPaymentOrderId.For(booking));
        var owedOrder = AnOrder(BookingPaymentOrderId.For(Guid.NewGuid()));
        var payment = Payment.Create(_studio, owedOrder.Id, PaymentClientId.ForCrmClient(Guid.NewGuid()), Guid.NewGuid().ToString(), 50000, "Yoga class");
        _payments.FindAsync(payment.Id, _studio, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Payment?>(payment));
        var overSettled = AnOrder(BookingPaymentOrderId.For(Guid.NewGuid()));
        var merged = AnOrder(BookingPaymentOrderId.For(Guid.NewGuid()));

        return
        [
            (ActionItemType.PaymentAwaiting, ActionItemSubjectKind.Booking, booking),
            (ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, payment.Id.Value),
            (ActionItemType.OverSettled, ActionItemSubjectKind.Order, overSettled.Id.Value),
            (ActionItemType.MergeDoublePaid, ActionItemSubjectKind.Order, merged.Id.Value),
        ];
    }

    private int _added;

    // Each row at its own moment: the read orders by it, and the in-memory store cannot compare two ids to break a tie.
    private async Task AddAsync(ActionItemType type, ActionItemSubjectKind kind, Guid subject, ActionItemRecipient? recipient = null) =>
        await new CreateActionItemHandler(new ActionItemRepository(_db)).HandleAsync(
            new CreateActionItemCommand(_studio, recipient ?? ActionItemRecipient.ForSpace(_studio), type, kind, subject, Now, null, null, Now.AddSeconds(++_added)),
            CancellationToken.None);

    private async Task<Guid[]> SubjectsLeftAsync() => (await _db.ActionItems.AsNoTracking().ToListAsync()).Select(i => i.SubjectId).Order().ToArray();

    [Fact]
    public async Task APractitionersMoneyRows_OfAllFourKinds_AreRemoved_AndTheStudiosStay()
    {
        var practitioners = Money(ConnectionOwner.Practitioner(PlatformActorId.New()));
        var studios = Money(ConnectionOwner.Studio(_studio));
        foreach (var (type, kind, subject) in practitioners.Concat(studios))
            await AddAsync(type, kind, subject);

        var removed = await Sweeper().SweepAsync(CancellationToken.None);

        Assert.Equal(4, removed);
        Assert.Equal(studios.Select(s => s.Subject).Order(), await SubjectsLeftAsync());
        Assert.Equal(0, await Sweeper().SweepAsync(CancellationToken.None));
    }

    [Fact]
    public async Task ARowWhoseOrderIsNotFound_APersonsOwnRow_AndARowNotAboutMoney_Stay()
    {
        var practitioners = Money(ConnectionOwner.Practitioner(PlatformActorId.New()));
        var unknown = Guid.NewGuid();
        await AddAsync(ActionItemType.OverSettled, ActionItemSubjectKind.Order, unknown);
        var (_, kind, subject) = practitioners[1];
        await AddAsync(ActionItemType.RefundOwed, kind, subject, RecipientRef.ForActor(Guid.NewGuid()));
        var occurrence = Guid.NewGuid();
        await AddAsync(ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, occurrence);

        var removed = await Sweeper().SweepAsync(CancellationToken.None);

        Assert.Equal(0, removed);
        Assert.Equal(new[] { unknown, subject, occurrence }.Order(), await SubjectsLeftAsync());
    }

    // A closed row names the payer and the sum in the space's history too (owner 28.11): a practitioner's goes, the studio's own stays.
    [Fact]
    public async Task AClosedRow_OfAPractitionersMoney_IsRemoved_AndTheStudiosStays()
    {
        var practitioners = Money(ConnectionOwner.Practitioner(PlatformActorId.New()))[1];
        var studios = Money(ConnectionOwner.Studio(_studio))[1];
        foreach (var (type, kind, subject) in new[] { practitioners, studios })
        {
            await AddAsync(type, kind, subject);
            await new ResolveActionItemsHandler(new ActionItemRepository(_db)).HandleAsync(new ResolveActionItemsCommand(type, kind, subject, Now.AddMinutes(1)), CancellationToken.None);
        }

        Assert.Equal(1, await Sweeper().SweepAsync(CancellationToken.None));
        Assert.Equal([studios.Subject], await SubjectsLeftAsync());
    }
}
