// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #5991 — one CONFIRMED holder per phone number, enforced by the database because the application-level
// guards (AccountPhoneConflictLookup) are check-then-write and cannot close a race.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class UniqueConfirmedPhoneIndexTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string BeforeIndexMigration = "20260921074924_AddPlatformAdminLookupAudit";

    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        var databaseName = $"flowos_unique_confirmed_phone_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private DbContextOptions<PlatformDbContext> Options() =>
        new DbContextOptionsBuilder<PlatformDbContext>().UseNpgsql(_connectionString).Options;

    // Distinct UserName, same PhoneNumber: the shape production actually has — Identity's own unique
    // index on the key is not what is under test.
    private static FlowOSUser Holder(string phone, string userName, bool confirmed)
    {
        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create(phone));
        user.UserName = userName;
        user.NormalizedUserName = userName.ToUpperInvariant();
        user.PhoneNumberConfirmed = confirmed;
        return user;
    }

    [Fact]
    public async Task SecondConfirmedHolderOfTheSameNumber_IsRefusedByTheIndex_AsARecognisedViolation()
    {
        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.Database.MigrateAsync();

        await using (var ctx = new PlatformDbContext(Options()))
        {
            ctx.Users.Add(Holder("+380671234567", "first@example.test", confirmed: true));
            await ctx.SaveChangesAsync();
        }

        await using var second = new PlatformDbContext(Options());
        second.Users.Add(Holder("+380671234567", "second@example.test", confirmed: true));

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => second.SaveChangesAsync());

        Assert.True(ConfirmedPhoneUniqueViolation.Is(ex));
    }

    [Fact]
    public async Task UnconfirmedHolders_MayShareANumberWithAConfirmedOne()
    {
        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.Database.MigrateAsync();

        await using var write = new PlatformDbContext(Options());
        write.Users.Add(Holder("+380671234568", "a@example.test", confirmed: true));
        write.Users.Add(Holder("+380671234568", "b@example.test", confirmed: false));
        write.Users.Add(Holder("+380671234568", "c@example.test", confirmed: false));

        await write.SaveChangesAsync();

        Assert.Equal(3, await write.Users.CountAsync(u => u.PhoneNumber == "+380671234568"));
    }

    [Fact]
    public async Task Migration_WithDuplicateConfirmedHolders_FailsNamingTheCount_NotABareConstraintViolation()
    {
        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.GetService<IMigrator>().MigrateAsync(BeforeIndexMigration);

        await using (var ctx = new PlatformDbContext(Options()))
        {
            ctx.Users.Add(Holder("+380671234569", "p1@example.test", confirmed: true));
            ctx.Users.Add(Holder("+380671234569", "p2@example.test", confirmed: true));
            ctx.Users.Add(Holder("+380671234570", "q1@example.test", confirmed: true));
            ctx.Users.Add(Holder("+380671234570", "q2@example.test", confirmed: true));
            await ctx.SaveChangesAsync();
        }

        await using var migrate = new PlatformDbContext(Options());
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => migrate.Database.MigrateAsync());

        var pg = Assert.IsType<PostgresException>(Unwrap(ex));
        Assert.Contains("account.confirmed_phone_duplicates: 2 confirmed phone number(s)", pg.MessageText);
        Assert.NotEqual(PostgresErrorCodes.UniqueViolation, pg.SqlState);
    }

    private static Exception Unwrap(Exception ex) => ex is PostgresException || ex.InnerException is null ? ex : Unwrap(ex.InnerException);
}
