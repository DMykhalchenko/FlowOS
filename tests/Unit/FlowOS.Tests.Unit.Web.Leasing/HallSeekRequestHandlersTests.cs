// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Leasing;

// #12320 layer 2 — a teacher's own request: publish, withdraw, renew and the read. The real aggregate, a double for the store.
public sealed class HallSeekRequestHandlersTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    private readonly IHallSeekRepository _repo = Substitute.For<IHallSeekRepository>();
    private readonly TimeProvider _clock = new FixedClock(Now);
    private readonly PlatformActorId _teacher = PlatformActorId.New();

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private HallSeekRequest Open(DateTimeOffset at) =>
        HallSeekRequest.Publish(_teacher, new HallSeekWhen(HallSeekDays.Monday, HallSeekPartsOfDay.Evening, null), new HallSeekPlace("kyiv", null),
            HallSeekDuration.OneHour, HallSeekArrangement.OneOff, null, 4, [], null, at);

    private PublishHallSeekRequestCommand Publish() =>
        new(_teacher, new HallSeekWhen(HallSeekDays.Monday | HallSeekDays.Wednesday, HallSeekPartsOfDay.None, new TimeOnly(19, 0)),
            new HallSeekPlace("kyiv", "podil"), HallSeekDuration.OneAndHalfHours, HallSeekArrangement.Regular, 40_000, 12, ["shower"], "yoga");

    [Fact]
    public async Task Publish_AddsTheRequestForTheTeacher_AndCommits()
    {
        _repo.FindOpenAsync(_teacher, Arg.Any<CancellationToken>()).Returns((HallSeekRequest?)null);

        var id = await new PublishHallSeekRequestHandler(_repo, _clock).HandleAsync(Publish(), CancellationToken.None);

        await _repo.Received(1).AddAsync(Arg.Is<HallSeekRequest>(r => r.Id == id && r.TeacherActorId == _teacher && r.CitySlug == "kyiv" && r.ExpiresAtUtc == Now + HallSeekRequest.ExpiresAfter), Arg.Any<CancellationToken>());
        await _repo.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Publish_RefusesASecondOpenRequest_AndWritesNothing()
    {
        _repo.FindOpenAsync(_teacher, Arg.Any<CancellationToken>()).Returns(Open(Now.AddDays(-1)));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => new PublishHallSeekRequestHandler(_repo, _clock).HandleAsync(Publish(), CancellationToken.None));

        Assert.Equal("hall_seek.already_open", error.Message);
        await _repo.DidNotReceive().AddAsync(Arg.Any<HallSeekRequest>(), Arg.Any<CancellationToken>());
        await _repo.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Withdraw_ClosesTheOpenRequest()
    {
        var request = Open(Now.AddDays(-1));
        _repo.FindOpenAsync(_teacher, Arg.Any<CancellationToken>()).Returns(request);
        _repo.TrySaveConcurrentlyAsync(request, Arg.Any<CancellationToken>()).Returns(true);

        await new WithdrawHallSeekRequestHandler(_repo, _clock).HandleAsync(new WithdrawHallSeekRequestCommand(_teacher), CancellationToken.None);

        Assert.Equal(HallSeekStatus.Withdrawn, request.Status);
    }

    [Fact]
    public async Task Withdraw_WithNoOpenRequest_IsRefused()
    {
        _repo.FindOpenAsync(_teacher, Arg.Any<CancellationToken>()).Returns((HallSeekRequest?)null);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => new WithdrawHallSeekRequestHandler(_repo, _clock).HandleAsync(new WithdrawHallSeekRequestCommand(_teacher), CancellationToken.None));

        Assert.Equal("hall_seek.not_open", error.Message);
    }

    [Fact]
    public async Task Withdraw_ThatLostItsRace_IsRefused()
    {
        var request = Open(Now.AddDays(-1));
        _repo.FindOpenAsync(_teacher, Arg.Any<CancellationToken>()).Returns(request);
        _repo.TrySaveConcurrentlyAsync(request, Arg.Any<CancellationToken>()).Returns(false);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => new WithdrawHallSeekRequestHandler(_repo, _clock).HandleAsync(new WithdrawHallSeekRequestCommand(_teacher), CancellationToken.None));

        Assert.Equal("hall_seek.not_open", error.Message);
    }

    [Fact]
    public async Task Renew_MovesTheExpiryToThirtyDaysFromNow()
    {
        var request = Open(Now.AddDays(-20));
        _repo.FindOpenAsync(_teacher, Arg.Any<CancellationToken>()).Returns(request);
        _repo.TrySaveConcurrentlyAsync(request, Arg.Any<CancellationToken>()).Returns(true);

        await new RenewHallSeekRequestHandler(_repo, _clock).HandleAsync(new RenewHallSeekRequestCommand(_teacher), CancellationToken.None);

        Assert.Equal(Now + HallSeekRequest.ExpiresAfter, request.ExpiresAtUtc);
    }

    [Fact]
    public async Task Renew_WithNoOpenRequest_IsRefused()
    {
        _repo.FindOpenAsync(_teacher, Arg.Any<CancellationToken>()).Returns((HallSeekRequest?)null);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => new RenewHallSeekRequestHandler(_repo, _clock).HandleAsync(new RenewHallSeekRequestCommand(_teacher), CancellationToken.None));

        Assert.Equal("hall_seek.not_open", error.Message);
    }

    [Fact]
    public async Task Get_ReturnsTheLiveRequest()
    {
        var request = Open(Now.AddDays(-1));
        _repo.FindOpenAsync(_teacher, Arg.Any<CancellationToken>()).Returns(request);

        var dto = await new GetOwnHallSeekRequestHandler(_repo, _clock).HandleAsync(new GetOwnHallSeekRequestQuery(_teacher), CancellationToken.None);

        Assert.NotNull(dto);
        Assert.Equal("kyiv", dto.Place.CitySlug);
        Assert.Equal(request.ExpiresAtUtc, dto.ExpiresAtUtc);
    }

    [Fact]
    public async Task Get_DoesNotShowARequestPastItsExpiry_ThatTheSweepHasNotReached()
    {
        _repo.FindOpenAsync(_teacher, Arg.Any<CancellationToken>()).Returns(Open(Now.AddDays(-31)));

        var dto = await new GetOwnHallSeekRequestHandler(_repo, _clock).HandleAsync(new GetOwnHallSeekRequestQuery(_teacher), CancellationToken.None);

        Assert.Null(dto);
    }
}
