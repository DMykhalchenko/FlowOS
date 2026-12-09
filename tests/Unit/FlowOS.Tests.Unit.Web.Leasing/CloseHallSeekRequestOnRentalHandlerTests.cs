// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Events;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Leasing;

// D52-X63x (4), #12375: a teacher who books the hall they were told about, straight from the match row, has answered their own request.
public sealed class CloseHallSeekRequestOnRentalHandlerTests
{
    private static readonly DateTimeOffset Now = new(2099, 5, 25, 12, 0, 0, TimeSpan.Zero);

    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly Guid _hall = Guid.NewGuid();
    private readonly HallSeekRequest _request;
    private readonly IHallSeekRepository _requests = Substitute.For<IHallSeekRepository>();
    private readonly IHallSeekNoticeRepository _notices = Substitute.For<IHallSeekNoticeRepository>();

    public CloseHallSeekRequestOnRentalHandlerTests()
    {
        _request = HallSeekRequest.Publish(
            _teacher, new HallSeekWhen(HallSeekDays.Tuesday, HallSeekPartsOfDay.Evening, null), new HallSeekPlace("kyiv", null),
            HallSeekDuration.OneAndHalfHours, HallSeekArrangement.Regular, null, 8, [], null, Now.AddDays(-1));
        _request.ClearDomainEvents();
        _requests.FindOpenAsync(_teacher, Arg.Any<CancellationToken>()).Returns(_request);
        _requests.TrySaveConcurrentlyAsync(_request, Arg.Any<CancellationToken>()).Returns(true);
    }

    private void Told(Guid hallId) =>
        _notices.ListForRequestAsync(_request.Id, Arg.Any<CancellationToken>()).Returns([HallSeekNotice.Tell(_request, hallId, HallSeekNoticeTrigger.HallOpened, Now)]);

    private Task<bool> BookAsync(Guid hallId) =>
        new CloseHallSeekRequestOnRentalHandler(_requests, _notices).HandleAsync(new CloseHallSeekRequestOnRentalCommand(_teacher, hallId, Now), CancellationToken.None);

    [Fact]
    public async Task TheHallTheTeacherWasToldAbout_BooksTheRequest_AndRaisesTheBookedEvent()
    {
        Told(_hall);

        Assert.True(await BookAsync(_hall));

        Assert.Equal(HallSeekStatus.Booked, _request.Status);
        Assert.Contains(_request.DomainEvents, e => e is HallSeekRequestBooked b && b.RequestId == _request.Id && b.TeacherActorId == _teacher);
    }

    [Fact]
    public async Task AnotherHall_LeavesTheRequestOpen()
    {
        Told(_hall);

        Assert.False(await BookAsync(Guid.NewGuid()));

        Assert.Equal(HallSeekStatus.Open, _request.Status);
        await _requests.DidNotReceive().TrySaveConcurrentlyAsync(Arg.Any<HallSeekRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ARequestThatWasNeverToldAboutAnyHall_StaysOpen()
    {
        _notices.ListForRequestAsync(_request.Id, Arg.Any<CancellationToken>()).Returns([]);

        Assert.False(await BookAsync(_hall));

        Assert.Equal(HallSeekStatus.Open, _request.Status);
    }

    [Fact]
    public async Task ATeacherWithNoOpenRequest_IsLeftAlone()
    {
        _requests.FindOpenAsync(_teacher, Arg.Any<CancellationToken>()).Returns((HallSeekRequest?)null);

        Assert.False(await BookAsync(_hall));
    }

    [Fact]
    public async Task ARequestPastItsExpiry_IsNotBooked()
    {
        Told(_hall);

        var handler = new CloseHallSeekRequestOnRentalHandler(_requests, _notices);
        var late = Now.Add(HallSeekRequest.ExpiresAfter).AddDays(1);

        Assert.False(await handler.HandleAsync(new CloseHallSeekRequestOnRentalCommand(_teacher, _hall, late), CancellationToken.None));
        Assert.Equal(HallSeekStatus.Open, _request.Status);
    }

    [Fact]
    public async Task ALostRace_IsTheAnswer_NotAFailure()
    {
        Told(_hall);
        _requests.TrySaveConcurrentlyAsync(_request, Arg.Any<CancellationToken>()).Returns(false);

        Assert.False(await BookAsync(_hall));
    }
}
