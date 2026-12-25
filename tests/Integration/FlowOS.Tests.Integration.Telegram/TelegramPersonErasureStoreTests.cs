// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using FlowOS.Modules.Telegram.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Telegram;

// #12080 (owner, 04.12) — a deleted account keeps no Telegram binding, and a Telegram sign-in cannot reach it. Both sign-in paths resolve the
// account through PlatformTelegramBindingRepository.FindActiveByTelegramUserIdAsync (TelegramSignInHandler.ConfirmAsync, the bot's
// confirmation; TelegramSignInEndpoints, the browser's completion): with no binding the first asks for a contact to REGISTER and the second
// answers telegram_no_account — neither signs anyone into the deleted account. Measured here on a real PostgreSQL, where ExecuteDelete runs.
[Trait("Category", "RequiresContainer")]
[Collection(TelegramPostgresCollection.Name)]
public sealed class TelegramPersonErasureStoreTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private const long TelegramUser = 700_100_200;

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"tg_erasure_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = Db();
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private TelegramDbContext Db() =>
        new(new DbContextOptionsBuilder<TelegramDbContext>().UseNpgsql(_connectionString).Options);

    private static PlatformTelegramBinding ActivePlatform(PlatformActorId actor, long telegramUser)
    {
        var binding = PlatformTelegramBinding.Issue(actor, PlatformTelegramBinding.NewCode(), Now);
        binding.Activate(telegramUser, telegramUser, Now.AddMinutes(1));
        return binding;
    }

    private static TelegramIdentityBinding ActiveSpace(TenantId tenant, PlatformActorId actor, long telegramUser)
    {
        var binding = TelegramIdentityBinding.CreatePending(tenant, telegramUser, telegramUser, "Olena K", "uk");
        binding.Activate(actor);
        return binding;
    }

    private async Task SeedAsync(params object[] rows)
    {
        await using var db = Db();
        db.AddRange(rows);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task EveryBindingOfThePerson_IsDeleted_InEverySpace_AndNobodyElsesIsTouched()
    {
        var person = PlatformActorId.New();
        var other = PlatformActorId.New();
        var expiredCode = PlatformTelegramBinding.Issue(person, PlatformTelegramBinding.NewCode(), Now);
        var stranger = TelegramIdentityBinding.CreatePending(TenantId.New(), 555, 555, "Not linked", null);
        await SeedAsync(
            ActivePlatform(person, TelegramUser), expiredCode, ActivePlatform(other, 800_000_001),
            ActiveSpace(TenantId.New(), person, TelegramUser), ActiveSpace(TenantId.New(), person, TelegramUser),
            ActiveSpace(TenantId.New(), other, 800_000_001), stranger);

        await using (var db = Db())
            Assert.Equal((2, 2), await new TelegramPersonErasureStore(db).DeleteBindingsOfAsync(person, default));

        await using var read = Db();
        Assert.False(await read.PlatformTelegramBindings.AnyAsync(b => b.ActorId == person));
        Assert.False(await read.TelegramIdentityBindings.AnyAsync(b => b.ActorId == person));
        Assert.False(await read.TelegramIdentityBindings.AnyAsync(b => b.TelegramUserId == TelegramUser));
        Assert.Equal(1, await read.PlatformTelegramBindings.CountAsync(b => b.ActorId == other));
        Assert.Equal(2, await read.TelegramIdentityBindings.CountAsync());
        Assert.Equal(ProbeAnswer.Zero, await new TelegramBindingEmptinessProbe(read).ProbeAsync(person, default));
    }

    [Fact]
    public async Task ATelegramSignIn_AfterTheAccountIsDeleted_FindsNoAccountToEnter()
    {
        var person = PlatformActorId.New();
        await SeedAsync(ActivePlatform(person, TelegramUser));

        await using (var before = Db())
            Assert.Equal(person, (await new PlatformTelegramBindingRepository(before).FindActiveByTelegramUserIdAsync(TelegramUser, default))!.ActorId);

        await using (var db = Db())
            await new TelegramPersonErasureStore(db).DeleteBindingsOfAsync(person, default);

        await using var after = Db();
        Assert.Null(await new PlatformTelegramBindingRepository(after).FindActiveByTelegramUserIdAsync(TelegramUser, default));
    }

    [Fact]
    public async Task ASecondRun_DeletesNothing()
    {
        var person = PlatformActorId.New();
        await SeedAsync(ActivePlatform(person, TelegramUser), ActiveSpace(TenantId.New(), person, TelegramUser));

        await using (var db = Db())
            await new TelegramPersonErasureStore(db).DeleteBindingsOfAsync(person, default);
        await using var again = Db();

        Assert.Equal((0, 0), await new TelegramPersonErasureStore(again).DeleteBindingsOfAsync(person, default));
    }
}
