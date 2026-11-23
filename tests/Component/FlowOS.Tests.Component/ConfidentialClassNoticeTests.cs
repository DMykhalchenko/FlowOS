// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Notifications;

namespace FlowOS.Tests.Component;

public sealed class ConfidentialClassNoticeTests
{
    private static ScheduleSlot Slot(bool confidential)
    {
        var start = new DateTimeOffset(2100, 1, 4, 18, 0, 0, TimeSpan.Zero);
        var slot = ScheduleSlot.Create(TenantId.New(), "Support group", new TimeRange(start, start.AddHours(1)), 10, "support", HallId.New());
        if (confidential)
            slot.SetConfidential(true, leaderOwnsTheData: true, hasBookings: false);

        return slot;
    }

    private static Dictionary<string, string> Full() => new()
    {
        [NotificationParameterKeys.TargetRoute] = "/me/event/1",
        ["ClassName"] = "Support group",
        ["When"] = "7 грудня, 18:00",
        ["Where"] = "Hall A",
        ["Name"] = "Anna",
        ["Changes"] = "place: A → B",
        ["Leader"] = "L1",
        ["PreviousLeader"] = "L2",
    };

    [Fact]
    public void ConfidentialClass_LosesEveryKeyThatNamesAClassAPlaceOrAPerson_AndKeepsTheWayBack()
    {
        var parameters = ConfidentialClassNotice.Neutralise(Slot(confidential: true), Full());

        Assert.Equal(2, parameters.Count);
        Assert.True(parameters.ContainsKey(NotificationParameterKeys.TargetRoute));
        Assert.True(parameters.ContainsKey("When"));
    }

    [Fact]
    public void OrdinaryClass_KeepsEverything()
    {
        var parameters = ConfidentialClassNotice.Neutralise(Slot(confidential: false), Full());

        Assert.Equal(Full().Count, parameters.Count);
        Assert.Equal("Support group", parameters["ClassName"]);
    }

    [Fact]
    public void ASlotThatDidNotResolve_KeepsEverything()
    {
        var parameters = ConfidentialClassNotice.Neutralise<Dictionary<string, string>>(null, Full());

        Assert.Equal(Full().Count, parameters.Count);
    }
}
