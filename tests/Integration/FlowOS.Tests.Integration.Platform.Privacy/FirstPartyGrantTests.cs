// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.DeviceSessions;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

/// <summary>
/// ADR-0032 / #11867 — the three handlers of the first-party grant over a REAL database: the code is spent once, a changed stamp ends the session,
/// a spent refresh token ends it, sign-out removes the tokens. The clients and the account are small fakes; the repository is the real one.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class FirstPartyGrantTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string Client = "flowos-shell-android";
    private const string Redirect = "https://flowos.in.ua/app-link/callback";
    private const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    private const string Challenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";

    private static readonly DateTimeOffset Now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);

    private readonly Account _account = new();
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"platform_first_party_grant_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var db = Db();
        await db.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private sealed class Clients : IFirstPartyClientRegistry
    {
        public bool IsClient(string clientId) => clientId == Client;

        public bool IsRegistered(string clientId, string redirectUri) => clientId == Client && redirectUri == Redirect;
    }

    private sealed class Account : IFirstPartyAccountReader
    {
        public string Stamp { get; set; } = "stamp-1";

        public bool MaySignIn { get; set; } = true;

        public Task<FirstPartyAccountState?> ReadAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<FirstPartyAccountState?>(new FirstPartyAccountState(Stamp, MaySignIn));
    }

    private sealed class FixedClock(DateTimeOffset at) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => at;
    }

    private PlatformDbContext Db() => new(
        new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
            .Options);

    private async Task<string> CodeAsync(PlatformActorId actor)
    {
        await using var db = Db();
        var code = await new AuthorizeFirstPartyHandler(new Clients(), _account, new DeviceSessionRepository(db), new FixedClock(Now))
            .AuthorizeAsync(actor, Client, Redirect, Challenge, CancellationToken.None);
        return Assert.IsType<string>(code);
    }

    private async Task<FirstPartyTokenOutcome> ExchangeAsync(string code, DateTimeOffset at, string redirect = Redirect, string verifier = Verifier)
    {
        await using var db = Db();
        return await new IssueFirstPartyTokensHandler(new Clients(), _account, new DeviceSessionRepository(db), new FixedClock(at))
            .ExchangeCodeAsync(Client, code, redirect, verifier, "device-1", "Pixel", CancellationToken.None);
    }

    private async Task<FirstPartyTokenOutcome> RefreshAsync(string refreshToken, DateTimeOffset at)
    {
        await using var db = Db();
        return await new IssueFirstPartyTokensHandler(new Clients(), _account, new DeviceSessionRepository(db), new FixedClock(at))
            .RefreshAsync(Client, refreshToken, CancellationToken.None);
    }

    private async Task<(PlatformActorId Actor, FirstPartyIssuedTokens Tokens)> SignedInAsync()
    {
        var actor = PlatformActorId.New();
        var outcome = await ExchangeAsync(await CodeAsync(actor), Now.AddSeconds(5));
        return (actor, Assert.IsType<FirstPartyIssuedTokens>(outcome.Tokens));
    }

    [Fact]
    public async Task AnUnregisteredAddressOrAChallengeThatIsNotS256_GetsNoCode()
    {
        await using var db = Db();
        var handler = new AuthorizeFirstPartyHandler(new Clients(), _account, new DeviceSessionRepository(db), new FixedClock(Now));

        Assert.Null(await handler.AuthorizeAsync(PlatformActorId.New(), Client, "https://evil.example/cb", Challenge, CancellationToken.None));
        Assert.Null(await handler.AuthorizeAsync(PlatformActorId.New(), Client, Redirect, "short", CancellationToken.None));
        _account.MaySignIn = false;
        Assert.Null(await handler.AuthorizeAsync(PlatformActorId.New(), Client, Redirect, Challenge, CancellationToken.None));
    }

    [Fact]
    public async Task ACodeIsSpentOnce_AndMakesOneSessionWithOnePairOfTokens()
    {
        var actor = PlatformActorId.New();
        var code = await CodeAsync(actor);

        var first = await ExchangeAsync(code, Now.AddSeconds(5));
        var second = await ExchangeAsync(code, Now.AddSeconds(6));

        Assert.NotNull(first.Tokens);
        Assert.Null(second.Tokens);
        await using var read = Db();
        Assert.Equal(1, await read.Set<DeviceSession>().CountAsync(s => s.ActorId == actor));
        Assert.Equal(2, await read.Set<FirstPartyToken>().CountAsync(t => t.ActorId == actor));
    }

    [Fact]
    public async Task AWrongVerifierOrAddressOrAnExpiredCode_IsRefused_AndTheRightOneStillWorks()
    {
        var code = await CodeAsync(PlatformActorId.New());

        Assert.Null((await ExchangeAsync(code, Now.AddSeconds(5), verifier: "wrong-verifier")).Tokens);
        Assert.Null((await ExchangeAsync(code, Now.AddSeconds(5), redirect: "https://flowos.in.ua/app-link/other")).Tokens);
        Assert.Null((await ExchangeAsync(code, Now.AddSeconds(61))).Tokens);
        Assert.NotNull((await ExchangeAsync(code, Now.AddSeconds(30))).Tokens);
    }

    [Fact]
    public async Task ACodeMadeBeforeAPasswordChange_IsWorthNothingAfterIt()
    {
        var code = await CodeAsync(PlatformActorId.New());
        _account.Stamp = "stamp-2";

        Assert.Null((await ExchangeAsync(code, Now.AddSeconds(5))).Tokens);
    }

    [Fact]
    public async Task ARefreshGivesANewPair_AndTheOldRefreshTokenThenEndsTheSession()
    {
        var (actor, first) = await SignedInAsync();

        var second = await RefreshAsync(first.RefreshToken, Now.AddMinutes(10));
        Assert.NotNull(second.Tokens);
        Assert.NotEqual(first.RefreshToken, second.Tokens.RefreshToken);

        var replay = await RefreshAsync(first.RefreshToken, Now.AddMinutes(11));
        Assert.Null(replay.Tokens);

        await using var read = Db();
        var session = await read.Set<DeviceSession>().SingleAsync(s => s.ActorId == actor);
        Assert.Equal(DeviceSessionRevokeReason.RefreshReused, session.RevokeReason);
        Assert.Equal(0, await read.Set<FirstPartyToken>().CountAsync(t => t.SessionId == session.Id));
        Assert.Null((await RefreshAsync(second.Tokens.RefreshToken, Now.AddMinutes(12))).Tokens);
    }

    [Fact]
    public async Task AfterTheStampChanged_ARefreshIsRefused_AndTheSessionIsRevokedWithItsTokensRemoved()
    {
        var (actor, tokens) = await SignedInAsync();
        _account.Stamp = "stamp-2";

        Assert.Null((await RefreshAsync(tokens.RefreshToken, Now.AddMinutes(10))).Tokens);

        await using var read = Db();
        var session = await read.Set<DeviceSession>().SingleAsync(s => s.ActorId == actor);
        Assert.Equal(DeviceSessionRevokeReason.SecurityStampChanged, session.RevokeReason);
        Assert.Equal(0, await read.Set<FirstPartyToken>().CountAsync(t => t.SessionId == session.Id));
    }

    [Fact]
    public async Task ALockedAccount_CannotRefresh()
    {
        var (_, tokens) = await SignedInAsync();
        _account.MaySignIn = false;

        Assert.Null((await RefreshAsync(tokens.RefreshToken, Now.AddMinutes(10))).Tokens);
    }

    [Fact]
    public async Task SignOut_RevokesTheSession_AndAnUnknownTokenAnswersAsSuccess()
    {
        var (actor, tokens) = await SignedInAsync();

        await using (var db = Db())
        {
            var revoke = new RevokeFirstPartyTokenHandler(new Clients(), new DeviceSessionRepository(db), new FixedClock(Now.AddMinutes(1)));
            Assert.True(await revoke.RevokeAsync(Client, tokens.AccessToken, CancellationToken.None));
            Assert.True(await revoke.RevokeAsync(Client, "fos_ft_unknown", CancellationToken.None));
            Assert.False(await revoke.RevokeAsync("someone-else", tokens.AccessToken, CancellationToken.None));
        }

        await using var read = Db();
        var session = await read.Set<DeviceSession>().SingleAsync(s => s.ActorId == actor);
        Assert.Equal(DeviceSessionRevokeReason.SignedOut, session.RevokeReason);
        Assert.Equal(0, await read.Set<FirstPartyToken>().CountAsync(t => t.SessionId == session.Id));
        Assert.Null((await RefreshAsync(tokens.RefreshToken, Now.AddMinutes(2))).Tokens);
    }
}
