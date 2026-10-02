using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using AttendanceSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

/// <summary>
/// #6849 — trust changes only for an event that ENDED and had participants. The closing form for an
/// occurrence nobody else attended (the owner's «Хатха-йога · демо», 0 attendees) is the plain
/// «nothing to process» state, never a trust step with no rows and Save disabled; one that had participants
/// still opens for each side.
/// </summary>
public sealed class TrustReflectionClientNothingToEvaluateTests
{
    private sealed class AlwaysAssembledStub : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }

    private static readonly TrustSubjectRef Host = TrustSubjectRef.From(PlatformActorId.New());

    private static ActOccurrence ASealedClass(params TrustSubjectRef[] presentStudents)
    {
        var occ = ActOccurrence.Open(TenantId.New(), AttendanceSlotId.New(), Host, DateTimeOffset.UtcNow.AddHours(-1), "Hatha");
        foreach (var student in presentStudents)
        {
            occ.ExpectPart(ActRole.Student, student);
            occ.RecordStudentPresent(student, Host, CommitKind.Booked);
        }
        occ.SealOnTimeout(new AlwaysAssembledStub());
        return occ;
    }

    private const string StudentName = "Ірина Student";

    private static TrustReflectionClient ClientFor(ActOccurrence occurrence)
    {
        var occurrences = Substitute.For<IActOccurrenceRepository>();
        occurrences.FindTenantOfAsync(Arg.Any<ActOccurrenceId>(), Arg.Any<CancellationToken>()).Returns(occurrence.TenantId);
        occurrences.FindAsync(Arg.Any<ActOccurrenceId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(occurrence);

        var services = new ServiceCollection();
        services.AddSingleton(occurrences);

        var students = Substitute.For<IStudentClient>();
        students.GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<StudentProfileDto?>(new StudentProfileDto(
                Guid.NewGuid(), Guid.NewGuid(), StudentName, "Active", [], false, null, DateTimeOffset.UtcNow)));
        services.AddSingleton(students);
        var provider = services.BuildServiceProvider();

        return new TrustReflectionClient(provider.GetRequiredService<IServiceScopeFactory>(), Substitute.For<IEventDetailClient>());
    }

    [Fact]
    public async Task ATeacherAloneAtTheirOwnClass_HasNothingToEvaluate()
    {
        var occ = ASealedClass();

        var model = await ClientFor(occ).GetAsync(Host.Opaque, occ.Id.Value, CancellationToken.None);

        Assert.Null(model);
    }

    [Fact]
    public async Task AHostWithAPresentStudent_GetsTheFormWithAnEdgeToThem()
    {
        var student = TrustSubjectRef.From(PlatformActorId.New());
        var occ = ASealedClass(student);

        var model = await ClientFor(occ).GetAsync(Host.Opaque, occ.Id.Value, CancellationToken.None);

        Assert.NotNull(model);
        var edge = Assert.Single(model.Edges);
        Assert.Equal(student.Opaque, edge.Subject);
        Assert.Equal(ActRole.Student, edge.EdgeKind);
        Assert.Equal(StudentName, edge.DisplayName);
    }

    [Fact]
    public async Task AStudentWithAPresentHost_GetsTheFormWithAnEdgeToThem()
    {
        var student = TrustSubjectRef.From(PlatformActorId.New());
        var occ = ASealedClass(student);

        var model = await ClientFor(occ).GetAsync(student.Opaque, occ.Id.Value, CancellationToken.None);

        Assert.NotNull(model);
        Assert.Equal(Host.Opaque, Assert.Single(model.Edges).Subject);
    }
}
