// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Leasing;

// D52-X63x (4), #12476: the hall's owner refused the rental that had answered the teacher's request, so the request is open again.
public sealed class ReopenHallSeekRequestOnRefusalHandlerTests
{
    private static readonly DateTimeOffset Sent = new(2099, 5, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = Sent.AddDays(2);

    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly Guid _hall = Guid.NewGuid();
    private readonly HallSeekRequest _request;
    private readonly IHallSeekRepository _requests = Substitute.For<IHallSeekRepository>();
    private readonly IHallSeekNoticeRepository _notices = Substitute.For<IHallSeekNoticeRepository>();
    private readonly IHallSeekOfferRepository _offers = Substitute.For<IHallSeekOfferRepository>();

    public ReopenHallSeekRequestOnRefusalHandlerTests()
    {
        _request = HallSeekRequest.Publish(
            _teacher, new HallSeekWhen(HallSeekDays.Tuesday, HallSeekPartsOfDay.Evening, null), new HallSeekPlace("kyiv", null),
            HallSeekDuration.OneAndHalfHours, HallSeekArrangement.Regular, null, 8, [], null, Sent);
        _request.Book(Sent.AddDays(1));
        _request.ClearDomainEvents();
        _requests.FindLatestTrackedAsync(_teacher, Arg.Any<CancellationToken>()).Returns(_request);
        _requests.TrySaveConcurrentlyAsync(_request, Arg.Any<CancellationToken>()).Returns(true);
        _notices.ListForRequestAsync(_request.Id, Arg.Any<CancellationToken>()).Returns([]);
    }

    private void Told(Guid hallId)
    {
        var open = HallSeekRequest.Publish(
            _teacher, new HallSeekWhen(HallSeekDays.Tuesday, HallSeekPartsOfDay.Evening, null), new HallSeekPlace("kyiv", null),
            HallSeekDuration.OneAndHalfHours, HallSeekArrangement.Regular, null, 8, [], null, Sent);
        var notice = HallSeekNotice.Tell(open, hallId, HallSeekNoticeTrigger.HallOpened, Sent);
        typeof(HallSeekNotice).GetProperty(nameof(HallSeekNotice.RequestId))!.SetValue(notice, _request.Id);
        _notices.ListForRequestAsync(_request.Id, Arg.Any<CancellationToken>()).Returns([notice]);
    }

    private Task<bool> RefuseAsync(Guid hallId) =>
        new ReopenHallSeekRequestOnRefusalHandler(_requests, _notices, _offers).HandleAsync(new ReopenHallSeekRequestOnRefusalCommand(_teacher, hallId, Now), CancellationToken.None);

    [Fact]
    public async Task TheRefusalOfTheHallTheTeacherWasToldAbout_ReopensTheRequest_ForWhatIsLeftOfItsDays()
    {
        Told(_hall);

        Assert.True(await RefuseAsync(_hall));

        Assert.Equal(HallSeekStatus.Open, _request.Status);
        Assert.Null(_request.ResolvedAtUtc);
        Assert.Equal(Sent + HallSeekRequest.ExpiresAfter, _request.ExpiresAtUtc);
    }

    [Fact]
    public async Task TheRefusalOfTheHallWhoseOfferWasBooked_ReopensTheRequest()
    {
        _offers.HasBookedAsync(_request.Id, _hall, Arg.Any<CancellationToken>()).Returns(true);

        Assert.True(await RefuseAsync(_hall));

        Assert.Equal(HallSeekStatus.Open, _request.Status);
    }

    [Fact]
    public async Task ARefusalOfAnotherHall_LeavesTheRequestBooked()
    {
        Told(_hall);

        Assert.False(await RefuseAsync(Guid.NewGuid()));

        Assert.Equal(HallSeekStatus.Booked, _request.Status);
        await _requests.DidNotReceive().TrySaveConcurrentlyAsync(Arg.Any<HallSeekRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ARequestThatRanOutMeanwhile_StaysBooked()
    {
        Told(_hall);

        Assert.False(await new ReopenHallSeekRequestOnRefusalHandler(_requests, _notices, _offers)
            .HandleAsync(new ReopenHallSeekRequestOnRefusalCommand(_teacher, _hall, _request.ExpiresAtUtc), CancellationToken.None));

        Assert.Equal(HallSeekStatus.Booked, _request.Status);
    }

    [Fact]
    public async Task ARequestThatWasNotBooked_OrATeacherWithNone_IsLeftAlone()
    {
        var open = HallSeekRequest.Publish(
            _teacher, new HallSeekWhen(HallSeekDays.Tuesday, HallSeekPartsOfDay.Evening, null), new HallSeekPlace("kyiv", null),
            HallSeekDuration.OneHour, HallSeekArrangement.OneOff, null, 4, [], null, Sent);
        _requests.FindLatestTrackedAsync(_teacher, Arg.Any<CancellationToken>()).Returns(open);
        Assert.False(await RefuseAsync(_hall));

        _requests.FindLatestTrackedAsync(_teacher, Arg.Any<CancellationToken>()).Returns((HallSeekRequest?)null);
        Assert.False(await RefuseAsync(_hall));
    }
}
