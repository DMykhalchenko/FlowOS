// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Feed;
using FlowOS.Web.Payments;
using FlowOS.Web.Practitioner;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #6322 — PaymentDetail's «За що» row: HostPaymentClient.GetAsync reads what the payment paid for off the
// ORDER, against a real database. The payer is a platform actor so the #6142 CRM half stays out of it.
[Trait("Category", "RequiresContainer")]
[Collection(ScenarioCollection.Name)]
public sealed class HostPaymentClientSubjectLinkScenario
{
    private readonly ScenarioWorld _world;

    public HostPaymentClientSubjectLinkScenario(ScenarioWorld world) => _world = world;

    private ServiceProvider BuildServices()
    {
        var services = new ServiceCollection();
        services.AddDbContext<PaymentsDbContext>(o => o.UseNpgsql(_world.ConnectionString));
        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task GetAsync_ForAShopOrderPayment_LinksToThatOrderInItsCell()
    {
        var tenant = TenantId.New();
        var shopOrderId = Guid.NewGuid();
        var paymentId = await APaymentForAnOrderExistsAsync(tenant, ShopOrderPaymentOrderId.For(shopOrderId));

        var view = await GetAsync(tenant, paymentId);

        Assert.Equal(
            new PaymentSubjectLink(PaymentSubjectKind.ShopOrder, $"/me/feed?group={FeedGroupPolicy.OrdersId}&item={shopOrderId}"),
            view!.Subject);
    }

    // The ORDER's current subject, not the one the payment was taken under: a repointed order (a reschedule
    // does this to a booking) must link to where it points now.
    [Fact]
    public async Task GetAsync_ForARepointedOrder_LinksToItsCurrentSubject()
    {
        var tenant = TenantId.New();
        var current = Guid.NewGuid();
        var paymentId = await APaymentForAnOrderExistsAsync(
            tenant, ShopOrderPaymentOrderId.For(Guid.NewGuid()), repointTo: ShopOrderPaymentOrderId.For(current));

        var view = await GetAsync(tenant, paymentId);

        Assert.Equal($"/me/feed?group={FeedGroupPolicy.OrdersId}&item={current}", view!.Subject!.Href);
    }

    // Omit, never a dead link: a subject ref no convention minted resolves to nothing.
    [Fact]
    public async Task GetAsync_ForASubjectNoSurfaceKnows_ResolvesNoLink()
    {
        var tenant = TenantId.New();
        var paymentId = await APaymentForAnOrderExistsAsync(tenant, $"legacy-{Guid.NewGuid():N}");

        var view = await GetAsync(tenant, paymentId);

        Assert.NotNull(view);
        Assert.Null(view!.Subject);
    }

    private async Task<HostPaymentView?> GetAsync(TenantId tenant, PaymentId paymentId)
    {
        await using var services = BuildServices();
        var hostPayments = new HostPaymentClient(services.GetRequiredService<IServiceScopeFactory>());
        return await hostPayments.GetAsync(tenant.Value, paymentId.Value, PlatformActorId.New(), CancellationToken.None);
    }

    private async Task<PaymentId> APaymentForAnOrderExistsAsync(TenantId tenant, string subjectRef, string? repointTo = null)
    {
        await using var db = new PaymentsDbContext(_world.OptionsFor<PaymentsDbContext>());
        var orders = new OrderRepository(db);
        var payments = new PaymentRepository(db);
        var payer = PaymentClientId.ForPlatformActor(PlatformActorId.New());

        var order = Order.Create(tenant, ConnectionOwner.Studio(tenant), payer, subjectRef, 45000, "Килимок", DateTimeOffset.UtcNow);
        if (repointTo is not null)
            order.RepointSubject(repointTo, 45000, "Килимок", DateTimeOffset.UtcNow);
        await orders.AddAsync(order, CancellationToken.None);

        var payment = Payment.Create(tenant, order.Id, payer, subjectRef, 45000, "Килимок");
        await payments.AddAsync(payment, CancellationToken.None);
        await payments.SaveChangesAsync(CancellationToken.None);

        return payment.Id;
    }
}
