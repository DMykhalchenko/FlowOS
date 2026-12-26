// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Access;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Merges;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Subscriptions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// DEC-429 / #12068 — a Pro card carries who saved it: the migration attributes the cards saved before that, and an account deletion reads them back.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class BillingCardSaverTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string PreviousMigration = "20261207214510_SubscriptionRowVersion";
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";
    private int _phone = 1_140_000;

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_billing_card_saver_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private PlatformDbContext Context() =>
        new(new DbContextOptionsBuilder<PlatformDbContext>().UseNpgsql(_connectionString).Options);

    [Fact]
    public async Task CardsSavedBefore_AreAttributedToTheirPersonOrTheSpacesOneOwner_AndToNobodyWhereThatCannotBeTold()
    {
        var practitioner = Guid.NewGuid();
        var named = TenantId.New();
        var oneHost = TenantId.New();
        var twoHosts = TenantId.New();
        var owner = Guid.NewGuid();
        Guid onlyHost;

        await using (var ctx = Context())
            await ctx.GetService<IMigrator>().MigrateAsync(PreviousMigration);

        await using (var ctx = Context())
        {
            // The users are written through today's model, which is ahead of this schema (#13571):
            // its later columns are there for the seeding only, so the migration can add them itself.
            await ctx.Database.ExecuteSqlRawAsync(
                """ALTER TABLE public."AspNetUsers" ADD accepted_terms_version integer, ADD accepted_policy_version integer, ADD documents_accepted_at timestamptz""");

            // An owner row wins over the space's Hosts.
            await ctx.Database.ExecuteSqlAsync(
                $"INSERT INTO platform.space_members (id, tenant_id, actor_id, role, status, created_at_utc, joined_at_utc) VALUES ({Guid.NewGuid()}, {named.Value}, {owner}, 'Owner', 'Active', {Now}, {Now})");
            await AddHostAsync(ctx, named);

            // No owner row: the one Host who is not there as an administrator.
            onlyHost = await AddHostAsync(ctx, oneHost);
            var administrator = await AddHostAsync(ctx, oneHost);
            await ctx.Database.ExecuteSqlAsync(
                $"INSERT INTO platform.space_members (id, tenant_id, actor_id, role, status, created_at_utc, joined_at_utc) VALUES ({Guid.NewGuid()}, {oneHost.Value}, {administrator}, 'Administrator', 'Active', {Now}, {Now})");

            await AddHostAsync(ctx, twoHosts);
            await AddHostAsync(ctx, twoHosts);

            foreach (var (kind, subject) in new[] { (1, practitioner), (0, named.Value), (0, oneHost.Value), (0, twoHosts.Value) })
            {
                await ctx.Database.ExecuteSqlAsync(
                    $"INSERT INTO platform.billing_payment_methods (id, subject_kind, subject_id, provider, token, token_hash, card_brand, card_last4, status, saved_at) VALUES ({Guid.NewGuid()}, {kind}, {subject}, 0, 'tok', 'hash', 'Visa', '4242', 0, {Now})");
            }

            await ctx.Database.ExecuteSqlRawAsync(
                """ALTER TABLE public."AspNetUsers" DROP accepted_terms_version, DROP accepted_policy_version, DROP documents_accepted_at""");
        }

        await using (var ctx = Context())
            await ctx.Database.MigrateAsync();

        await using var read = Context();
        var savers = (await read.BillingPaymentMethods.AsNoTracking().ToListAsync()).ToDictionary(c => c.Subject.Id, c => c.SavedBy?.Value);

        Assert.Equal(practitioner, savers[practitioner]);
        Assert.Equal(owner, savers[named.Value]);
        Assert.Equal(onlyHost, savers[oneHost.Value]);
        Assert.Null(savers[twoHosts.Value]);
    }

    [Fact]
    public async Task TheCardsOfAPerson_AreThoseTheySavedAndTheirOwn_AccountsMergedIntoThemIncluded()
    {
        var person = PlatformActorId.New();
        var mergedIn = PlatformActorId.New();
        var mergedEarlier = PlatformActorId.New();
        var other = PlatformActorId.New();

        await using (var ctx = Context())
        {
            await ctx.Database.MigrateAsync();
            ctx.AccountMerges.Add(Merged(person, mergedIn));
            ctx.AccountMerges.Add(Merged(mergedIn, mergedEarlier));
            ctx.BillingPaymentMethods.AddRange(
                Card("space", SubscriptionSubject.Studio(TenantId.New()), person),
                Card("own-without-saver", SubscriptionSubject.Practitioner(person), null),
                Card("space-of-merged", SubscriptionSubject.Studio(TenantId.New()), mergedEarlier),
                Card("own-of-merged", SubscriptionSubject.Practitioner(mergedIn), null),
                Card("someone-else", SubscriptionSubject.Studio(TenantId.New()), other),
                Card("unattributed", SubscriptionSubject.Studio(TenantId.New()), null));
            await ctx.SaveChangesAsync();
        }

        await using var read = Context();
        var cards = await new BillingPaymentMethodRepository(read).GetOfPersonAsync(person, CancellationToken.None);

        Assert.Equal(
            ["own-of-merged", "own-without-saver", "space", "space-of-merged"],
            cards.Select(c => c.Token.Value).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task OnlyATombstonedAccount_ReadsAsDeleted()
    {
        Guid living;
        Guid deleted;
        await using (var ctx = Context())
        {
            await ctx.Database.MigrateAsync();
            living = await AddHostAsync(ctx, TenantId.New());
            deleted = await AddHostAsync(ctx, TenantId.New());
            (await ctx.Users.SingleAsync(u => u.Id == deleted)).EraseForDeletion(Now);
            await ctx.SaveChangesAsync();
        }

        await using var read = Context();
        var cards = new BillingPaymentMethodRepository(read);

        Assert.True(await cards.IsAccountDeletedAsync(new PlatformActorId(deleted), CancellationToken.None));
        Assert.False(await cards.IsAccountDeletedAsync(new PlatformActorId(living), CancellationToken.None));
    }

    [Fact]
    public async Task AnAccountMergedIntoOneThatWasDeleted_ReadsAsDeleted()
    {
        var retired = PlatformActorId.New();
        var between = PlatformActorId.New();
        await using (var ctx = Context())
        {
            await ctx.Database.MigrateAsync();
            var survivor = await AddHostAsync(ctx, TenantId.New());
            ctx.AccountMerges.Add(Merged(between, retired));
            ctx.AccountMerges.Add(Merged(new PlatformActorId(survivor), between));
            (await ctx.Users.SingleAsync(u => u.Id == survivor)).EraseForDeletion(Now);
            await ctx.SaveChangesAsync();
        }

        await using var read = Context();
        Assert.True(await new BillingPaymentMethodRepository(read).IsAccountDeletedAsync(retired, CancellationToken.None));
    }

    private static AccountMerge Merged(PlatformActorId survivor, PlatformActorId retired)
    {
        var merge = AccountMerge.Start(PlatformActorId.New(), survivor.Value, retired.Value, "one person", Now);
        merge.CompletePlatformStep(Now);
        return merge;
    }

    private static BillingPaymentMethod Card(string token, SubscriptionSubject subject, PlatformActorId? savedBy) =>
        BillingPaymentMethod.Save(subject, BillingProvider.LiqPay, new RecurringToken(token), $"hash-{token}", new CardDisplay("Visa", "4242"), Now, savedBy);

    private async Task<Guid> AddHostAsync(PlatformDbContext ctx, TenantId tenant)
    {
        var user = FlowOSUser.CreateTenantUser(AccountPhoneKey.Create($"+38067{++_phone}"), tenant, $"{Guid.NewGuid():N}@example.com");
        user.NormalizedUserName = user.UserName!.ToUpperInvariant();
        user.NormalizedEmail = user.Email!.ToUpperInvariant();
        ctx.Users.Add(user);

        var role = await ctx.Roles.SingleOrDefaultAsync(r => r.Name == FlowOSRoles.Host);
        if (role is null)
        {
            role = new FlowOSRole(FlowOSRoles.Host) { NormalizedName = FlowOSRoles.Host.ToUpperInvariant() };
            ctx.Roles.Add(role);
        }

        ctx.UserRoles.Add(new IdentityUserRole<Guid> { UserId = user.Id, RoleId = role.Id });
        await ctx.SaveChangesAsync();
        return user.Id;
    }
}
