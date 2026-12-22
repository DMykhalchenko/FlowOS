// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Application;

public sealed class DevicePushTokenHandlerTests
{
    private static readonly PlatformActorId Ann = PlatformActorId.New();
    private static readonly PlatformActorId Bob = PlatformActorId.New();
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);

    private readonly IDevicePushTokenRepository _tokens = Substitute.For<IDevicePushTokenRepository>();
    private readonly Guid _session = Guid.NewGuid();

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private RegisterDevicePushTokenHandler Register() => new(_tokens, new FixedClock(Now));

    private RemoveDevicePushTokenHandler Remove() => new(_tokens);

    [Fact]
    public async Task Register_ForANewSession_AddsOneRowAndSavesIt()
    {
        _tokens.TrySaveRegistrationAsync(Arg.Any<CancellationToken>()).Returns(true);

        await Register().HandleAsync(new RegisterDevicePushTokenCommand(Ann, _session, DevicePushTokenProvider.Fcm, "t1"), CancellationToken.None);

        await _tokens.Received(1).AddAsync(
            Arg.Is<DevicePushToken>(t => t.ActorId == Ann && t.DeviceSessionId == _session && t.Token == "t1" && t.Provider == DevicePushTokenProvider.Fcm),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Register_ForASessionThatHasOne_ReplacesTheTokenInPlace()
    {
        var existing = DevicePushToken.Register(Ann, _session, DevicePushTokenProvider.Fcm, "old", Now.AddDays(-1));
        _tokens.FindBySessionAsync(_session, Arg.Any<CancellationToken>()).Returns(existing);

        await Register().HandleAsync(new RegisterDevicePushTokenCommand(Ann, _session, DevicePushTokenProvider.Apns, "new"), CancellationToken.None);

        Assert.Equal("new", existing.Token);
        Assert.Equal(DevicePushTokenProvider.Apns, existing.Provider);
        Assert.Equal(Now, existing.UpdatedAtUtc);
        await _tokens.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
        await _tokens.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Register_ForARowThatNamesAnotherPerson_RemovesItAndAddsTheCallers()
    {
        var foreign = DevicePushToken.Register(Bob, _session, DevicePushTokenProvider.Fcm, "bobs", Now);
        _tokens.FindBySessionAsync(_session, Arg.Any<CancellationToken>()).Returns(foreign);
        _tokens.TrySaveRegistrationAsync(Arg.Any<CancellationToken>()).Returns(true);

        await Register().HandleAsync(new RegisterDevicePushTokenCommand(Ann, _session, DevicePushTokenProvider.Fcm, "anns"), CancellationToken.None);

        await _tokens.Received(1).RemoveAsync(foreign, Arg.Any<CancellationToken>());
        await _tokens.Received(1).AddAsync(Arg.Is<DevicePushToken>(t => t.ActorId == Ann && t.Token == "anns"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Register_WhenTheFirstSaveLosesARace_LoadsAgainAndSavesTheSecondTimeWithoutAsking()
    {
        _tokens.TrySaveRegistrationAsync(Arg.Any<CancellationToken>()).Returns(false);

        await Register().HandleAsync(new RegisterDevicePushTokenCommand(Ann, _session, DevicePushTokenProvider.Fcm, "t"), CancellationToken.None);

        await _tokens.Received(2).FindBySessionAsync(_session, Arg.Any<CancellationToken>());
        await _tokens.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Remove_DeletesTheCallersOwnRow()
    {
        var own = DevicePushToken.Register(Ann, _session, DevicePushTokenProvider.Fcm, "t", Now);
        _tokens.FindBySessionAsync(_session, Arg.Any<CancellationToken>()).Returns(own);

        await Remove().HandleAsync(new RemoveDevicePushTokenCommand(Ann, _session), CancellationToken.None);

        await _tokens.Received(1).RemoveAsync(own, Arg.Any<CancellationToken>());
        await _tokens.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Remove_WithNoRow_IsANoOp()
    {
        await Remove().HandleAsync(new RemoveDevicePushTokenCommand(Ann, _session), CancellationToken.None);

        await _tokens.DidNotReceiveWithAnyArgs().RemoveAsync(default!, default);
        await _tokens.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task Remove_LeavesARowThatNamesAnotherPerson()
    {
        var foreign = DevicePushToken.Register(Bob, _session, DevicePushTokenProvider.Fcm, "bobs", Now);
        _tokens.FindBySessionAsync(_session, Arg.Any<CancellationToken>()).Returns(foreign);

        await Remove().HandleAsync(new RemoveDevicePushTokenCommand(Ann, _session), CancellationToken.None);

        await _tokens.DidNotReceiveWithAnyArgs().RemoveAsync(default!, default);
    }
}

public sealed class SendDevicePushHandlerTests
{
    private static readonly PlatformActorId Ann = PlatformActorId.New();
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
    private static readonly DevicePushPayload Payload = new("t", "b", "/u", "tag");

    private readonly IDevicePushTokenRepository _tokens = Substitute.For<IDevicePushTokenRepository>();
    private readonly IDevicePushGateway _gateway = Substitute.For<IDevicePushGateway>();
    private readonly IDeviceSessionLiveness _liveness = Substitute.For<IDeviceSessionLiveness>();

    private SendDevicePushHandler Handler() => new(_tokens, _gateway, _liveness);

    private DevicePushToken Token(Guid session, string value) => DevicePushToken.Register(Ann, session, DevicePushTokenProvider.Fcm, value, Now);

    private void Setup(IReadOnlyList<DevicePushToken> all, params Guid[] live)
    {
        _gateway.IsConfigured.Returns(true);
        _tokens.GetByActorAsync(Ann, Arg.Any<CancellationToken>()).Returns(all);
        _liveness.LiveAmongAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(live.ToHashSet());
    }

    [Fact]
    public async Task WithoutCredentials_SendsNothingAndKeepsEveryToken()
    {
        _gateway.IsConfigured.Returns(false);

        var result = await Handler().HandleAsync(new SendDevicePushCommand(Ann, Payload), CancellationToken.None);

        Assert.Equal(new SendDevicePushResult(0, 0, 0), result);
        await _gateway.DidNotReceiveWithAnyArgs().SendAsync(default!, default!, default);
        await _tokens.DidNotReceiveWithAnyArgs().RemoveAsync(default!, default);
    }

    [Fact]
    public async Task SendsOnlyToTheSessionsThatAreStillLive()
    {
        var live = Guid.NewGuid();
        var ended = Guid.NewGuid();
        Setup([Token(live, "live-token"), Token(ended, "ended-token")], live);
        _gateway.SendAsync(Arg.Any<DevicePushTarget>(), Payload, Arg.Any<CancellationToken>()).Returns(DevicePushOutcome.Sent);

        var result = await Handler().HandleAsync(new SendDevicePushCommand(Ann, Payload), CancellationToken.None);

        Assert.Equal(1, result.Sent);
        await _gateway.Received(1).SendAsync(Arg.Is<DevicePushTarget>(t => t.Token == "live-token"), Payload, Arg.Any<CancellationToken>());
        await _gateway.DidNotReceive().SendAsync(Arg.Is<DevicePushTarget>(t => t.Token == "ended-token"), Arg.Any<DevicePushPayload>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ADeadToken_IsRemoved_AndARetryIsKept()
    {
        var dead = Guid.NewGuid();
        var slow = Guid.NewGuid();
        var deadToken = Token(dead, "dead");
        Setup([deadToken, Token(slow, "slow")], dead, slow);
        _gateway.SendAsync(Arg.Is<DevicePushTarget>(t => t.Token == "dead"), Payload, Arg.Any<CancellationToken>()).Returns(DevicePushOutcome.TokenInvalid);
        _gateway.SendAsync(Arg.Is<DevicePushTarget>(t => t.Token == "slow"), Payload, Arg.Any<CancellationToken>()).Returns(DevicePushOutcome.Retry);

        var result = await Handler().HandleAsync(new SendDevicePushCommand(Ann, Payload), CancellationToken.None);

        Assert.Equal(new SendDevicePushResult(0, 1, 1), result);
        await _tokens.Received(1).RemoveAsync(deadToken, Arg.Any<CancellationToken>());
        await _tokens.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
