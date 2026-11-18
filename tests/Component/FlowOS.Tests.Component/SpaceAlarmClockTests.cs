// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.AirAlarm;
using FlowOS.Web.Scheduling;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #10636 — the one answer to «since when has this space been in an alarm», read by the sweeper and by the row of «Відбій не надійшов».
public sealed class SpaceAlarmClockTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 18, 12, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Space = new(Guid.NewGuid());

    private static ActiveAlarmState State(IReadOnlyDictionary<Guid, DateTimeOffset>? manualSince = null, bool manual = true) =>
        new(new HashSet<string>(), new HashSet<string>(), manual ? new HashSet<Guid> { Space.Value } : new HashSet<Guid>(), ManualSince: manualSince);

    [Fact]
    public void AManualAlarm_BeganWhenItWasAnnounced()
    {
        var announced = Now.AddHours(-4);

        var since = SpaceAlarmClock.SinceOf(Space, null, mapIsNotItsOwn: true, State(new Dictionary<Guid, DateTimeOffset> { [Space.Value] = announced }), Substitute.For<ICityReference>(), Now);

        Assert.Equal(announced, since);
    }

    [Fact]
    public void ASpaceNotInAnAlarm_HasNoStart()
    {
        var since = SpaceAlarmClock.SinceOf(Space, null, mapIsNotItsOwn: false, State(manual: false), Substitute.For<ICityReference>(), Now);

        Assert.Null(since);
    }

    [Fact]
    public void AManualAlarmWithNoRecordedStart_BeginsNow_NotAtSomeEarlierGuess()
    {
        var since = SpaceAlarmClock.SinceOf(Space, null, mapIsNotItsOwn: true, State(), Substitute.For<ICityReference>(), Now);

        Assert.Equal(Now, since);
    }
}
