// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Telegram;

/// <summary>#7553 / D34-O2 — the weekly count of Telegram sign-in codes against a real database: the window is [from, to] on
/// <c>CreatedAtUtc</c> and nothing else (no session, code or Telegram user is read).</summary>
[Trait("Category", "RequiresContainer")]
[Collection(TelegramPostgresCollection.Name)]
public sealed class TelegramSignInCodeCountTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"tg_signin_count_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = Db();
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private TelegramDbContext Db() =>
        new(new DbContextOptionsBuilder<TelegramDbContext>().UseNpgsql(_connectionString).Options);

    [Fact]
    public async Task CountsOnlyTheCodesMintedInTheWindow()
    {
        await using (var seed = Db())
        {
            seed.TelegramSignInCodes.Add(Issue(Now.AddDays(-1)));
            seed.TelegramSignInCodes.Add(Issue(Now.AddDays(-6)));
            seed.TelegramSignInCodes.Add(Issue(Now.AddDays(-8)));
            await seed.SaveChangesAsync();
        }

        await using var db = Db();
        var count = await new TelegramSignInCodeRepository(db).CountIssuedAsync(Now.AddDays(-7), Now, CancellationToken.None);

        Assert.Equal(2, count);
    }

    [Fact]
    public async Task AnEmptyWindow_IsAKnownZero()
    {
        await using var db = Db();

        var count = await new TelegramSignInCodeRepository(db).CountIssuedAsync(Now.AddDays(-7), Now, CancellationToken.None);

        Assert.Equal(0, count);
    }

    private static TelegramSignInCode Issue(DateTimeOffset at) =>
        TelegramSignInCode.Issue(Guid.NewGuid().ToString("N"), "secret-hash", "123456", at);
}
