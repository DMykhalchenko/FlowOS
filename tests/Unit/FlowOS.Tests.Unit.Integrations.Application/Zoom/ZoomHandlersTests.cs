// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Application.Zoom;
using FlowOS.Modules.Integrations.Domain.Zoom;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Application.Zoom;

public sealed class ZoomHandlersTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeZoomApiClient _api = new();
    private readonly FakeZoomConnectionRepository _connections = new();
    private readonly FakeZoomMeetingRequestRepository _requests = new();
    private readonly FakePersonEncryption _encryption = new();
    private readonly PlatformActorId _actor = PlatformActorId.New();

    private ConnectZoomHandler ConnectHandler() => new(_api, _connections, _encryption);

    private CreateZoomMeetingHandler CreateHandler() => new(_api, _connections, _requests, new ZoomAccessTokenProvider(_api, _connections, _encryption));

    private DeleteZoomMeetingHandler DeleteHandler() => new(_api, _connections, _requests, new ZoomAccessTokenProvider(_api, _connections, _encryption));

    private async Task ConnectAsync(int plan = 2)
    {
        _api.Account = new ZoomAccount("zoom-user-1", plan);
        await ConnectHandler().HandleAsync(new ConnectZoomCommand(_actor, "code1", "https://app.example/cb", Now), CancellationToken.None);
    }

    private CreateZoomMeetingCommand Create(Guid slot, DateTimeOffset? at = null)
        => new(_actor, slot, "Morning йога", Now.AddDays(1), 60, "Class text", at ?? Now);

    private static ZoomApiException Failure(ZoomApiFailure kind, string code = "x") => new(kind, code);

    // — connection —

    [Fact]
    public async Task Connect_StoresEncryptedTokensAndTheLicensedPlan_ForAPersonWithNoTenant()
    {
        await ConnectAsync(plan: 2);

        var connection = Assert.Single(_connections.Store);
        Assert.Equal(_actor, connection.ActorId);
        Assert.Equal(ZoomPlan.Licensed, connection.Plan);
        Assert.StartsWith("enc[", connection.AccessTokenRef, StringComparison.Ordinal);
        Assert.DoesNotContain("access-code1", connection.AccessTokenRef![..8], StringComparison.Ordinal);
        Assert.Equal(Now.AddHours(1), connection.AccessTokenExpiresAt);
    }

    [Theory]
    [InlineData(1, ZoomPlan.Basic)]
    [InlineData(2, ZoomPlan.Licensed)]
    [InlineData(4, ZoomPlan.Basic)]
    [InlineData(99, ZoomPlan.Basic)]
    public async Task Connect_ReadsBasicAndLicensedFromZoomsUserType(int zoomType, ZoomPlan expected)
    {
        await ConnectAsync(zoomType);

        Assert.Equal(expected, Assert.Single(_connections.Store).Plan);
    }

    [Fact]
    public async Task Connect_ARefusedCode_IsTheAuthorizationRefusedError_AndStoresNothing()
    {
        var failing = new ThrowingExchange(Failure(ZoomApiFailure.Unauthorized, "invalid_grant"));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ConnectZoomHandler(failing, _connections, _encryption).HandleAsync(new ConnectZoomCommand(_actor, "bad", "https://app.example/cb", Now), CancellationToken.None));

        Assert.Equal(ZoomErrors.AuthorizationRefused, ex.Message);
        Assert.Empty(_connections.Store);
    }

    [Fact]
    public async Task Connect_AgainAfterDisconnect_ReusesTheOneRow()
    {
        await ConnectAsync();
        await new DisconnectZoomHandler(_connections).HandleAsync(new DisconnectZoomCommand(_actor, Now), CancellationToken.None);

        await ConnectAsync(plan: 1);

        var connection = Assert.Single(_connections.Store);
        Assert.True(connection.IsConnected);
        Assert.Equal(ZoomPlan.Basic, connection.Plan);
    }

    [Fact]
    public async Task Disconnect_DeletesTheTokens_AndIsIdempotent_AndFineWithNoConnection()
    {
        var handler = new DisconnectZoomHandler(_connections);
        await handler.HandleAsync(new DisconnectZoomCommand(_actor, Now), CancellationToken.None);

        await ConnectAsync();
        await handler.HandleAsync(new DisconnectZoomCommand(_actor, Now), CancellationToken.None);
        await handler.HandleAsync(new DisconnectZoomCommand(_actor, Now), CancellationToken.None);

        var connection = Assert.Single(_connections.Store);
        Assert.Null(connection.AccessTokenRef);
        Assert.Null(connection.RefreshTokenRef);
        var view = await new GetZoomConnectionHandler(_connections).HandleAsync(new GetZoomConnectionQuery(_actor), CancellationToken.None);
        Assert.Equal(ZoomConnectionStatus.Disconnected, view.Status);
        Assert.Null(view.Plan);
    }

    [Fact]
    public async Task GetConnection_ForAPersonWhoNeverConnected_IsDisconnected()
    {
        var view = await new GetZoomConnectionHandler(_connections).HandleAsync(new GetZoomConnectionQuery(PlatformActorId.New()), CancellationToken.None);

        Assert.Equal(ZoomConnectionStatus.Disconnected, view.Status);
    }

    // — the room —

    [Fact]
    public async Task Create_WithoutAConnection_IsNotConnected_AndLeavesNoRequestBehind()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateHandler().HandleAsync(Create(Guid.NewGuid()), CancellationToken.None));

        Assert.Equal(ZoomErrors.NotConnected, ex.Message);
        Assert.Empty(_requests.Store);
        Assert.Equal(0, _api.CreateCalls);
    }

    [Fact]
    public async Task Create_WritesTheRequestBeforeCallingZoom_AndPutsTheTokenFirstInTheAgenda()
    {
        await ConnectAsync();
        var slot = Guid.NewGuid();
        ZoomMeetingRequestStatus? statusSeenByZoom = null;
        _api.OnCreate = spec =>
        {
            statusSeenByZoom = _requests.Store.Single().Status;
            Assert.StartsWith(_requests.Store.Single().AgendaToken, spec.Agenda, StringComparison.Ordinal);
        };

        var result = await CreateHandler().HandleAsync(Create(slot), CancellationToken.None);

        Assert.Equal(ZoomMeetingRequestStatus.Requested, statusSeenByZoom);
        Assert.Equal("https://example.com/j/1001", result.JoinUrl);
        var request = Assert.Single(_requests.Store);
        Assert.Equal(ZoomMeetingRequestStatus.Created, request.Status);
        Assert.Contains("Class text", _api.Specs.Single().Agenda, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Create_TwiceWithTheSamePendingSlot_MakesOneMeeting_AndReturnsTheSameLink()
    {
        await ConnectAsync();
        var slot = Guid.NewGuid();

        var first = await CreateHandler().HandleAsync(Create(slot), CancellationToken.None);
        var second = await CreateHandler().HandleAsync(Create(slot), CancellationToken.None);

        Assert.Equal(1, _api.CreateCalls);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Create_TwoDifferentSlots_MakeTwoMeetings()
    {
        await ConnectAsync();

        await CreateHandler().HandleAsync(Create(Guid.NewGuid()), CancellationToken.None);
        await CreateHandler().HandleAsync(Create(Guid.NewGuid()), CancellationToken.None);

        Assert.Equal(2, _api.CreateCalls);
    }

    [Fact]
    public async Task Create_UnknownOutcome_ThenRetry_AdoptsTheMeetingZoomDidMake_WithoutASecondOne()
    {
        await ConnectAsync();
        var slot = Guid.NewGuid();
        _api.CreateScript.Enqueue(Failure(ZoomApiFailure.Unknown, "timeout"));

        var first = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateHandler().HandleAsync(Create(slot), CancellationToken.None));
        Assert.Equal(ZoomErrors.OutcomeUnknown, first.Message);
        var request = Assert.Single(_requests.Store);
        Assert.Equal(ZoomMeetingRequestStatus.Unknown, request.Status);

        // Zoom did make it, and lists it with the token at the start of the agenda (cut to 250 characters).
        _api.Upcoming.Add(new ZoomListedMeeting(7777, "https://example.com/j/7777", request.AgendaToken + "\nClass text"));
        var retry = await CreateHandler().HandleAsync(Create(slot, Now.AddSeconds(5)), CancellationToken.None);

        Assert.Equal(7777, retry.MeetingId);
        Assert.Equal(1, _api.CreateCalls);
        Assert.Equal(ZoomMeetingRequestStatus.Created, request.Status);
    }

    [Fact]
    public async Task Create_UnknownOutcome_ThenRetry_CreatesAgain_WhenZoomHoldsNothingWithTheToken()
    {
        await ConnectAsync();
        var slot = Guid.NewGuid();
        _api.CreateScript.Enqueue(Failure(ZoomApiFailure.Unknown, "http_502"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => CreateHandler().HandleAsync(Create(slot), CancellationToken.None));
        _api.Upcoming.Add(new ZoomListedMeeting(5, "https://example.com/j/5", "FlowOS other-token"));

        var retry = await CreateHandler().HandleAsync(Create(slot, Now.AddSeconds(5)), CancellationToken.None);

        Assert.Equal(2, _api.CreateCalls);
        Assert.Equal(1, _api.ListCalls);
        Assert.Equal(1002, retry.MeetingId);
    }

    [Fact]
    public async Task Create_UnknownOutcome_ThenRetry_WhenZoomCannotBeListed_DoesNotCreateASecondMeeting()
    {
        await ConnectAsync();
        var slot = Guid.NewGuid();
        _api.CreateScript.Enqueue(Failure(ZoomApiFailure.Unknown, "timeout"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => CreateHandler().HandleAsync(Create(slot), CancellationToken.None));
        _api.ListFailure = Failure(ZoomApiFailure.Unknown, "timeout");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateHandler().HandleAsync(Create(slot, Now.AddSeconds(5)), CancellationToken.None));

        Assert.Equal(ZoomErrors.OutcomeUnknown, ex.Message);
        Assert.Equal(1, _api.CreateCalls);
    }

    [Fact]
    public async Task Create_ARequestStuckInRequested_IsRecoveredLikeAnUnknownOne_OnceItIsOldEnough()
    {
        await ConnectAsync();
        var slot = Guid.NewGuid();
        var stuck = ZoomMeetingRequest.Begin(_actor, slot, Now);
        _requests.Store.Add(stuck);
        _api.Upcoming.Add(new ZoomListedMeeting(42, "https://example.com/j/42", stuck.AgendaToken));

        var result = await CreateHandler().HandleAsync(Create(slot, Now.AddMinutes(5)), CancellationToken.None);

        Assert.Equal(42, result.MeetingId);
        Assert.Equal(0, _api.CreateCalls);
    }

    [Fact]
    public async Task Create_ARequestStillInFlight_IsNotRacedByASecondCaller()
    {
        await ConnectAsync();
        var slot = Guid.NewGuid();
        _requests.Store.Add(ZoomMeetingRequest.Begin(_actor, slot, Now));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateHandler().HandleAsync(Create(slot, Now.AddSeconds(10)), CancellationToken.None));

        Assert.Equal(ZoomErrors.RequestInProgress, ex.Message);
        Assert.Equal(0, _api.CreateCalls);
        Assert.Equal(0, _api.ListCalls);
    }

    [Fact]
    public async Task Create_ZoomRefuses_FailsWithOneKey_AndALaterRetryTriesAgain()
    {
        await ConnectAsync();
        var slot = Guid.NewGuid();
        _api.CreateScript.Enqueue(Failure(ZoomApiFailure.Refused, "http_400"));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateHandler().HandleAsync(Create(slot), CancellationToken.None));
        Assert.Equal(ZoomErrors.MeetingRefused, ex.Message);
        Assert.Equal(ZoomMeetingRequestStatus.Failed, _requests.Store.Single().Status);
        Assert.Equal("http_400", _requests.Store.Single().FailureCode);

        var retry = await CreateHandler().HandleAsync(Create(slot, Now.AddMinutes(1)), CancellationToken.None);

        Assert.Equal(2, _api.CreateCalls);
        Assert.Equal(0, _api.ListCalls);
        Assert.Equal(ZoomMeetingRequestStatus.Created, _requests.Store.Single().Status);
        Assert.Equal(1002, retry.MeetingId);
    }

    [Fact]
    public async Task Create_RateLimited_IsItsOwnError()
    {
        await ConnectAsync();
        _api.CreateScript.Enqueue(Failure(ZoomApiFailure.RateLimited, "http_429"));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateHandler().HandleAsync(Create(Guid.NewGuid()), CancellationToken.None));

        Assert.Equal(ZoomErrors.RateLimited, ex.Message);
    }

    [Fact]
    public async Task Create_ZoomRefusesTheToken_RevokesTheConnection_AndTheNextCreateSaysSo()
    {
        await ConnectAsync();
        _api.CreateScript.Enqueue(Failure(ZoomApiFailure.Unauthorized, "http_401"));

        var first = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateHandler().HandleAsync(Create(Guid.NewGuid()), CancellationToken.None));
        var second = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateHandler().HandleAsync(Create(Guid.NewGuid()), CancellationToken.None));

        Assert.Equal(ZoomErrors.ConnectionRevoked, first.Message);
        Assert.Equal(ZoomErrors.ConnectionRevoked, second.Message);
        var connection = Assert.Single(_connections.Store);
        Assert.Equal(ZoomConnectionStatus.Revoked, connection.Status);
        Assert.Null(connection.RefreshTokenRef);
        Assert.Equal(1, _api.CreateCalls);
    }

    // — refresh —

    [Fact]
    public async Task Create_WithAnExpiredAccessToken_RefreshesAndStoresTheRotatedPair()
    {
        await ConnectAsync();
        var before = _connections.Store.Single().RefreshTokenRef;

        await CreateHandler().HandleAsync(Create(Guid.NewGuid(), Now.AddHours(2)), CancellationToken.None);

        Assert.Equal(1, _api.RefreshCalls);
        var connection = _connections.Store.Single();
        Assert.NotEqual(before, connection.RefreshTokenRef);
        Assert.Equal(Now.AddHours(2).AddSeconds(3600), connection.AccessTokenExpiresAt);
    }

    [Fact]
    public async Task Create_WithAFreshAccessToken_DoesNotRefresh()
    {
        await ConnectAsync();

        await CreateHandler().HandleAsync(Create(Guid.NewGuid(), Now.AddMinutes(10)), CancellationToken.None);

        Assert.Equal(0, _api.RefreshCalls);
    }

    [Fact]
    public async Task Create_WhenTheRefreshIsRefused_RevokesTheConnection_AndCreatesNothing()
    {
        await ConnectAsync();
        _api.RefreshFailure = Failure(ZoomApiFailure.Unauthorized, "invalid_grant");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateHandler().HandleAsync(Create(Guid.NewGuid(), Now.AddHours(2)), CancellationToken.None));

        Assert.Equal(ZoomErrors.ConnectionRevoked, ex.Message);
        Assert.Equal(ZoomConnectionStatus.Revoked, _connections.Store.Single().Status);
        Assert.Equal(0, _api.CreateCalls);
    }

    [Fact]
    public async Task Create_WithATokenThatCannotBeRead_IsARevocation_LeavesNoRequestBehind_AndNeverCallsZoom()
    {
        await ConnectAsync();
        _encryption.Unreadable = true;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateHandler().HandleAsync(Create(Guid.NewGuid(), Now.AddMinutes(10)), CancellationToken.None));

        Assert.Equal(ZoomErrors.ConnectionRevoked, ex.Message);
        Assert.Empty(_requests.Store);
        Assert.Equal(0, _api.CreateCalls);
        var connection = Assert.Single(_connections.Store);
        Assert.Equal(ZoomConnectionStatus.Revoked, connection.Status);
        Assert.Null(connection.RefreshTokenRef);
    }

    [Fact]
    public async Task Create_WhenTheRefreshIsRefused_LeavesNoRequestRowBehind()
    {
        await ConnectAsync();
        _api.RefreshFailure = Failure(ZoomApiFailure.Unauthorized, "invalid_grant");

        await Assert.ThrowsAsync<InvalidOperationException>(() => CreateHandler().HandleAsync(Create(Guid.NewGuid(), Now.AddHours(2)), CancellationToken.None));

        Assert.Empty(_requests.Store);
    }

    // — delete —

    [Fact]
    public async Task Delete_RemovesTheMeeting_ThenIsIdempotent()
    {
        await ConnectAsync();
        var slot = Guid.NewGuid();
        var created = await CreateHandler().HandleAsync(Create(slot), CancellationToken.None);

        await DeleteHandler().HandleAsync(new DeleteZoomMeetingCommand(_actor, slot, Now), CancellationToken.None);
        await DeleteHandler().HandleAsync(new DeleteZoomMeetingCommand(_actor, slot, Now), CancellationToken.None);

        Assert.Equal([created.MeetingId], _api.Deleted);
        Assert.Equal(1, _api.DeleteCalls);
        Assert.Equal(ZoomMeetingRequestStatus.Deleted, _requests.Store.Single().Status);
    }

    [Fact]
    public async Task Delete_WithNoRequest_OrOneThatMadeNothing_DoesNotCallZoom()
    {
        await ConnectAsync();
        await DeleteHandler().HandleAsync(new DeleteZoomMeetingCommand(_actor, Guid.NewGuid(), Now), CancellationToken.None);
        var slot = Guid.NewGuid();
        _api.CreateScript.Enqueue(Failure(ZoomApiFailure.Refused, "http_400"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => CreateHandler().HandleAsync(Create(slot), CancellationToken.None));

        await DeleteHandler().HandleAsync(new DeleteZoomMeetingCommand(_actor, slot, Now), CancellationToken.None);

        Assert.Equal(0, _api.DeleteCalls);
    }

    [Fact]
    public async Task Delete_WhenZoomFails_KeepsTheRowCreated_SoALaterDeleteCanTryAgain()
    {
        await ConnectAsync();
        var slot = Guid.NewGuid();
        await CreateHandler().HandleAsync(Create(slot), CancellationToken.None);
        _api.DeleteFailure = Failure(ZoomApiFailure.Unknown, "timeout");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => DeleteHandler().HandleAsync(new DeleteZoomMeetingCommand(_actor, slot, Now), CancellationToken.None));

        Assert.Equal(ZoomErrors.MeetingRefused, ex.Message);
        Assert.Equal(ZoomMeetingRequestStatus.Created, _requests.Store.Single().Status);
    }

    // — one person never reads another's —

    [Fact]
    public async Task Create_ForAnotherPersonsSlot_IsAnotherRequest()
    {
        await ConnectAsync();
        var slot = Guid.NewGuid();
        await CreateHandler().HandleAsync(Create(slot), CancellationToken.None);

        var other = PlatformActorId.New();
        Assert.Null(await _requests.FindAsync(other, slot, CancellationToken.None));
    }

    [Fact]
    public async Task Erase_DeletesTheConnectionAndEveryRequestOfThatPerson_AndNobodyElses_AndIsIdempotent()
    {
        await ConnectAsync();
        await CreateHandler().HandleAsync(Create(Guid.NewGuid()), CancellationToken.None);
        var other = PlatformActorId.New();
        _connections.Store.Add(ZoomConnection.Create(other, Now));
        _requests.Store.Add(ZoomMeetingRequest.Begin(other, Guid.NewGuid(), Now));
        var handler = new EraseZoomDataHandler(_connections, _requests, new FakeZoomParticipantEventRepository());

        await handler.HandleAsync(new EraseZoomDataCommand(_actor), CancellationToken.None);
        await handler.HandleAsync(new EraseZoomDataCommand(_actor), CancellationToken.None);

        Assert.DoesNotContain(_connections.Store, c => c.ActorId == _actor);
        Assert.DoesNotContain(_requests.Store, r => r.ActorId == _actor);
        Assert.Single(_connections.Store);
        Assert.Single(_requests.Store);
    }

    private sealed class ThrowingExchange : IZoomApiClient
    {
        private readonly ZoomApiException _failure;

        public ThrowingExchange(ZoomApiException failure) => _failure = failure;

        public Task<ZoomTokens> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken) => Task.FromException<ZoomTokens>(_failure);

        public Task<ZoomTokens> RefreshAsync(string refreshToken, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ZoomAccount> GetAccountAsync(string accessToken, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ZoomMeeting> CreateMeetingAsync(string accessToken, ZoomMeetingSpec spec, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task DeleteMeetingAsync(string accessToken, long meetingId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<ZoomListedMeeting>> ListUpcomingMeetingsAsync(string accessToken, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
