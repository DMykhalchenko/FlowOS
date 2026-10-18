// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Gamification.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Modules.Shop.Infrastructure.Persistence;
using FlowOS.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace FlowOS.Tests.Component;

// #4558 — ProCutoverGrandfatherBackfill enumerates "studios already using a Pro-gated feature" with raw
// cross-schema SQL, because no single module may see all three schemas. Raw SQL has no compiler behind it:
// #4545 renamed payments.payment_provider_connections.tenant_id to owner_id, the list kept the old name,
// and the app CRASHED AT STARTUP in a restart loop — a one-time trial backfill took staging down.
//
// This is the compiler that list never had. It compares every column the backfill reads against the EF
// model that owns the table, so the next rename fails a test instead of a deploy. It needs no database:
// the model is built from the mapping, and building a model does not open a connection.
public sealed class ProCutoverGrandfatherBackfillSourceTests
{
    [Fact]
    public void EverySourceColumnIsMappedByTheModelThatOwnsItsTable()
    {
        var models = new[]
        {
            ModelOf<ShopDbContext>(o => new ShopDbContext(o)),
            ModelOf<GamificationDbContext>(o => new GamificationDbContext(o)),
            ModelOf<PaymentsDbContext>(o => new PaymentsDbContext(o)),
        };

        foreach (var source in ProCutoverGrandfatherBackfill.Sources)
        {
            var entity = models
                .SelectMany(m => m.GetEntityTypes())
                .FirstOrDefault(e => e.GetTableName() == source.Table && e.GetSchema() == source.Schema);

            Assert.True(
                entity is not null,
                $"{source.Schema}.{source.Table} is read by the Pro-cutover backfill but is mapped by none of the models it can see.");

            foreach (var column in new[] { source.TenantColumn, source.FilterColumn }.OfType<string>())
            {
                Assert.True(
                    entity!.GetProperties().Any(p => p.GetColumnName() == column)
                    || entity.GetComplexProperties().SelectMany(c => c.ComplexType.GetProperties()).Any(p => p.GetColumnName() == column),
                    $"{source.Schema}.{source.Table} has no column '{column}', which the Pro-cutover backfill reads.");
            }
        }
    }

    // The payments source is the one #4545 moved, and the one whose filter carries meaning rather than
    // shape: a PRACTITIONER's connection belongs to a person who has no tenant (DEC-011 (only its InstructorAssignment part is DEC-031's)/DEC-094), so it
    // must never grandfather a studio. Asserted by value, not by reading the list back, so a filter
    // quietly dropped in a later edit fails here.
    [Fact]
    public void ThePaymentsSourceCountsStudioOwnedConnectionsOnly()
    {
        var payments = ProCutoverGrandfatherBackfill.Sources
            .Single(s => s is { Schema: "payments", Table: "payment_provider_connections" });

        Assert.Equal("owner_id", payments.TenantColumn);
        Assert.Equal("owner_kind", payments.FilterColumn);
        Assert.Equal("Studio", payments.FilterValue);
    }

    private static IModel ModelOf<TContext>(Func<DbContextOptions<TContext>, TContext> create)
        where TContext : DbContext
    {
        var options = new DbContextOptionsBuilder<TContext>()
            // No credentials, and none needed: building a model reads the mapping only, and never opens
            // a connection. (Spelling one out here also trips the repository's own secret scanner.)
            .UseNpgsql("Host=localhost;Database=model-only")
            .Options;
        using var context = create(options);
        return context.Model;
    }
}
