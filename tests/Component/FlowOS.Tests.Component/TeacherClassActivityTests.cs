// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Platform;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class TeacherClassActivityTests
{
    private static readonly DateTimeOffset At = new(2026, 11, 9, 10, 0, 0, TimeSpan.Zero);

    private static (string, string, DateTimeOffset) Created(Guid slot, SlotOwner owner, DateTimeOffset at) =>
        (TeacherClassActivity.CreatedEventType,
         JsonSerializer.Serialize(
             new ScheduleCreated(null, new ScheduleSlotId(slot), at, 10, "Class", at, at.AddHours(1), "", null, owner)),
         at);

    private static (string, string, DateTimeOffset) Sealed(Guid slot, DateTimeOffset at) =>
        (TeacherClassActivity.HeldEventType,
         JsonSerializer.Serialize(new OccurrenceSealed(new ActOccurrenceId(Guid.NewGuid()), new Modules.Attendance.Domain.ValueObjects.SlotId(slot), null, false, at)),
         at);

    [Fact]
    public void ATeachersOwnClasses_AreCreatedAndHeldUnderTheirActor()
    {
        var actor = Guid.NewGuid();
        var slot = Guid.NewGuid();
        var owner = SlotOwner.Practitioner(new PlatformActorId(actor));

        var activity = TeacherClassActivity.From([Created(slot, owner, At), Sealed(slot, At.AddDays(25))]);

        Assert.Equal([At], activity.CreatedByActor[actor]);
        Assert.Equal([At.AddDays(25)], activity.HeldByActor[actor]);
    }

    [Fact]
    public void AStudiosClass_IsNobodysActivity()
    {
        var slot = Guid.NewGuid();
        var studio = SlotOwner.Studio(new TenantId(Guid.NewGuid()));

        var activity = TeacherClassActivity.From([Created(slot, studio, At), Sealed(slot, At.AddDays(1))]);

        Assert.Empty(activity.CreatedByActor);
        Assert.Empty(activity.HeldByActor);
    }

    [Fact]
    public void ASealedClassOfAnUnknownSlot_IsNotCounted_AndAnUnreadablePayloadIsSkipped()
    {
        var actor = Guid.NewGuid();
        var slot = Guid.NewGuid();
        var owner = SlotOwner.Practitioner(new PlatformActorId(actor));

        var activity = TeacherClassActivity.From(
            [Sealed(Guid.NewGuid(), At), (TeacherClassActivity.CreatedEventType, "not json", At), Created(slot, owner, At)]);

        Assert.Empty(activity.HeldByActor);
        Assert.Single(activity.CreatedByActor[actor]);
    }
}
