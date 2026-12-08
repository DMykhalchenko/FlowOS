// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Shop.Application.Commands;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Application.Quotas;
using FlowOS.Modules.Shop.Domain.ValueObjects;
using FlowOS.Web.Payments;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// #8334 — the shop of the host demo studio (demo-s7): the verification of boards Shop / ShopIssue found the seed
// creates no products and no orders, so neither the «Нові замовлення» rows, the «Видати» key nor the low-stock mark
// could be compared. Four products where the plan allows them, three without Pro (one low on stock) and two new orders: one paid, one to pay on issue.
// Create-once per studio by the presence of any product: a host who edited the catalogue is never overwritten.
internal sealed class DemoHostShopScenario : ISeedScenario
{
    internal const string TenantSlug = "demo-s7";
    private const string Category = "Інвентар";
    private const string MatName = "Килимок 4 мм";
    private const int LowStockThreshold = 3;

    public string Name => "demo-host-shop";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        if (await services.GetRequiredService<ITenantRepository>().FindBySlugAsync(TenantSlug, cancellationToken).ConfigureAwait(false) is not { } studio)
            return;

        var tenantId = studio.Id;
        var products = await services.GetRequiredService<IProductRepository>().GetAllByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (products.Count > 0)
        {
            // A stand seeded before the low-stock threshold existed (#7334): the mat gets it once, so the red «залишилось 2» of the board can be compared.
            if (products.FirstOrDefault(p => p.Name == MatName && p.LowStockThreshold is null) is { } seededMat)
                await SetMatThresholdAsync(services, tenantId, seededMat.Id, cancellationToken).ConfigureAwait(false);
            return;
        }

        var watermark = await DemoPeople.OutboxWatermarkAsync(services, cancellationToken).ConfigureAwait(false);
        var createProduct = services.GetRequiredService<CreateProductHandler>();
        var mat = await createProduct.HandleAsync(new CreateProductCommand(tenantId, MatName, Category, 120_000, Stock: 3), cancellationToken).ConfigureAwait(false);
        await SetMatThresholdAsync(services, tenantId, new ProductId(mat.Id), cancellationToken).ConfigureAwait(false);
        var block = await createProduct.HandleAsync(new CreateProductCommand(tenantId, "Блок для йоги", Category, 35_000, Stock: 12), cancellationToken).ConfigureAwait(false);
        await createProduct.HandleAsync(new CreateProductCommand(tenantId, "Ремінь", Category, 28_000, Stock: 8), cancellationToken).ConfigureAwait(false);
        // #12421 — without Pro the studio sells three (D52-X66d, board ShopLimit); the fourth of board Shop is seeded only where there is a place for it.
        if (await HasRoomAsync(services.GetRequiredService<ShopProductQuota>(), tenantId, cancellationToken).ConfigureAwait(false))
            await createProduct.HandleAsync(new CreateProductCommand(tenantId, "Сертифікат на 5 занять", "Сертифікати", 110_000, Stock: 0), cancellationToken).ConfigureAwait(false);

        var createClient = services.GetRequiredService<CreateClientHandler>();
        var iryna = await createClient
            .HandleAsync(new CreateClientCommand(tenantId, "Ірина", "Мороз", "shop.iryna@demo.flowos.ua", Phone: null, GdprConsentGiven: true), cancellationToken)
            .ConfigureAwait(false);
        var oksana = await createClient
            .HandleAsync(new CreateClientCommand(tenantId, "Оксана", "Ткач", "shop.oksana@demo.flowos.ua", Phone: null, GdprConsentGiven: true), cancellationToken)
            .ConfigureAwait(false);

        var place = services.GetRequiredService<PlaceOrderHandler>();
        var paid = await place
            .HandleAsync(new PlaceOrderCommand(tenantId, new ShopClientId(iryna.Id), [new OrderItemRequest(mat.Id, 1)]), cancellationToken)
            .ConfigureAwait(false);
        await place
            .HandleAsync(new PlaceOrderCommand(tenantId, new ShopClientId(oksana.Id), [new OrderItemRequest(block.Id, 1)]), cancellationToken)
            .ConfigureAwait(false);

        // The Payments order is provisioned from the event, so it has to be delivered before anything settles it.
        await DemoPeople.DrainOutboxAsync(services, watermark, cancellationToken).ConfigureAwait(false);
        await services.GetRequiredService<RecordOfflinePaymentHandler>()
            .HandleAsync(new RecordOfflinePaymentCommand(
                tenantId, ConnectionOwner.Studio(tenantId), PaymentClientId.ForCrmClient(paid.ClientId),
                ShopOrderPaymentOrderId.For(paid.Id), paid.TotalKopecks, "Оплата замовлення", "cash"), cancellationToken)
            .ConfigureAwait(false);
    }

    internal static async Task<bool> HasRoomAsync(ShopProductQuota quota, TenantId tenantId, CancellationToken cancellationToken) =>
        !quota.LimitsOn || !(await quota.ReadAsync(tenantId, cancellationToken).ConfigureAwait(false)).IsReached;

    private static Task SetMatThresholdAsync(IServiceProvider services, TenantId tenantId, ProductId mat, CancellationToken cancellationToken) =>
        services.GetRequiredService<SetLowStockThresholdHandler>()
            .HandleAsync(new SetLowStockThresholdCommand(tenantId, mat, LowStockThreshold), cancellationToken);
}
