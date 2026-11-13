using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;
using Xunit;

namespace FlowOS.Tests.Unit.Messenger.Application;

// Meta v2 L1 (#10243) — a teacher's «Підключити Instagram»: the consent's account is kept as confirmed; one person per live account.
public sealed class PractitionerInstagramHandlersTests
{
    private static readonly PlatformActorId Olena = new(Guid.NewGuid());
    private static readonly PlatformActorId Maria = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 21, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Complete_FirstConsent_KeepsTheAccountAndAsksInstagramWithTheExchangedToken()
    {
        var instagram = new FakeInstagram { Profile = new("178", "olena.koval", "Media_Creator") };
        var repo = new FakeRepo();

        await Complete(instagram, repo).HandleAsync(new(Olena, "code-1", "https://flowos.example/connect/instagram/callback"), CancellationToken.None);

        var added = Assert.Single(repo.Rows);
        Assert.Equal(Olena, added.ActorId);
        Assert.Equal("olena.koval", added.Username);
        Assert.Equal(Now, added.ConnectedAtUtc);
        Assert.Equal("code-1", instagram.Code);
        Assert.Equal("https://flowos.example/connect/instagram/callback", instagram.RedirectUri);
        Assert.Equal("short-token", instagram.ProfileToken);
        Assert.Equal(1, repo.Saves);
    }

    [Fact]
    public async Task Complete_AgainForTheSamePerson_UpdatesTheirOneRow()
    {
        var repo = new FakeRepo();
        repo.Rows.Add(PractitionerInstagramConnection.Connect(Olena, "178", "olena.old", null, Now.AddDays(-5)));

        await Complete(new FakeInstagram { Profile = new("179", "olena.new", null) }, repo).HandleAsync(new(Olena, "c", "r"), CancellationToken.None);

        var row = Assert.Single(repo.Rows);
        Assert.Equal("olena.new", row.Username);
        Assert.Equal("179", row.InstagramUserId);
    }

    [Fact]
    public async Task Complete_AnAccountConfirmedForSomeoneElse_IsRefused_AndTheirConnectionStays()
    {
        var repo = new FakeRepo();
        var marias = PractitionerInstagramConnection.Connect(Maria, "178", "shared.studio", null, Now.AddDays(-5));
        repo.Rows.Add(marias);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Complete(new FakeInstagram { Profile = new("178", "shared.studio", null) }, repo).HandleAsync(new(Olena, "c", "r"), CancellationToken.None));

        Assert.Equal(CompletePractitionerInstagramConnectHandler.AccountTaken, ex.Message);
        Assert.Single(repo.Rows);
        Assert.True(marias.IsConnected);
        Assert.Equal(0, repo.Saves);
    }

    // The control: once Maria disconnects, the same account is free for Olena.
    [Fact]
    public async Task Complete_AnAccountItsHolderDisconnected_CanBeConfirmedByAnotherPerson()
    {
        var repo = new FakeRepo();
        var marias = PractitionerInstagramConnection.Connect(Maria, "178", "shared.studio", null, Now.AddDays(-5));
        marias.Disconnect(Now.AddDays(-1));
        repo.Rows.Add(marias);

        await Complete(new FakeInstagram { Profile = new("178", "shared.studio", null) }, repo).HandleAsync(new(Olena, "c", "r"), CancellationToken.None);

        Assert.Contains(repo.Rows, r => r.ActorId == Olena && r.IsConnected);
    }

    [Fact]
    public async Task Disconnect_AndTheQuery_FollowTheConnection()
    {
        var repo = new FakeRepo();
        repo.Rows.Add(PractitionerInstagramConnection.Connect(Olena, "178", "olena.koval", null, Now.AddDays(-5)));
        var query = new GetPractitionerInstagramHandler(repo);

        Assert.Equal(new PractitionerInstagramView("olena.koval", Now.AddDays(-5)), await query.HandleAsync(new(Olena), CancellationToken.None));
        Assert.True(await new DisconnectPractitionerInstagramHandler(repo, new FixedClock(Now)).HandleAsync(new(Olena), CancellationToken.None));
        Assert.Null(await query.HandleAsync(new(Olena), CancellationToken.None));
        Assert.False(await new DisconnectPractitionerInstagramHandler(repo, new FixedClock(Now)).HandleAsync(new(Olena), CancellationToken.None));
        Assert.Null(await query.HandleAsync(new(Maria), CancellationToken.None));
    }

    private static CompletePractitionerInstagramConnectHandler Complete(FakeInstagram instagram, FakeRepo repo) => new(instagram, repo, new FixedClock(Now));

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeInstagram : IInstagramLoginClient
    {
        public InstagramProfile Profile { get; set; } = new("1", "x", null);
        public string? Code { get; private set; }
        public string? RedirectUri { get; private set; }
        public string? ProfileToken { get; private set; }

        public Task<string> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken)
        {
            Code = code;
            RedirectUri = redirectUri;
            return Task.FromResult("short-token");
        }

        public Task<InstagramProfile> GetProfileAsync(string accessToken, CancellationToken cancellationToken)
        {
            ProfileToken = accessToken;
            return Task.FromResult(Profile);
        }
    }

    private sealed class FakeRepo : IPractitionerInstagramConnectionRepository
    {
        public List<PractitionerInstagramConnection> Rows { get; } = [];
        public int Saves { get; private set; }

        public Task<PractitionerInstagramConnection?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(Rows.FirstOrDefault(r => r.ActorId == actorId));

        public Task<PractitionerInstagramConnection?> FindConnectedByInstagramUserIdAsync(string instagramUserId, CancellationToken cancellationToken)
            => Task.FromResult(Rows.FirstOrDefault(r => r.InstagramUserId == instagramUserId && r.IsConnected));

        public Task AddAsync(PractitionerInstagramConnection connection, CancellationToken cancellationToken)
        {
            Rows.Add(connection);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            Saves++;
            return Task.CompletedTask;
        }
    }
}
