// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Shop.Application.Commands;
using FlowOS.Modules.Shop.Domain.ValueObjects;
using FlowOS.Web.Payments;
using FlowOS.Web.Studios;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using ShopOrderDto = FlowOS.Modules.Shop.Application.Queries.OrderDto;

namespace FlowOS.Web.Seeding;

// FlowOS#11048, layer 4 (D4a) — the stand state «host-debts-and-refunds»: a studio with what is owed to it and what it owes back, through the real shop path (an order is placed, the outbox provisions its
// Payments order, then it is taken to a state): two orders nobody has paid (owed to the studio), one paid in cash and refunded (money already returned), and one paid in cash and then cancelled — the
// cancellation makes the payment RefundOwed through the product's own handler, so the studio owes it back and the host's «Потребує дії» holds the row. Nothing is written behind the aggregates.
//
// The credit of the issue's text (money paid beyond the order) is not seeded here: RecordOfflinePayment refuses an amount above what is outstanding, and a credit arises only from a client merge or a
// settlement that races a void — a state of its own that needs those flows, tracked on #11048. Idempotent: skips when its studio exists.
internal sealed class DemoHostDebtsAndRefundsScenario : ISeedScenario
{
    internal const string TenantSlug = "demo-debts";
    public const string HostEmail = "debts.host@demo.flowos.ua";
    public const string DemoPassword = "Demo!Debts#2026";

    internal const long PriceKopecks = 30_000;

    public string Name => "demo-host-debts-and-refunds";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenantRepository = services.GetRequiredService<ITenantRepository>();
        if (await tenantRepository.FindBySlugAsync(TenantSlug, cancellationToken).ConfigureAwait(false) is not null)
            return;

        var tenantId = TenantId.New();
        await StudioProvisioning.CreateStudioAsync(
            services, tenantId, "Demo — Борги та повернення", TenantSlug, cancellationToken).ConfigureAwait(false);

        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();
        var roleManager = services.GetRequiredService<RoleManager<FlowOSRole>>();
        var host = FlowOSUser.CreateTenantUser(SeedPhones.For(HostEmail), tenantId, HostEmail);
        host.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(host, DemoPassword).ConfigureAwait(false), "debts host");
        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Host))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Host)).ConfigureAwait(false);
        await userManager.AddToRoleAsync(host, FlowOSRoles.Host).ConfigureAwait(false);

        var watermark = await DemoPeople.OutboxWatermarkAsync(services, cancellationToken).ConfigureAwait(false);

        var product = await services.GetRequiredService<CreateProductHandler>()
            .HandleAsync(new CreateProductCommand(tenantId, "Абонементна картка", "Інвентар", PriceKopecks, 20), cancellationToken)
            .ConfigureAwait(false);

        var createClient = services.GetRequiredService<CreateClientHandler>();
        async Task<ClientId> ClientAsync(string firstName)
        {
            var client = await createClient
                .HandleAsync(new CreateClientCommand(tenantId, firstName, "Борг", Email: null, Phone: null, GdprConsentGiven: true), cancellationToken)
                .ConfigureAwait(false);
            return new ClientId(client.Id);
        }

        var place = services.GetRequiredService<PlaceOrderHandler>();
        async Task<ShopOrderDto> PlaceAsync(ClientId client) =>
            await place.HandleAsync(new PlaceOrderCommand(
                    tenantId, new ShopClientId(client.Value), [new OrderItemRequest(product.Id, 1)]), cancellationToken)
                .ConfigureAwait(false);

        // Two orders nobody has paid: what the studio is owed.
        await PlaceAsync(await ClientAsync("Винен1").ConfigureAwait(false)).ConfigureAwait(false);
        await PlaceAsync(await ClientAsync("Винен2").ConfigureAwait(false)).ConfigureAwait(false);
        var refunded = await PlaceAsync(await ClientAsync("Повернено").ConfigureAwait(false)).ConfigureAwait(false);
        var cancelled = await PlaceAsync(await ClientAsync("Скасовано").ConfigureAwait(false)).ConfigureAwait(false);
        // The Payments order is provisioned from the event, so it has to be delivered before anything settles it.
        await DemoPeople.DrainOutboxAsync(services, watermark, cancellationToken).ConfigureAwait(false);

        var record = services.GetRequiredService<RecordOfflinePaymentHandler>();
        async Task<PaymentId> CashAsync(ShopOrderDto order) =>
            await record.HandleAsync(new RecordOfflinePaymentCommand(
                    tenantId, ConnectionOwner.Studio(tenantId), PaymentClientId.ForCrmClient(order.ClientId), ShopOrderPaymentOrderId.For(order.Id),
                    order.TotalKopecks, "Оплата замовлення", "cash"), cancellationToken).ConfigureAwait(false);

        // Paid and given back: the money already returned.
        var refundedPayment = await CashAsync(refunded).ConfigureAwait(false);
        await services.GetRequiredService<RefundPaymentHandler>()
            .HandleAsync(new RefundPaymentCommand(
                tenantId, ConnectionOwner.Studio(tenantId), refundedPayment, "Повернення: не підійшло", "seed", "debts-refund-1"), cancellationToken)
            .ConfigureAwait(false);

        // Paid, then the order is cancelled: the payment becomes RefundOwed (PaymentRefundOwedOnShopOrderCancelledHandler), and the studio owes it back.
        await CashAsync(cancelled).ConfigureAwait(false);
        // #13691 — the cash confirms the shop order from an event; delivered here, or the host's worker writes the order under the cancel below.
        await DemoPeople.DrainOutboxAsync(services, watermark, cancellationToken).ConfigureAwait(false);
        await services.GetRequiredService<CancelOrderHandler>()
            .HandleAsync(new CancelOrderCommand(tenantId, new FlowOS.Modules.Shop.Domain.ValueObjects.OrderId(cancelled.Id)), cancellationToken)
            .ConfigureAwait(false);
        await DemoPeople.DrainOutboxAsync(services, watermark, cancellationToken).ConfigureAwait(false);
    }

    private static void ThrowIfFailed(IdentityResult result, string label)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Demo seed failed ({label}): {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }
}
