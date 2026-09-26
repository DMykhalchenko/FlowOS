// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Web.Profile;
using Xunit;

namespace FlowOS.Tests.Component;

// #6364 — names on a past class are for the person who TAUGHT it (their own Present Teacher/Host part),
// never for a co-attendee, a no-show teacher, or anyone the occurrence does not name.
public sealed class PastClassClientAccessTests
{
    private static readonly PlatformActorId Host = PlatformActorId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly PlatformActorId Student = PlatformActorId.New();
    private static readonly PlatformActorId AbsentTeacher = PlatformActorId.New();

    private static readonly ActOccurrenceDto Occurrence = new(
        Guid.NewGuid(),
        OccurrenceStatus.Sealed,
        DateTimeOffset.UtcNow.AddHours(-2),
        DateTimeOffset.UtcNow,
        [
            new ParticipantPartDto(ActRole.Host, Host.Value, PartFulfilment.Present, CommitKind.Booked),
            new ParticipantPartDto(ActRole.Teacher, Teacher.Value, PartFulfilment.Present, CommitKind.Booked),
            new ParticipantPartDto(ActRole.Teacher, AbsentTeacher.Value, PartFulfilment.NotFulfilled, CommitKind.Booked),
            new ParticipantPartDto(ActRole.Student, Student.Value, PartFulfilment.Present, CommitKind.Booked),
        ]);

    [Fact]
    public void PresentTeacher_SeesNames() => Assert.True(PastClassClient.CanSeeNames(Occurrence, Teacher));

    [Fact]
    public void PresentHost_SeesNames() => Assert.True(PastClassClient.CanSeeNames(Occurrence, Host));

    [Fact]
    public void CoAttendingStudent_DoesNotSeeNames() => Assert.False(PastClassClient.CanSeeNames(Occurrence, Student));

    [Fact]
    public void TeacherWhoDidNotTeach_DoesNotSeeNames() => Assert.False(PastClassClient.CanSeeNames(Occurrence, AbsentTeacher));

    [Fact]
    public void Stranger_DoesNotSeeNames() => Assert.False(PastClassClient.CanSeeNames(Occurrence, PlatformActorId.New()));
}
