// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Leasing;

// #12320 layer 9 / D52-X63u — what the notice decides itself: open request, no retroactive notice, told once, no live offer. Real aggregates, doubles for the stores.
public sealed class TellHallSeekHallAvailableHandlerTests
{
    private static readonly DateTimeOffset Published = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Later = Published.AddDays(2);

    private readonly IHallSeekRepository _requests = Substitute.For<IHallSeekRepository>();
    private readonly IHallSeekOfferRepository _offers = Substitute.For<IHallSeekOfferRepository>();
    private readonly IHallSeekNoticeRepository _notices = Substitute.For<IHallSeekNoticeRepository>();
    private readonly Guid _hall = Guid.NewGuid();
    private readonly HallSeekRequest _request = HallSeekRequest.Publish(
        PlatformActorId.New(), new HallSeekWhen(HallSeekDays.Tuesday, HallSeekPartsOfDay.Evening, null), new HallSeekPlace("kyiv", null),
        HallSeekDuration.OneAndHalfHours, HallSeekArrangement.Regular, null, 8, [], null, Published);

    public TellHallSeekHallAvailableHandlerTests()
    {
        _requests.FindByIdAsync(_request.Id, Arg.Any<CancellationToken>()).Returns(_request);
        _offers.ListLiveForRequestAsync(_request.Id, Arg.Any<CancellationToken>()).Returns([]);
        _notices.ListNoticedAsync(Arg.Any<IReadOnlyCollection<HallSeekRequestId>>(), Arg.Any<CancellationToken>()).Returns(new HashSet<Guid>());
        _notices.TrySaveAsync(Arg.Any<CancellationToken>()).Returns(true);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private Task<bool> Tell(DateTimeOffset eventAt, DateTimeOffset? now = null, HallSeekNoticeTrigger trigger = HallSeekNoticeTrigger.HallOpened) =>
        new TellHallSeekHallAvailableHandler(_requests, _offers, _notices, new FixedClock(now ?? Later))
            .HandleAsync(new TellHallSeekHallAvailableCommand(_request.Id, _hall, trigger, eventAt), CancellationToken.None);

    [Fact]
    public async Task AnOpenRequest_AHallOpenedAfterIt_IsTold_WithTheHallAndTheTrigger()
    {
        Assert.True(await Tell(Published.AddHours(1), trigger: HallSeekNoticeTrigger.WindowFreed));

        await _notices.Received(1).AddAsync(
            Arg.Is<HallSeekNotice>(n => n.RequestId == _request.Id && n.HallId == _hall && n.Trigger == HallSeekNoticeTrigger.WindowFreed), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AHallOpenedBeforeTheRequestWasSent_IsNotTold()
    {
        Assert.False(await Tell(Published.AddMinutes(-1)));

        await _notices.DidNotReceive().AddAsync(Arg.Any<HallSeekNotice>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ARequestAlreadyTold_IsNotToldAgain()
    {
        _notices.ListNoticedAsync(Arg.Any<IReadOnlyCollection<HallSeekRequestId>>(), Arg.Any<CancellationToken>()).Returns(new HashSet<Guid> { _request.Id.Value });

        Assert.False(await Tell(Published.AddHours(1)));

        await _notices.DidNotReceive().AddAsync(Arg.Any<HallSeekNotice>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ARequestWithALiveOffer_IsNotTold()
    {
        var offer = HallSeekOffer.Offer(
            TenantId.New(), _request.Id, _request.TeacherActorId, Guid.NewGuid(), HallSeekDays.Tuesday, new TimeOnly(19, 0), HallSeekDuration.OneAndHalfHours,
            new DateOnly(2026, 12, 15), new DateOnly(2026, 12, 15), 90_000, Published.AddHours(1));
        _offers.ListLiveForRequestAsync(_request.Id, Arg.Any<CancellationToken>()).Returns([offer]);

        Assert.False(await Tell(Published.AddHours(2)));
    }

    [Fact]
    public async Task AWithdrawnOrExpiredRequest_IsNotTold()
    {
        Assert.False(await Tell(Published.AddHours(1), now: _request.ExpiresAtUtc));

        _request.Withdraw(Published.AddHours(3));
        Assert.False(await Tell(Published.AddHours(4), now: Published.AddHours(5)));
    }

    [Fact]
    public async Task ALostRace_IsAnAnswer_NotAFailure()
    {
        _notices.TrySaveAsync(Arg.Any<CancellationToken>()).Returns(false);

        Assert.False(await Tell(Published.AddHours(1)));
    }

    [Fact]
    public async Task AnUnknownRequest_IsNotTold()
    {
        _requests.FindByIdAsync(_request.Id, Arg.Any<CancellationToken>()).Returns((HallSeekRequest?)null);

        Assert.False(await Tell(Published.AddHours(1)));
    }
}
