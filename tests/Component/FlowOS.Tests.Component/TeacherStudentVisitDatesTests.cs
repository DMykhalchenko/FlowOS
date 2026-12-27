using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.People;

namespace FlowOS.Tests.Component;

// #13617 — a teacher's first and last visit of a student are the times of the classes, not of the seals that recorded them.
public sealed class TeacherStudentVisitDatesTests
{
    private static readonly DateTimeOffset Day = new(2026, 11, 20, 10, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Student = PlatformActorId.New();

    private static SlotOrigin Class(DateTimeOffset start) => new(SlotOwnerKind.Practitioner, null, ClassFormat.InPerson, start);

    [Fact]
    public void ClassesMarkedLateAndOutOfOrder_AreDatedByTheClass()
    {
        var earlier = (Occurrence: Guid.NewGuid(), Slot: Guid.NewGuid());
        var later = (Occurrence: Guid.NewGuid(), Slot: Guid.NewGuid());
        // The later class is sealed first; the earlier one a week afterwards.
        TeacherClientActRef[] acts = [new(Student, later.Occurrence, Day.AddDays(1)), new(Student, earlier.Occurrence, Day.AddDays(7))];

        var visit = PeopleClient.VisitsByClass(
            acts,
            new Dictionary<Guid, Guid> { [earlier.Occurrence] = earlier.Slot, [later.Occurrence] = later.Slot },
            new Dictionary<Guid, SlotOrigin> { [earlier.Slot] = Class(Day.AddDays(-3)), [later.Slot] = Class(Day) })[Student.Value];

        Assert.Equal((Day.AddDays(-3), Day), (visit.First, visit.Last));
        Assert.Equal(Day, visit.LastClass!.StartUtc);
    }

    [Fact]
    public void AnActWhoseClassCannotBeRead_KeepsItsOwnDate()
    {
        var visit = PeopleClient.VisitsByClass(
            [new(Student, Guid.NewGuid(), Day)], new Dictionary<Guid, Guid>(), new Dictionary<Guid, SlotOrigin>())[Student.Value];

        Assert.Equal((Day, Day), (visit.First, visit.Last));
        Assert.Null(visit.LastClass);
    }
}
