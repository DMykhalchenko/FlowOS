// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Domain.Events;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using Xunit;

namespace FlowOS.Tests.Unit.Leasing.Domain;

// #12320 layer 9 / D52-X63u — the teacher is told ONCE per request that a fitting hall exists; the unique index on the request is the guarantee, the aggregate holds the rest.
public sealed class HallSeekNoticeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Teacher = PlatformActorId.New();

    private static HallSeekRequest Request() =>
        HallSeekRequest.Publish(
            Teacher, new HallSeekWhen(HallSeekDays.Tuesday, HallSeekPartsOfDay.Evening, null), new HallSeekPlace("kyiv", null),
            HallSeekDuration.OneAndHalfHours, HallSeekArrangement.Regular, 60000, 8, [], "yoga", Now);

    [Fact]
    public void Tell_StoresTheHallAndTheTrigger_AndRaisesTheEventForTheTeacher()
    {
        var request = Request();
        var hall = Guid.NewGuid();

        var notice = HallSeekNotice.Tell(request, hall, HallSeekNoticeTrigger.WindowFreed, Now.AddDays(1));

        Assert.Equal(request.Id, notice.RequestId);
        Assert.Equal(Teacher, notice.TeacherActorId);
        Assert.Equal(Teacher, notice.ActorId);
        Assert.Equal(hall, notice.HallId);
        Assert.Equal(HallSeekNoticeTrigger.WindowFreed, notice.Trigger);
        var raised = Assert.IsType<HallSeekHallAvailable>(Assert.Single(notice.DomainEvents));
        Assert.Equal(notice.Id, raised.NoticeId);
        Assert.Equal(hall, raised.HallId);
        Assert.Equal(Teacher, raised.TeacherActorId);
    }

    [Fact]
    public void Tell_RefusesARequestThatIsWithdrawn()
    {
        var request = Request();
        request.Withdraw(Now.AddHours(1));

        Assert.Equal("hall_seek.not_open", Assert.Throws<InvalidOperationException>(
            () => HallSeekNotice.Tell(request, Guid.NewGuid(), HallSeekNoticeTrigger.HallOpened, Now.AddHours(2))).Message);
    }

    [Fact]
    public void Tell_RefusesARequestPastItsThirtyDays()
    {
        var request = Request();

        Assert.Equal("hall_seek.not_open", Assert.Throws<InvalidOperationException>(
            () => HallSeekNotice.Tell(request, Guid.NewGuid(), HallSeekNoticeTrigger.HallOpened, request.ExpiresAtUtc)).Message);
    }

    [Fact]
    public void ANoticeKeepsTheEndOfTheWindowItTold_AndNoneWhenTheHallSimplyOpened()
    {
        var request = HallSeekRequest.Publish(
            PlatformActorId.New(), new HallSeekWhen(HallSeekDays.Tuesday, HallSeekPartsOfDay.Evening, null), new HallSeekPlace("kyiv", null),
            HallSeekDuration.OneHour, HallSeekArrangement.Regular, null, 4, [], null, Now);
        var windowEnd = Now.AddDays(2);

        Assert.Equal(windowEnd, HallSeekNotice.Tell(request, Guid.NewGuid(), HallSeekNoticeTrigger.WindowFreed, Now.AddHours(1), windowEnd).WindowEndUtc);
        Assert.Null(HallSeekNotice.Tell(request, Guid.NewGuid(), HallSeekNoticeTrigger.HallOpened, Now.AddHours(1)).WindowEndUtc);
    }
}
