// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #5364 — subscription_accepted_terms gains the contract it belongs to (acceptance_order_id, accepted_at)
// so a resubscription can record a SECOND acceptance instead of overwriting the first. The new columns are
// NOT NULL with '' / 0001-01-01 defaults, which would silently detach every acceptance already written: the
// parent's terms_acceptance_order_id would match no child row, so CurrentAcceptedTerms — "which offer
// governs this subscriber" — would read EMPTY for everyone who had already bought.
//
// A fresh database has nothing to detach, so the migration smoke test passes either way. This is the test
// that can actually fail: it writes rows under the OLD schema first.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class SubscriptionTermsAcceptanceContractBackfillTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string BeforeBackfillMigration = "20260907181315_AddUserPasskeys";
    private const string BackfillMigration = "20260907234324_AddSubscriptionTermsAcceptanceContract";

    private static readonly DateTimeOffset AcceptedAt = new(2026, 9, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset EffectiveFrom = new(2026, 8, 29, 0, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_terms_contract_backfill_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PlatformDbContext> Options() =>
        new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    [Fact]
    public async Task TheBackfill_ReAttachesEveryExistingAcceptance_ToTheContractItWasAlwaysPartOf()
    {
        var subject = SubscriptionSubject.Studio(new TenantId(Guid.NewGuid()));

        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.GetService<IMigrator>().MigrateAsync(BeforeBackfillMigration);

        // Written with raw SQL, not through EF: the point is rows that exist under the OLD schema, and the
        // current model has columns that schema does not. Going through EF here would fail on the very
        // columns whose absence this test is about.
        var subscriptionId = Guid.NewGuid();
        await using (var ctx = new PlatformDbContext(Options()))
        {
            await ctx.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO platform.subscriptions
                    (id, plan, status, started_at, subject_id, subject_kind, dunning_attempt, cancel_requested,
                     period, terms_accepted_at, terms_acceptance_order_id)
                VALUES ({0}, 0, 0, {1}, {2}, 0, 0, false, 0, {1}, 'the-original-order');

                INSERT INTO platform.subscription_accepted_terms
                    (subscription_id, kind, document_id, version, effective_from)
                VALUES ({0}, 'PublicOffer', {3}, 3, {4}),
                       ({0}, 'RefundPolicy', {5}, 1, {4});
                """.Replace("{0}", $"'{subscriptionId}'")
                   .Replace("{1}", $"'{AcceptedAt:O}'")
                   .Replace("{2}", $"'{subject.Id}'")
                   .Replace("{3}", $"'{Guid.NewGuid()}'")
                   .Replace("{4}", $"'{EffectiveFrom:O}'")
                   .Replace("{5}", $"'{Guid.NewGuid()}'"));
        }

        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.GetService<IMigrator>().MigrateAsync(BackfillMigration);

        // The backfill itself is what BackfillMigration proves; the read below is asserting through the
        // NORMAL read path, which the current model always compiles against the LATEST schema — not a
        // frozen historical one. Any later migration that adds a column (e.g. #5985's
        // AddSubscriptionOperatorDunningHoldAndTrialExtended) would otherwise make this SELECT reference a
        // column that does not exist yet at BackfillMigration's checkpoint. Advance to latest before
        // reading, exactly as the sibling test below already does with `ctx.Database.MigrateAsync()`.
        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.Database.MigrateAsync();

        await using var read = new PlatformDbContext(Options());
        var stored = await read.Set<Subscription>()
            .AsNoTracking()
            .Include(s => s.AcceptedTerms)
            .FirstAsync(s => s.Subject == subject);

        // The evidence is still legible AS a contract, not merely still present as rows.
        Assert.Equal(2, stored.AcceptedTerms.Count);
        Assert.All(stored.AcceptedTerms, d => Assert.Equal("the-original-order", d.AcceptanceOrderId));
        Assert.All(stored.AcceptedTerms, d => Assert.Equal(AcceptedAt, d.AcceptedAt));

        // The read every surface actually uses. Without the backfill this is empty — the rows survive the
        // migration and the answer does not, which is the failure mode worth a container to catch.
        Assert.Equal(2, stored.CurrentAcceptedTerms.Count);
    }

    // The unique index moved from (subscription_id, kind) to (subscription_id, acceptance_order_id, kind).
    // If it had not, a resubscription's second acceptance would violate it and the repurchase would fail at
    // SaveChanges — the dead end #5364 closes, reappearing one layer down.
    [Fact]
    public async Task AfterTheMigration_ASecondAcceptanceOfTheSameKind_IsStorableUnderADifferentOrder()
    {
        var subject = SubscriptionSubject.Studio(new TenantId(Guid.NewGuid()));

        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.Database.MigrateAsync();

        await using (var ctx = new PlatformDbContext(Options()))
        {
            var subscription = Subscription.StartTrial(
                subject, SubscriptionPlan.Pro, BillingPeriod.Month, AcceptedAt, TimeSpan.FromDays(1));
            subscription.RecordTermsAcceptance(
                [AcceptedLegalDocument.Create(AcceptedLegalDocumentKind.PublicOffer, Guid.NewGuid(), 3, EffectiveFrom)],
                "the-first-order", AcceptedAt);
            ctx.Add(subscription);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new PlatformDbContext(Options()))
        {
            var subscription = await ctx.Set<Subscription>()
                .Include(s => s.AcceptedTerms)
                .FirstAsync(s => s.Subject == subject);
            subscription.ExpireTrial(AcceptedAt.AddDays(2));
            subscription.BeginResubscription(BillingPeriod.Year, AcceptedAt.AddDays(3));
            subscription.RecordTermsAcceptance(
                [AcceptedLegalDocument.Create(AcceptedLegalDocumentKind.PublicOffer, Guid.NewGuid(), 4, EffectiveFrom)],
                "the-second-order", AcceptedAt.AddDays(3));
            await ctx.SaveChangesAsync();
        }

        await using var read = new PlatformDbContext(Options());
        var stored = await read.Set<Subscription>()
            .AsNoTracking()
            .Include(s => s.AcceptedTerms)
            .FirstAsync(s => s.Subject == subject);

        Assert.Equal([3, 4], stored.AcceptedTerms.Select(d => d.Version).Order());
        Assert.Equal(4, Assert.Single(stored.CurrentAcceptedTerms).Version);
        Assert.Equal(BillingPeriod.Year, stored.Period);
        Assert.Equal(SubscriptionStatus.Suspended, stored.Status);
    }
}
