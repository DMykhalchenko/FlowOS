// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// #11449 against a real database: a person's saved cards read newest first, and two cards saved in one instant keep one order. The heap keeps the order of insertion, so the
// cards are saved one at a time AGAINST the order the read must give.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class StoredPaymentMethodListOrderTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_spm_order_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new PaymentsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() => new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task TheCardsOfAPerson_SavedAtOneInstant_ReadTheIdAfterTheTime()
    {
        var tenant = TenantId.New();
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var at = new DateTimeOffset(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);
        var cards = Enumerable.Range(0, 4)
            .Select(i => StoredPaymentMethod.Save(tenant, client, PaymentProvider.Monobank, new ProviderToken($"enc:{i}"), $"hash-{i}", new MaskedCardDisplay("Visa", $"190{i}", null, null), at))
            .OrderByDescending(c => c.Id.Value.ToString(), StringComparer.Ordinal)
            .ToList();
        foreach (var card in cards)
        {
            await using var write = new PaymentsDbContext(Options());
            await new StoredPaymentMethodRepository(write).TryAddAsync(card, CancellationToken.None);
        }

        await using var read = new PaymentsDbContext(Options());
        var byTheDatabase = await read.StoredPaymentMethods.Where(m => m.TenantId == tenant && m.ClientId == client)
            .OrderByDescending(m => m.SavedAt).ThenBy(m => m.Id).Select(m => m.Id).ToListAsync();
        var found = await new StoredPaymentMethodRepository(read).GetByClientAsync(tenant, client, CancellationToken.None);

        Assert.Equal(byTheDatabase, found.Select(m => m.Id));
    }
}
