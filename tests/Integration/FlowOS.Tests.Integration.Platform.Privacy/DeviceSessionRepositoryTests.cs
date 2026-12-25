// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.DeviceSessions;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

/// <summary>
/// ADR-0032 / #11867 — the native shell's sessions against a REAL database: the lookup by hash, the two set-based deletions, and the one race
/// that matters, two requests spending the same refresh token, which only the <c>xmin</c> check of the token row can settle.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class DeviceSessionRepositoryTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"platform_device_sessions_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var db = Db();
        await db.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private PlatformDbContext Db() => new(
        new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
            .Options);

    private async Task<(DeviceSession Session, FirstPartyTokenPair Tokens)> GrantedAsync(PlatformActorId actor, string deviceId = "device-1")
    {
        var (session, tokens) = DeviceSession.Grant(actor, "flowos-shell-android", deviceId, "Pixel", "stamp-1", Now);
        await using var db = Db();
        var repository = new DeviceSessionRepository(db);
        await repository.AddAsync(session, tokens, CancellationToken.None);
        Assert.True(await repository.TrySaveChangesAsync(CancellationToken.None));
        return (session, tokens);
    }

    [Fact]
    public async Task ATokenIsFoundByTheHashOfItsValue_AndAnUnknownHashFindsNothing()
    {
        var (session, tokens) = await GrantedAsync(PlatformActorId.New());

        await using var db = Db();
        var repository = new DeviceSessionRepository(db);
        var found = await repository.FindTokenByHashAsync(FirstPartySecret.HashOf(tokens.RefreshValue), CancellationToken.None);

        Assert.NotNull(found);
        Assert.Equal(FirstPartyTokenKind.Refresh, found.Kind);
        Assert.Equal(session.Id, found.SessionId);
        Assert.Null(await repository.FindTokenByHashAsync(FirstPartySecret.HashOf("fos_fr_unknown"), CancellationToken.None));
    }

    [Fact]
    public async Task ARefreshRoundTrip_SpendsTheOldTokenAndStoresTheNewPair()
    {
        var actor = PlatformActorId.New();
        var (session, first) = await GrantedAsync(actor);

        await using (var db = Db())
        {
            var repository = new DeviceSessionRepository(db);
            var token = await repository.FindTokenByHashAsync(first.Refresh.Hash, CancellationToken.None);
            var owner = await repository.FindAsync(token!.SessionId, CancellationToken.None);
            var (check, second) = owner!.Refresh(token, "stamp-1", Now.AddMinutes(5));
            Assert.Equal(FirstPartyTokenCheck.Valid, check);
            await repository.AddTokensAsync(second!, CancellationToken.None);
            Assert.True(await repository.TrySaveChangesAsync(CancellationToken.None));
        }

        await using var read = Db();
        var spent = await read.Set<FirstPartyToken>().SingleAsync(t => t.Hash == first.Refresh.Hash);
        Assert.Equal(Now.AddMinutes(5), spent.RotatedAt);
        Assert.Equal(4, await read.Set<FirstPartyToken>().CountAsync(t => t.SessionId == session.Id));
    }

    [Fact]
    public async Task TwoRequestsSpendingTheSameRefreshToken_ExactlyOneSaveWins()
    {
        var (_, first) = await GrantedAsync(PlatformActorId.New());

        await using var dbA = Db();
        await using var dbB = Db();
        var a = new DeviceSessionRepository(dbA);
        var b = new DeviceSessionRepository(dbB);
        var tokenA = await a.FindTokenByHashAsync(first.Refresh.Hash, CancellationToken.None);
        var tokenB = await b.FindTokenByHashAsync(first.Refresh.Hash, CancellationToken.None);
        var sessionA = await a.FindAsync(tokenA!.SessionId, CancellationToken.None);
        var sessionB = await b.FindAsync(tokenB!.SessionId, CancellationToken.None);

        var (_, pairA) = sessionA!.Refresh(tokenA, "stamp-1", Now.AddMinutes(1));
        var (_, pairB) = sessionB!.Refresh(tokenB, "stamp-1", Now.AddMinutes(1));
        await a.AddTokensAsync(pairA!, CancellationToken.None);
        await b.AddTokensAsync(pairB!, CancellationToken.None);

        var firstSave = await a.TrySaveChangesAsync(CancellationToken.None);
        var secondSave = await b.TrySaveChangesAsync(CancellationToken.None);

        Assert.True(firstSave);
        Assert.False(secondSave);
        await using var read = Db();
        Assert.Equal(4, await read.Set<FirstPartyToken>().CountAsync());
    }

    [Fact]
    public async Task TheLoserOfARefreshRace_CanRevokeTheSessionThroughTheSameContext_AndNoNewTokenSurvives()
    {
        var actor = PlatformActorId.New();
        var (session, first) = await GrantedAsync(actor);

        await using var dbA = Db();
        await using var dbB = Db();
        var a = new DeviceSessionRepository(dbA);
        var b = new DeviceSessionRepository(dbB);
        var tokenA = await a.FindTokenByHashAsync(first.Refresh.Hash, CancellationToken.None);
        var tokenB = await b.FindTokenByHashAsync(first.Refresh.Hash, CancellationToken.None);
        var (_, pairA) = (await a.FindAsync(session.Id, CancellationToken.None))!.Refresh(tokenA!, "stamp-1", Now.AddMinutes(1));
        var (_, pairB) = (await b.FindAsync(session.Id, CancellationToken.None))!.Refresh(tokenB!, "stamp-1", Now.AddMinutes(1));
        await a.AddTokensAsync(pairA!, CancellationToken.None);
        await b.AddTokensAsync(pairB!, CancellationToken.None);
        Assert.True(await a.TrySaveChangesAsync(CancellationToken.None));
        Assert.False(await b.TrySaveChangesAsync(CancellationToken.None));

        await b.RevokeAfterLostRaceAsync(session.Id, DeviceSessionRevokeReason.RefreshReused, Now.AddMinutes(2), CancellationToken.None);

        await using var read = Db();
        var stored = await read.Set<DeviceSession>().SingleAsync(s => s.Id == session.Id);
        Assert.Equal(DeviceSessionRevokeReason.RefreshReused, stored.RevokeReason);
        Assert.Equal(0, await read.Set<FirstPartyToken>().CountAsync(t => t.SessionId == session.Id));
    }

    [Fact]
    public async Task TheListOfAPerson_HoldsTheirLiveSessionsOnly_NewestUseFirst()
    {
        var actor = PlatformActorId.New();
        await GrantedAsync(actor, "device-a");
        var (revoked, _) = await GrantedAsync(actor, "device-b");
        await GrantedAsync(PlatformActorId.New(), "someone-else");

        await using (var db = Db())
        {
            var repository = new DeviceSessionRepository(db);
            var session = await repository.FindAsync(revoked.Id, CancellationToken.None);
            session!.Revoke(DeviceSessionRevokeReason.EndedByPerson, Now.AddMinutes(1));
            await repository.DeleteTokensOfSessionAsync(session.Id, CancellationToken.None);
            Assert.True(await repository.TrySaveChangesAsync(CancellationToken.None));
        }

        await using var read = Db();
        var live = await new DeviceSessionRepository(read).ListLiveForActorAsync(actor, CancellationToken.None);

        var one = Assert.Single(live);
        Assert.NotEqual(revoked.Id, one.Id);
        Assert.Equal(0, await read.Set<FirstPartyToken>().CountAsync(t => t.SessionId == revoked.Id));
        Assert.NotNull(await new DeviceSessionRepository(read).FindAsync(revoked.Id, CancellationToken.None));
    }

    [Fact]
    public async Task ErasingAPerson_RemovesTheirSessionsAndTokens_AndNobodyElses()
    {
        var gone = PlatformActorId.New();
        var kept = PlatformActorId.New();
        await GrantedAsync(gone, "a");
        await GrantedAsync(gone, "b");
        var (keptSession, keptTokens) = await GrantedAsync(kept, "c");

        await using (var db = Db())
            Assert.Equal(2, await new DeviceSessionRepository(db).DeleteAllForActorAsync(gone, CancellationToken.None));

        await using var read = Db();
        Assert.Equal(0, await read.Set<DeviceSession>().CountAsync(s => s.ActorId == gone));
        Assert.Equal(0, await read.Set<FirstPartyToken>().CountAsync(t => t.ActorId == gone));
        Assert.Equal(keptSession.Id, (await read.Set<DeviceSession>().SingleAsync(s => s.ActorId == kept)).Id);
        Assert.NotNull(await new DeviceSessionRepository(read).FindTokenByHashAsync(keptTokens.Access.Hash, CancellationToken.None));
    }
}
