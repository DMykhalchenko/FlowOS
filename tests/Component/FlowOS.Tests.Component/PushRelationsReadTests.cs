// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// D52-X39e (#11551) — «Оплата» in «Окремі сповіщення» is seen by everyone who has paid: the relations read says so from the person's own payments, the same read «Мої оплати» makes.
public sealed class PushRelationsReadTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);
    private readonly PlatformActorId _person = PlatformActorId.New();
    private readonly IPaymentRepository _payments = Substitute.For<IPaymentRepository>();

    private NotificationsAdminClient Client()
    {
        var bookings = Substitute.For<IBookingRepository>();
        bookings.FindByActorSubjectAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns([]);
        var instructors = Substitute.For<IStudioInstructorRepository>();
        instructors.GetByLinkedActorIdsAsync(Arg.Any<IReadOnlyList<PlatformActorId>>(), Arg.Any<CancellationToken>()).Returns([]);
        var clients = Substitute.For<IClientRepository>();
        clients.GetByLinkedActorAcrossTenantsAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns([]);

        var services = new ServiceCollection();
        services.AddSingleton(bookings).AddSingleton(instructors).AddSingleton(clients).AddSingleton(_payments);
        services.AddScoped<GetPersonPaymentsQueryHandler>();
        return new NotificationsAdminClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }

    private void Holds(params PersonSettlement[] settlements) =>
        _payments.GetByPersonAsync(_person.Value, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(settlements);

    private Payment Charge(bool settled)
    {
        var payment = Payment.Create(
            TenantId.New(), OrderId.New(), PaymentClientId.ForPlatformActor(_person), $"ref-{Guid.NewGuid():N}", 160_000, "membership", provider: PaymentProvider.Monobank);
        if (settled)
            payment.MarkCompleted("callback", Now);
        return payment;
    }

    [Fact]
    public async Task APersonWithASettledPayment_HasPaid()
    {
        var payment = Charge(settled: true);
        Holds(new PersonSettlement(payment, ConnectionOwnerKind.Studio, payment.TenantId.Value));

        var relations = await Client().GetPushRelationsAsync(_person.Value, CancellationToken.None);

        Assert.True(relations.HasPaid);
        Assert.False(relations.HasBookings);
    }

    // A checkout that moved no money is not a payment of theirs.
    [Fact]
    public async Task APersonWhoOnlyStartedACheckout_HasNotPaid()
    {
        var payment = Charge(settled: false);
        Holds(new PersonSettlement(payment, ConnectionOwnerKind.Studio, payment.TenantId.Value));

        Assert.False((await Client().GetPushRelationsAsync(_person.Value, CancellationToken.None)).HasPaid);
    }
}
