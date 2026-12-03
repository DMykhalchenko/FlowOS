// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #11596 — the host's surface holds the payer's bare id. A debt filed under a person (#4638) must be settled under the same person, or their «Мої оплати» never shows the money.
public sealed class OfflineSettlementPayerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Space = TenantId.New();
    private static readonly PlatformActorId Person = PlatformActorId.New();

    private readonly IPaymentRepository _payments = Substitute.For<IPaymentRepository>();
    private readonly IOrderRepository _orders = Substitute.For<IOrderRepository>();
    private Payment? _saved;

    public OfflineSettlementPayerTests()
    {
        var order = Order.Create(Space, ConnectionOwner.Studio(Space), PaymentClientId.ForPlatformActor(Person), "subject-11596", 25_000, "Абонемент", Now);
        _orders.FindBySubjectRefAsync(Space, "subject-11596", Arg.Any<CancellationToken>()).Returns(order);
        _payments.AddAsync(Arg.Do<Payment>(p => _saved = p), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        _payments.TrySaveChangesAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>()).Returns(true);
    }

    private OrderProvisioner Provisioner() => new(_orders);

    private Task Cash(Guid payer) => new RecordOfflinePaymentHandler(_payments, Provisioner()).HandleAsync(
        new RecordOfflinePaymentCommand(Space, ConnectionOwner.Studio(Space), PaymentClientId.ForCrmClient(payer), "subject-11596", 25_000, "Абонемент", "cash"), CancellationToken.None);

    [Fact]
    public async Task CashForAPersonsDebt_NamedByTheBareId_IsThePersonsPayment()
    {
        await Cash(Person.Value);

        Assert.Equal(PaymentClientId.ForPlatformActor(Person), _saved!.ClientId);
    }

    [Fact]
    public async Task CashNamingAnotherId_KeepsWhatTheCallerSaid()
    {
        var other = Guid.NewGuid();

        await Cash(other);

        Assert.Equal(PaymentClientId.ForCrmClient(other), _saved!.ClientId);
    }

    [Fact]
    public async Task AWaiverOfAPersonsDebt_IsFiledUnderThePersonToo()
    {
        await new RecordCompHandler(_payments, Provisioner()).HandleAsync(
            new RecordCompCommand(Space, ConnectionOwner.Studio(Space), PaymentClientId.ForCrmClient(Person.Value), "subject-11596", 25_000, "Абонемент"), CancellationToken.None);

        Assert.Equal(PaymentClientId.ForPlatformActor(Person), _saved!.ClientId);
    }
}
