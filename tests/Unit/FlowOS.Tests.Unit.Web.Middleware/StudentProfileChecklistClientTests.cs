// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using FlowOS.Web.Student;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// #12019 — «Ім'я та прізвище» reads the name the «Профіль» category shows and edits: the teacher's profile first, then the student's.
public sealed class StudentProfileChecklistClientTests
{
    private static readonly DateTimeOffset Anchor = new(2026, 12, 3, 8, 0, 0, TimeSpan.Zero);
    private readonly PlatformActorId _actor = new(Guid.NewGuid());
    private readonly IStudentClient _students = Substitute.For<IStudentClient>();
    private readonly IPractitionerClient _practitioners = Substitute.For<IPractitionerClient>();

    private StudentProfileChecklistClient Client()
    {
        var contacts = Substitute.For<IAccountContactClient>();
        contacts.GetOwnAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<CancellationToken>()).Returns(new AccountContactDto("+380501112233", "t@example.com"));
        return new StudentProfileChecklistClient(
            Substitute.For<IPersonAvatarClient>(), _students, _practitioners, contacts, Substitute.For<IFollowClient>(), NullLogger<StudentProfileChecklistClient>.Instance);
    }

    private void StudentNamed(string name) =>
        _students.GetOwnProfileAsync(_actor, Arg.Any<CancellationToken>())
            .Returns(new StudentProfileDto(Guid.NewGuid(), _actor.Value, name, "Active", [], false, null, Anchor));

    private void TeacherNamed(string name) =>
        _practitioners.GetOwnProfileAsync(_actor, Arg.Any<CancellationToken>())
            .Returns(new PractitionerProfileDto(Guid.NewGuid(), _actor.Value, name, "slug", "Active", [], [], null, null, Anchor));

    [Fact]
    public async Task ATeacher_WhoseStudentProfileHoldsAnotherName_HasTheNameDone()
    {
        StudentNamed("Демо");
        TeacherNamed("Демо Викладач");

        var checklist = await Client().GetAsync(new ClaimsPrincipal(), _actor, CancellationToken.None);

        Assert.True(checklist![StudentProfileItem.FullName].Done);
    }

    [Fact]
    public async Task AStudentWithoutATeacherProfile_IsReadFromTheStudentProfile()
    {
        StudentNamed("Марія");

        var checklist = await Client().GetAsync(new ClaimsPrincipal(), _actor, CancellationToken.None);

        Assert.False(checklist![StudentProfileItem.FullName].Done);
    }
}
