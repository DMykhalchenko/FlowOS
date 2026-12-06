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
    private readonly FlowOS.Modules.Relationships.Application.Queries.ISessionInterestRequestRepository _seeking =
        Substitute.For<FlowOS.Modules.Relationships.Application.Queries.ISessionInterestRequestRepository>();

    private NotificationsAdminClient Client()
    {
        var bookings = Substitute.For<IBookingRepository>();
        bookings.FindByActorSubjectAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns([]);
        var instructors = Substitute.For<IStudioInstructorRepository>();
        instructors.GetByLinkedActorIdsAsync(Arg.Any<IReadOnlyList<PlatformActorId>>(), Arg.Any<CancellationToken>()).Returns([]);
        var clients = Substitute.For<IClientRepository>();
        clients.GetByLinkedActorAcrossTenantsAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns([]);

        var services = new ServiceCollection();
        services.AddSingleton(bookings).AddSingleton(instructors).AddSingleton(clients).AddSingleton(_payments).AddSingleton(_seeking);
        var clock = Substitute.For<TimeProvider>();
        clock.GetUtcNow().Returns(Now);
        services.AddSingleton(clock);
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

    private static FlowOS.Modules.Relationships.Domain.Aggregates.SessionInterestRequest Seek(DateTimeOffset sent) =>
        FlowOS.Modules.Relationships.Domain.Aggregates.SessionInterestRequest.Seek(
            PlatformActorId.New(), null,
            new FlowOS.Modules.Relationships.Domain.ValueObjects.SeekWhen(
                FlowOS.Modules.Relationships.Domain.ValueObjects.SeekDays.Tuesday, FlowOS.Modules.Relationships.Domain.ValueObjects.PartsOfDay.Evening, null),
            FlowOS.Modules.Relationships.Domain.Aggregates.SessionInterestRequest.DefaultFormat, null, null, sent);

    // D52-X63r — «Заняття, які ви шукали» is seen with a «Шукаю» request open now or sent in the last 30 days, and not otherwise.
    [Fact]
    public async Task APersonWithAnOpenSeekRequest_HasSeek()
    {
        _seeking.GetSeekOfStudentAsync(default, default).ReturnsForAnyArgs([Seek(Now.AddDays(-3))]);

        Assert.True((await Client().GetPushRelationsAsync(_person.Value, CancellationToken.None)).HasSeek);
    }

    [Fact]
    public async Task APersonWhoseOnlyRequestEndedLongAgo_HasNoSeek()
    {
        var old = Seek(Now.AddDays(-60));
        old.Expire(Now);
        _seeking.GetSeekOfStudentAsync(default, default).ReturnsForAnyArgs([old]);

        Assert.False((await Client().GetPushRelationsAsync(_person.Value, CancellationToken.None)).HasSeek);
    }

    [Fact]
    public async Task APersonWithNoRequest_HasNoSeek()
    {
        _seeking.GetSeekOfStudentAsync(default, default).ReturnsForAnyArgs([]);

        Assert.False((await Client().GetPushRelationsAsync(_person.Value, CancellationToken.None)).HasSeek);
    }
}
