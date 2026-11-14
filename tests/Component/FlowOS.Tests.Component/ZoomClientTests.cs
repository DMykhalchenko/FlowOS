// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Application.Security;
using FlowOS.Modules.Integrations.Application.Zoom;
using FlowOS.Modules.Integrations.Domain.Zoom;
using FlowOS.Web.Integrations;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// Zoom Z1 (#10373, DEC-410) — what the settings sheet and the wizard read and do about a person's Zoom, through the REAL handlers with an in-memory store and a scripted Zoom: the four states
// of the connection, the choice the wizard is offered, the failure a refusal is reported as, the idempotency key surviving a retry, and the removal of a meeting whose class was not created.
public sealed class ZoomClientTests
{
    private static readonly PlatformActorId Owner = new(Guid.NewGuid());
    private static readonly DateTimeOffset Start = new(2026, 11, 20, 18, 0, 0, TimeSpan.Zero);

    private sealed class Store
    {
        public List<ZoomConnection> Connections { get; } = [];
        public List<ZoomMeetingRequest> Requests { get; } = [];
    }

    private sealed class ConnectionRepo(Store store) : IZoomConnectionRepository
    {
        public Task<ZoomConnection?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken) => Task.FromResult(store.Connections.FirstOrDefault(c => c.ActorId == actorId));

        public Task RemoveByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        {
            store.Connections.RemoveAll(c => c.ActorId == actorId);
            return Task.CompletedTask;
        }

