// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// #10290 — the «attended a class of theirs» half of IPractitionerStudentFact.
public sealed class PractitionerClientActStudentFactTests
{
    [Fact]
    public async Task Holds_ForAPersonWithAnActInTheTeachersChain_AndForNobodyElse()
    {
        var teacher = PlatformActorId.New();
        var otherTeacher = PlatformActorId.New();
        var student = PlatformActorId.New();
        var stranger = PlatformActorId.New();
        var chain = new FakeTeacherClientRepository();
        await chain.AddActAsync(
            TeacherClientAct.Record(teacher, student, TeacherClientActRole.Teacher, Guid.NewGuid(), new DateTimeOffset(2026, 11, 13, 12, 0, 0, TimeSpan.Zero)), CancellationToken.None);
        var fact = new PractitionerClientActStudentFact(chain);

        Assert.True(await fact.HoldsAsync(teacher, student, CancellationToken.None));
        Assert.False(await fact.HoldsAsync(teacher, stranger, CancellationToken.None));
        Assert.False(await fact.HoldsAsync(otherTeacher, student, CancellationToken.None));
    }
}
