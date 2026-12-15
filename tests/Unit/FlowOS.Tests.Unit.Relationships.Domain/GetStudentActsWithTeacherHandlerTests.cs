// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// #12907 — the student's own «Відвідування» on «Мої викладачі»: how many classes of ONE teacher, and the last.
public sealed class GetStudentActsWithTeacherHandlerTests
{
    private static readonly DateTimeOffset Anchor = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);

    private static Task Act(FakeTeacherClientRepository repository, PlatformActorId teacher, PlatformActorId student, DateTimeOffset at) =>
        new AppendTeacherClientActHandler(repository).HandleAsync(
            new AppendTeacherClientActCommand(teacher, student, TeacherClientActRole.Teacher, Guid.NewGuid(), at, "Ніна"), CancellationToken.None);

    [Fact]
    public async Task NoActs_IsZeroAndNoDate()
    {
        var result = await new GetStudentActsWithTeacherHandler(new FakeTeacherClientRepository())
            .HandleAsync(new GetStudentActsWithTeacherQuery(PlatformActorId.New(), PlatformActorId.New()), CancellationToken.None);

        Assert.Equal(0, result.Count);
        Assert.Null(result.LastAt);
    }

    [Fact]
    public async Task CountsThePairsActs_AndNamesTheLatest()
    {
        var teacher = PlatformActorId.New();
        var student = PlatformActorId.New();
        var repository = new FakeTeacherClientRepository();
        await Act(repository, teacher, student, Anchor.AddDays(-20));
        await Act(repository, teacher, student, Anchor.AddDays(-6));
        await Act(repository, teacher, student, Anchor.AddDays(-13));

        var result = await new GetStudentActsWithTeacherHandler(repository)
            .HandleAsync(new GetStudentActsWithTeacherQuery(teacher, student), CancellationToken.None);

        Assert.Equal(3, result.Count);
        Assert.Equal(Anchor.AddDays(-6), result.LastAt);
    }

    [Fact]
    public async Task AnotherTeachersActs_AndAnotherStudentsActs_AreNotCounted()
    {
        var teacher = PlatformActorId.New();
        var student = PlatformActorId.New();
        var repository = new FakeTeacherClientRepository();
        await Act(repository, teacher, student, Anchor.AddDays(-3));
        await Act(repository, PlatformActorId.New(), student, Anchor.AddDays(-1));
        await Act(repository, teacher, PlatformActorId.New(), Anchor.AddDays(-2));

        var result = await new GetStudentActsWithTeacherHandler(repository)
            .HandleAsync(new GetStudentActsWithTeacherQuery(teacher, student), CancellationToken.None);

        Assert.Equal(1, result.Count);
        Assert.Equal(Anchor.AddDays(-3), result.LastAt);
    }
}
