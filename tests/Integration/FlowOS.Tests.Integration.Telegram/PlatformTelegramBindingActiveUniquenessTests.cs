// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Telegram;

// #5991 — one Telegram account is the ACTIVE binding of at most one person, enforced by a partial unique
// index; the repository translates a lost race into the typed domain error.
[Trait("Category", "RequiresContainer")]
[Collection(TelegramPostgresCollection.Name)]
public sealed class PlatformTelegramBindingActiveUniquenessTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string BeforeIndexMigration = "20260907171642_AddTelegramSignInCodeConfirmationNumber";
    private const long TelegramUser = 777_000_111;

    private static readonly DateTimeOffset Now = new(2026, 9, 21, 12, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        var databaseName = $"telegram_active_binding_unique_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private DbContextOptions<TelegramDbContext> Options() =>
        new DbContextOptionsBuilder<TelegramDbContext>().UseNpgsql(_connectionString).Options;

    private static PlatformTelegramBinding Active(long telegramUser)
    {
        var binding = PlatformTelegramBinding.Issue(
            new PlatformActorId(Guid.NewGuid()), PlatformTelegramBinding.NewCode(), Now);
        binding.Activate(telegramUser, telegramUser, Now);
        return binding;
    }

    private async Task SaveThroughRepositoryAsync(PlatformTelegramBinding binding)
    {
        await using var ctx = new TelegramDbContext(Options());
        var repo = new PlatformTelegramBindingRepository(ctx);
        await repo.AddAsync(binding, CancellationToken.None);
        await repo.SaveChangesAsync(CancellationToken.None);
    }

    [Fact]
    public async Task SecondActiveBindingOnTheSameTelegramAccount_IsRefusedWithTheTypedDomainError()
    {
        await using (var ctx = new TelegramDbContext(Options()))
            await ctx.Database.MigrateAsync();

        await SaveThroughRepositoryAsync(Active(TelegramUser));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => SaveThroughRepositoryAsync(Active(TelegramUser)));

        Assert.Equal(PlatformTelegramBinding.TelegramAccountAlreadyBoundKey, ex.Message);
    }

    [Fact]
    public async Task RevokedAndPendingBindings_MayRepeatATelegramAccount()
    {
        await using (var ctx = new TelegramDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var revoked = Active(TelegramUser);
        revoked.Revoke(Now.AddMinutes(1));
        await SaveThroughRepositoryAsync(revoked);

        await SaveThroughRepositoryAsync(Active(TelegramUser));

        // Never activated: carries no Telegram user id at all, so it cannot collide.
        await SaveThroughRepositoryAsync(
            PlatformTelegramBinding.Issue(new PlatformActorId(Guid.NewGuid()), PlatformTelegramBinding.NewCode(), Now));

        await using var read = new TelegramDbContext(Options());
        Assert.Equal(2, await read.PlatformTelegramBindings.CountAsync(b => b.TelegramUserId == TelegramUser));
    }

    [Fact]
    public async Task Migration_WithDuplicateActiveBindings_FailsNamingTheCount_NotABareConstraintViolation()
    {
        await using (var ctx = new TelegramDbContext(Options()))
            await ctx.GetService<IMigrator>().MigrateAsync(BeforeIndexMigration);

        await using (var ctx = new TelegramDbContext(Options()))
        {
            ctx.PlatformTelegramBindings.AddRange(Active(TelegramUser), Active(TelegramUser),
                Active(TelegramUser + 1), Active(TelegramUser + 1), Active(TelegramUser + 2));
            await ctx.SaveChangesAsync();
        }

        await using var migrate = new TelegramDbContext(Options());
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => migrate.Database.MigrateAsync());

        var pg = Assert.IsType<PostgresException>(Unwrap(ex));
        Assert.Contains("telegram.platform_binding_active_duplicates: 2 Telegram account(s)", pg.MessageText);
        Assert.NotEqual(PostgresErrorCodes.UniqueViolation, pg.SqlState);
    }

    private static Exception Unwrap(Exception ex) => ex is PostgresException || ex.InnerException is null ? ex : Unwrap(ex.InnerException);
}
