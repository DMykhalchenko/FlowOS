// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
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
