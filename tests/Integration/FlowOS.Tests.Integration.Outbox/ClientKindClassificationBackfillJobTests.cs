// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Web.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #4644 — the claim under test: the PaymentClientIdKind migration classifies every existing row
// 'PlatformActor' by construction (it no longer reads crm.clients, see that migration's own comment).
// This job is what corrects a row whose client_id actually names a CRM client, and it does so by reading
// both CrmDbContext and PaymentsDbContext together in the Web composition root -- legitimate here, not in
// a migration.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class ClientKindClassificationBackfillJobTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public ClientKindClassificationBackfillJobTests(OutboxFixture db) => _db = db;

    private CrmDbContext Crm() => new(new DbContextOptionsBuilder<CrmDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private PaymentsDbContext Payments() => new(new DbContextOptionsBuilder<PaymentsDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task OrderForARealCrmClient_IsReclassifiedFromPlatformActorToCrmClient()
    {
        var tenant = new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(Guid.NewGuid());
        var client = Client.Create(tenant, "Ніна", $"Д{Guid.NewGuid():N}", $"{Guid.NewGuid():N}@example.com", gdprConsentGiven: true);

        await using (var crm = Crm())
        {
            crm.Clients.Add(client);
            await crm.SaveChangesAsync();
        }

        // Created with a PlatformActor id -- the shape the migration leaves EVERY existing row in, since
        // it no longer classifies against crm.clients. The client's actual id (not the actor id used to
        // create the order) is written directly to simulate a row the OLD migration's classifying branch
        // would have caught, and this job now must.
        var order = Order.Create(
            tenant,
            FlowOS.Modules.Payments.Domain.ValueObjects.ConnectionOwner.Studio(tenant),
            PaymentClientId.ForPlatformActor(new FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId(Guid.NewGuid())),
            "test",
            1000,
            "test-subject",
            DateTimeOffset.UtcNow);

        await using (var payments = Payments())
        {
            payments.Orders.Add(order);
            await payments.SaveChangesAsync();

            // Overwrite client_id to the CRM client's id directly -- the migration writes 'PlatformActor'
            // unconditionally, so this is exactly the shape a pre-#4644 row is in: client_id names a real
            // CRM client, but client_kind still says PlatformActor.
            await payments.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE payments.orders SET client_id = {client.Id.Value} WHERE id = {order.Id.Value}");
        }

        var reclassified = await ClientKindClassificationBackfillJob.RunAsync(Payments(), NullLogger.Instance);

        Assert.True(reclassified >= 1);

        await using var verify = Payments();
        var stored = await verify.Orders.SingleAsync(o => o.Id == order.Id);
        Assert.Equal(PaymentClientKind.CrmClient, stored.ClientId.Kind);
        Assert.Equal(client.Id.Value, stored.ClientId.Value);
    }

    [Fact]
    public async Task OrderForAGenuinePlatformActor_StaysPlatformActor()
    {
        var tenant = new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(Guid.NewGuid());
        var order = Order.Create(
            tenant,
            FlowOS.Modules.Payments.Domain.ValueObjects.ConnectionOwner.Studio(tenant),
            PaymentClientId.ForPlatformActor(new FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId(Guid.NewGuid())),
            "test",
            1000,
            "test-subject",
            DateTimeOffset.UtcNow);

        await using (var payments = Payments())
        {
            payments.Orders.Add(order);
            await payments.SaveChangesAsync();
        }

        await ClientKindClassificationBackfillJob.RunAsync(Payments(), NullLogger.Instance);

        await using var verify = Payments();
        var stored = await verify.Orders.SingleAsync(o => o.Id == order.Id);
        Assert.Equal(PaymentClientKind.PlatformActor, stored.ClientId.Kind);
    }

    [Fact]
    public async Task SecondRun_ReclassifiesNothingNew()
    {
        var tenant = new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(Guid.NewGuid());
        var client = Client.Create(tenant, "Ніна", $"Д{Guid.NewGuid():N}", $"{Guid.NewGuid():N}@example.com", gdprConsentGiven: true);

        await using (var crm = Crm())
        {
            crm.Clients.Add(client);
            await crm.SaveChangesAsync();
        }

        var order = Order.Create(
            tenant,
            FlowOS.Modules.Payments.Domain.ValueObjects.ConnectionOwner.Studio(tenant),
            PaymentClientId.ForPlatformActor(new FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId(Guid.NewGuid())),
            "test",
            1000,
            "test-subject",
            DateTimeOffset.UtcNow);

        await using (var payments = Payments())
        {
            payments.Orders.Add(order);
            await payments.SaveChangesAsync();
            await payments.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE payments.orders SET client_id = {client.Id.Value} WHERE id = {order.Id.Value}");
        }

        var first = await ClientKindClassificationBackfillJob.RunAsync(Payments(), NullLogger.Instance);
        var second = await ClientKindClassificationBackfillJob.RunAsync(Payments(), NullLogger.Instance);

        Assert.True(first >= 1);
        Assert.Equal(0, second);
    }
}
