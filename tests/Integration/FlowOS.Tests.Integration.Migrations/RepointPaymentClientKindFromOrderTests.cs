// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #11600: money recorded by hand for a debt filed under a person was written with client_kind = CrmClient and the person's actor id, so erasure and
// account merge, which select rows by (client_kind, client_id), never saw it. The migration copies the order's kind onto the payment — and only there.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class RepointPaymentClientKindFromOrderTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string BeforeMigration = "20261123125132_AddPaymentCreditedAt";

    private const string Actor = "PlatformActor";
    private const string Crm = "CrmClient";

    private static readonly DateTimeOffset CreatedAt = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

    private readonly TenantId _tenantId = new(Guid.NewGuid());

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_repoint_kind_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() => new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task OnlyTheRowWhoseKindDisagreesWithItsOrder_GetsTheOrdersKind()
    {
        var person = Guid.NewGuid();
        var otherPerson = Guid.NewGuid();
        var actorOrder = Guid.NewGuid();
        var crmOrder = Guid.NewGuid();
        var misfiled = Guid.NewGuid();
        var alreadyRight = Guid.NewGuid();
        var anotherPersonsRow = Guid.NewGuid();
        var crmClientsOwnRow = Guid.NewGuid();

        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.GetService<IMigrator>().MigrateAsync(BeforeMigration);

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            await SeedOrderAsync(ctx, actorOrder, person, Actor);
            await SeedOrderAsync(ctx, crmOrder, person, Crm);

            // The residue: the order says the person is a platform actor, the payment says a CRM client with the same id.
            await SeedPaymentAsync(ctx, misfiled, actorOrder, person, Crm);

            // Controls — each differs from the residue in exactly one thing, and the migration must leave it alone.
            await SeedPaymentAsync(ctx, alreadyRight, actorOrder, person, Actor);
            await SeedPaymentAsync(ctx, anotherPersonsRow, actorOrder, otherPerson, Crm);
            await SeedPaymentAsync(ctx, crmClientsOwnRow, crmOrder, person, Crm);
        }

        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        await using var verify = new PaymentsDbContext(Options());

        // The assertion that fails if the UPDATE does nothing.
        Assert.Equal(Actor, await KindOfAsync(verify, misfiled));

        Assert.Equal(Actor, await KindOfAsync(verify, alreadyRight));
        Assert.Equal(Crm, await KindOfAsync(verify, anotherPersonsRow));
        Assert.Equal(Crm, await KindOfAsync(verify, crmClientsOwnRow));
    }

    private Task SeedOrderAsync(PaymentsDbContext ctx, Guid orderId, Guid clientId, string clientKind) =>
        ctx.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO payments.orders
                (id, tenant_id, client_id, client_kind, payee_id, payee_kind, amount_due_kopecks, description, created_at, subject_refs)
            VALUES ({0}, {1}, {2}, {3}, {1}, 'Studio', 35000, 'seed', {4}, ARRAY[{5}])
            """,
            orderId, _tenantId.Value, clientId, clientKind, CreatedAt, $"seed-{orderId}");

    private Task SeedPaymentAsync(PaymentsDbContext ctx, Guid paymentId, Guid orderId, Guid clientId, string clientKind) =>
        ctx.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO payments.payments
                (id, tenant_id, provider_order_ref, order_id, client_id, client_kind, amount_kopecks, description, status, kind, created_at)
            VALUES ({0}, {1}, {2}, {3}, {4}, {5}, 35000, 'seed', 0, 0, {6})
            """,
            paymentId, _tenantId.Value, $"ref-{paymentId}", orderId, clientId, clientKind, CreatedAt);

    private static async Task<string> KindOfAsync(PaymentsDbContext ctx, Guid paymentId)
    {
        var kinds = await ctx.Database.SqlQuery<string>($"SELECT client_kind AS \"Value\" FROM payments.payments WHERE id = {paymentId}").ToListAsync();
        return Assert.Single(kinds);
    }
}
