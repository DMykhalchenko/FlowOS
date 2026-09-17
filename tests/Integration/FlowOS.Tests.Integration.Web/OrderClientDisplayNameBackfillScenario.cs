// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Xunit;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;

namespace FlowOS.Tests.Integration.Web;

// #5797 — the retroactive half of #5739, proven against a REAL database rather than fakes: an order
// provisioned before #5739 shipped has NO ClientDisplayName and nothing re-derives it (Order.Create is
// its only writer), which is exactly the gap that shipped with zero backfill and left 28 of 29
// unpaid demo-stand orders reading «Клієнт» on staging. This reproduces the Web-layer read path
// (HostPaymentClient.GetOutstandingInWindowAsync) by hand — resolve the CRM name for a null-named row,
// persist it via BackfillOrderClientDisplayNameCommand — and asserts the write actually reached Postgres,
// not just an in-memory aggregate.
[Trait("Category", "RequiresContainer")]
[Collection(ScenarioCollection.Name)]
public sealed class OrderClientDisplayNameBackfillScenario
{
    private readonly ScenarioWorld _world;

    public OrderClientDisplayNameBackfillScenario(ScenarioWorld world) => _world = world;

    [Fact]
    public async Task AnOrderWithNoClientDisplayName_IsBackfilledFromTheCrmClient_AndPersisted()
    {
        var world = _world;
        var tenant = TenantId.New();

        var crmClientId = await AStudioHasARegisteredClientAsync(world, tenant, "Оксана", "Ткаченко");
        var orderId = await AnOrderWasProvisionedBeforeTheFixShipped_WithNoClientDisplayName(world, tenant, crmClientId);

        await TheWebLayerReadPathResolvesAndPersistsTheName(world, tenant, crmClientId);

        var persisted = await ReloadOrderAsync(world, tenant, orderId);
        Assert.Equal("Оксана Ткаченко", persisted.ClientDisplayName);
    }

    // A second read of the same order must not clobber the now-persisted name with a stale/renamed CRM
    // record — the value was fixed AT OBLIGATION TIME and a later rename must not reach back into it.
    [Fact]
    public async Task ARepeatBackfillAttempt_NeverOverwritesTheNameAlreadyPersisted()
    {
        var world = _world;
        var tenant = TenantId.New();

        var crmClientId = await AStudioHasARegisteredClientAsync(world, tenant, "Оксана", "Ткаченко");
        var orderId = await AnOrderWasProvisionedBeforeTheFixShipped_WithNoClientDisplayName(world, tenant, crmClientId);
        await TheWebLayerReadPathResolvesAndPersistsTheName(world, tenant, crmClientId);

        // The CRM client's own name changes after the backfill already ran.
        await RenameClientAsync(world, tenant, crmClientId, "Марта", "Іванова");

        await TheWebLayerReadPathResolvesAndPersistsTheName(world, tenant, crmClientId);

        var persisted = await ReloadOrderAsync(world, tenant, orderId);
        Assert.Equal("Оксана Ткаченко", persisted.ClientDisplayName);
    }

    private static async Task<CrmClientId> AStudioHasARegisteredClientAsync(
        ScenarioWorld world, TenantId tenant, string firstName, string lastName)
    {
        await using var db = new CrmDbContext(world.OptionsFor<CrmDbContext>());
        var clients = new ClientRepository(db);

        var client = Client.Create(tenant, firstName, lastName, $"{Guid.NewGuid():N}@example.test", gdprConsentGiven: true);
        await clients.AddAsync(client, CancellationToken.None);
        await clients.SaveChangesAsync(CancellationToken.None);

        return client.Id;
    }

    private static async Task RenameClientAsync(ScenarioWorld world, TenantId tenant, CrmClientId clientId, string firstName, string lastName)
    {
        await using var db = new CrmDbContext(world.OptionsFor<CrmDbContext>());
        var clients = new ClientRepository(db);
        var client = await clients.FindAsync(clientId, tenant, CancellationToken.None) ?? throw new InvalidOperationException("client missing");

        client.UpdateProfile(firstName, lastName, client.Email, client.Phone);
        await clients.SaveChangesAsync(CancellationToken.None);
    }

    // What #5739 shipped: an order carrying its client's name only if it was PROVISIONED after that fix.
    // This is the pre-#5739 shape — Order.Create with no clientDisplayName at all — the exact row #5797
    // found 28 of 29 orders still in on staging.
    private static async Task<OrderId> AnOrderWasProvisionedBeforeTheFixShipped_WithNoClientDisplayName(
        ScenarioWorld world, TenantId tenant, CrmClientId crmClientId)
    {
        await using var db = new PaymentsDbContext(world.OptionsFor<PaymentsDbContext>());
        var orders = new OrderRepository(db);

        var order = Order.Create(
            tenant, ConnectionOwner.Studio(tenant), PaymentClientId.ForCrmClient(crmClientId.Value),
            "booking-1", 30000, "Хатха-йога", DateTimeOffset.UtcNow);
        await orders.AddAsync(order, CancellationToken.None);
        await orders.SaveChangesAsync(CancellationToken.None);

        return order.Id;
    }

    // The exact sequence HostPaymentClient.GetOutstandingInWindowAsync runs: read the outstanding orders,
    // and for any row with no name whose client is a CRM client, resolve it and persist it via the
    // Application-layer command — never by writing to Payments' schema from CRM's, which would break
    // module boundaries (proven the hard way: a migration doing this cross-schema join could not run
    // against a module migrated in isolation, see MigrationSmokeTests).
    private static async Task TheWebLayerReadPathResolvesAndPersistsTheName(ScenarioWorld world, TenantId tenant, CrmClientId crmClientId)
    {
        await using var paymentsDb = new PaymentsDbContext(world.OptionsFor<PaymentsDbContext>());
        var orders = new OrderRepository(paymentsDb);
        var queryHandler = new GetOutstandingOrdersInWindowQueryHandler(orders, new PaymentRepository(paymentsDb));

        var dtos = await queryHandler.HandleAsync(
            new GetOutstandingOrdersInWindowQuery(tenant, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1)),
            CancellationToken.None);

        await using var crmDb = new CrmDbContext(world.OptionsFor<CrmDbContext>());
        IClientRepository clients = new ClientRepository(crmDb);

        var backfill = new BackfillOrderClientDisplayNameHandler(orders);

        foreach (var dto in dtos)
        {
            if (!string.IsNullOrWhiteSpace(dto.ClientDisplayName) || dto.ClientKind != PaymentClientKind.CrmClient)
                continue;

            var client = await clients.FindAsync(crmClientId, tenant, CancellationToken.None);
            var resolvedName = client is null ? null : $"{client.FirstName} {client.LastName}".Trim();
            if (string.IsNullOrWhiteSpace(resolvedName))
                continue;

            await backfill.HandleAsync(
                new BackfillOrderClientDisplayNameCommand(tenant, new OrderId(dto.OrderId), resolvedName),
                CancellationToken.None);
        }
    }

    private static async Task<Order> ReloadOrderAsync(ScenarioWorld world, TenantId tenant, OrderId orderId)
    {
        await using var db = new PaymentsDbContext(world.OptionsFor<PaymentsDbContext>());
        var orders = new OrderRepository(db);
        return await orders.FindAsync(orderId, tenant, CancellationToken.None)
            ?? throw new InvalidOperationException("order missing");
    }
}