        public Task AddAsync(ZoomConnection connection, CancellationToken cancellationToken)
        {
            store.Connections.Add(connection);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class RequestRepo(Store store) : IZoomMeetingRequestRepository
    {
        public Task<ZoomMeetingRequest?> FindAsync(PlatformActorId actorId, Guid pendingSlotId, CancellationToken cancellationToken)
            => Task.FromResult(store.Requests.FirstOrDefault(r => r.ActorId == actorId && r.PendingSlotId == pendingSlotId));

        public Task<ZoomMeetingRequest?> FindByMeetingIdAsync(long meetingId, CancellationToken cancellationToken)
            => Task.FromResult(store.Requests.FirstOrDefault(r => r.MeetingId == meetingId));

        public Task RemoveAllByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        {
            store.Requests.RemoveAll(r => r.ActorId == actorId);
            return Task.CompletedTask;
        }

        public Task AddAsync(ZoomMeetingRequest request, CancellationToken cancellationToken)
        {
            store.Requests.Add(request);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private static (ZoomClient Client, Store Store, IZoomApiClient Api) Build(bool flagOn = true, ZoomPlan? connectedAs = null, bool revoked = false)
    {
        var store = new Store();
        var now = TimeProvider.System.GetUtcNow();
        if (connectedAs is { } plan || revoked)
        {
            var connection = ZoomConnection.Create(Owner, now);
            connection.Connect("zoom-user", connectedAs ?? ZoomPlan.Licensed, "enc-a", "enc-r", now.AddHours(1), now);
            if (revoked)
                connection.Revoke(now);
            store.Connections.Add(connection);
        }

        var api = Substitute.For<IZoomApiClient>();
        api.CreateMeetingAsync(Arg.Any<string>(), Arg.Any<ZoomMeetingSpec>(), Arg.Any<CancellationToken>()).Returns(new ZoomMeeting(8123456789L, "https://example.com/j/8123456789"));

        var encryption = Substitute.For<IPersonCredentialEncryptionService>();
        encryption.Decrypt(Arg.Any<string>(), Arg.Any<PlatformActorId>()).Returns("token");
        encryption.Encrypt(Arg.Any<string>(), Arg.Any<PlatformActorId>()).Returns("enc");

        var services = new ServiceCollection();
        services.AddSingleton(store);
        services.AddSingleton(api);
        services.AddSingleton(encryption);
        services.AddScoped<IZoomConnectionRepository, ConnectionRepo>();
        services.AddScoped<IZoomMeetingRequestRepository, RequestRepo>();
        services.AddScoped<ZoomAccessTokenProvider>();
        services.AddScoped<GetZoomConnectionHandler>();
        services.AddScoped<CreateZoomMeetingHandler>();
        services.AddScoped<DeleteZoomMeetingHandler>();
        services.AddScoped<DisconnectZoomHandler>();
        IReleaseFlagGate gate = flagOn ? new OnlyReleaseFlagGate(ReleaseFlags.IntegrationsZoom) : new OnlyReleaseFlagGate();
        var provider = services.BuildServiceProvider();
        return (new ZoomClient(provider.GetRequiredService<IServiceScopeFactory>(), gate, TimeProvider.System), store, api);
    }

    private static Task<ZoomRoomResult> MakeAsync(ZoomClient client, Guid key)
        => client.CreateAsync(Owner, key, "Ранкова йога", Start, Start.AddMinutes(75), "Для всіх рівнів", CancellationToken.None);

    [Fact]
    public async Task WithTheFlagOff_TheChoiceIsHidden_AndNothingIsMade()
    {
        var (client, store, api) = Build(flagOn: false, connectedAs: ZoomPlan.Licensed);

        Assert.False(client.IsEnabled);
        Assert.Equal(ZoomChoice.Hidden, await client.GetChoiceAsync(Owner, CancellationToken.None));
        var made = await MakeAsync(client, Guid.NewGuid());

        Assert.Equal(ZoomFailure.NotConnected, made.Failure);
        Assert.Empty(store.Requests);
        await api.DidNotReceiveWithAnyArgs().CreateMeetingAsync(default!, default!, default);
    }

    [Theory]
    [InlineData(null, false, ZoomChoice.Unavailable)]
    [InlineData(ZoomPlan.Licensed, false, ZoomChoice.AvailableLicensed)]
    [InlineData(ZoomPlan.Basic, false, ZoomChoice.AvailableBasic)]
    [InlineData(null, true, ZoomChoice.Revoked)]
    public async Task TheChoiceFollowsTheConnection_AndItsPlan(ZoomPlan? plan, bool revoked, ZoomChoice expected)
    {
        var (client, _, _) = Build(connectedAs: plan, revoked: revoked);

        Assert.Equal(expected, await client.GetChoiceAsync(Owner, CancellationToken.None));
    }

    [Fact]
    public async Task TheConnectionState_NeverCarriesAToken_AndShowsThePlan()
    {
        var (client, _, _) = Build(connectedAs: ZoomPlan.Basic);

        var state = await client.GetConnectionAsync(Owner, CancellationToken.None);

        Assert.Equal(new ZoomConnectionState(ZoomConnectionStatus.Connected, ZoomPlan.Basic), state);
    }

    [Fact]
    public async Task Create_MakesTheMeetingOnce_ForTheSameKey_AndReturnsItsJoinLink()
    {
        var (client, store, api) = Build(connectedAs: ZoomPlan.Licensed);
        var key = Guid.NewGuid();

        var first = await MakeAsync(client, key);
        var again = await MakeAsync(client, key);

        Assert.Equal("https://example.com/j/8123456789", first.JoinUrl);
        Assert.Equal(first, again);
        await api.Received(1).CreateMeetingAsync(Arg.Any<string>(), Arg.Is<ZoomMeetingSpec>(s => s.DurationMinutes == 75 && s.Topic == "Ранкова йога"), Arg.Any<CancellationToken>());
        Assert.Single(store.Requests);
    }

    [Theory]
    [InlineData(ZoomApiFailure.Refused, ZoomFailure.Failed)]
    [InlineData(ZoomApiFailure.Unknown, ZoomFailure.Failed)]
    [InlineData(ZoomApiFailure.RateLimited, ZoomFailure.LimitReached)]
    [InlineData(ZoomApiFailure.Unauthorized, ZoomFailure.Revoked)]
    public async Task Create_ReportsEveryRefusalAsOneOfTheFourWordings(ZoomApiFailure zoomSays, ZoomFailure expected)
    {
        var (client, _, api) = Build(connectedAs: ZoomPlan.Licensed);
        api.CreateMeetingAsync(Arg.Any<string>(), Arg.Any<ZoomMeetingSpec>(), Arg.Any<CancellationToken>()).Returns<ZoomMeeting>(_ => throw new ZoomApiException(zoomSays, "x"));

        var made = await MakeAsync(client, Guid.NewGuid());

        Assert.Null(made.JoinUrl);
        Assert.Equal(expected, made.Failure);
    }

    [Fact]
    public async Task Create_WithNoConnection_IsNotConnected_AndTouchesNothing()
    {
        var (client, store, api) = Build();

        var made = await MakeAsync(client, Guid.NewGuid());

        Assert.Equal(ZoomFailure.NotConnected, made.Failure);
        Assert.Empty(store.Requests);
        await api.DidNotReceiveWithAnyArgs().CreateMeetingAsync(default!, default!, default);
    }

    [Fact]
    public async Task Create_RetryAfterARefusal_UsesTheSameKey_AndSucceeds()
    {
        var (client, store, api) = Build(connectedAs: ZoomPlan.Licensed);
        var key = Guid.NewGuid();
        api.CreateMeetingAsync(Arg.Any<string>(), Arg.Any<ZoomMeetingSpec>(), Arg.Any<CancellationToken>())
            .Returns<ZoomMeeting>(_ => throw new ZoomApiException(ZoomApiFailure.Refused, "http_400"), _ => new ZoomMeeting(5, "https://example.com/j/5"));

        var refused = await MakeAsync(client, key);
        var retried = await MakeAsync(client, key);

        Assert.Equal(ZoomFailure.Failed, refused.Failure);
        Assert.Equal("https://example.com/j/5", retried.JoinUrl);
        Assert.Single(store.Requests);
    }

    [Fact]
    public async Task Discard_RemovesTheMeetingOfAClassThatWasNotCreated()
    {
        var (client, store, api) = Build(connectedAs: ZoomPlan.Licensed);
        var key = Guid.NewGuid();
        await MakeAsync(client, key);

        await client.DiscardAsync(Owner, key, CancellationToken.None);

        await api.Received(1).DeleteMeetingAsync(Arg.Any<string>(), 8123456789L, Arg.Any<CancellationToken>());
        Assert.Equal(ZoomMeetingRequestStatus.Deleted, store.Requests.Single().Status);
    }

    [Fact]
    public async Task Disconnect_DeletesTheTokens_AndTheChoiceBecomesUnavailable()
    {
        var (client, store, _) = Build(connectedAs: ZoomPlan.Licensed);

        await client.DisconnectAsync(Owner, CancellationToken.None);

        Assert.Null(store.Connections.Single().RefreshTokenRef);
        Assert.Equal(ZoomChoice.Unavailable, await client.GetChoiceAsync(Owner, CancellationToken.None));
    }
}
