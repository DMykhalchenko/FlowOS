// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.People;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-435 (owner 10.12, #12528): a person who came to the teacher's class may be put on the teacher's plan without an open channel; the teacher's own «hide» and «block» still keep them off.
public sealed class TeacherStudentEnrolRuleTests
{
    private static readonly DateTimeOffset Anchor = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

    private static PersonRowDto Row(PersonRelation relations, bool hidden = false, bool blocked = false) =>
        new(PlatformActorId.From(Guid.NewGuid()), "Maria Stand", null, relations, hidden, blocked, false,
            Anchor.AddDays(-30), Anchor.AddDays(-1), 3, [], Source: PersonSource.InPerson, ContactShared: false);

    [Fact]
    public void AStudentWhoCame_WithAClosedChannel_MayBeEnrolled() =>
        Assert.True(TeacherStudentSegments.MayEnrolWithoutChannel(Row(PersonRelation.Client)));

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void AHiddenOrBlockedStudent_MayNot(bool hidden, bool blocked) =>
        Assert.False(TeacherStudentSegments.MayEnrolWithoutChannel(Row(PersonRelation.Client, hidden, blocked)));

    [Fact]
    public void AFollowerWhoNeverCame_MayNot() =>
        Assert.False(TeacherStudentSegments.MayEnrolWithoutChannel(Row(PersonRelation.Follower)));
}
