using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// DEC-391 — accepted at sign-up, on by default, one switch per channel; the value is the account's, so only the choice is stored.
public sealed class StudentContactSharingTests
{
    [Fact]
    public void ANewProfile_SharesBothChannels()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Student");

        Assert.True(profile.ShareContactPhone);
        Assert.True(profile.ShareContactEmail);
    }

    [Fact]
    public void SetContactShared_SwitchesOneChannel_AndLeavesTheOther()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Student");

        profile.SetContactShared(TeacherContactDisclosureKind.Phone, false, DateTimeOffset.UnixEpoch);

        Assert.False(profile.ShareContactPhone);
        Assert.True(profile.ShareContactEmail);
        var evt = Assert.Single(profile.DomainEvents.OfType<StudentContactSharingSet>());
        Assert.Equal(TeacherContactDisclosureKind.Phone, evt.Channel);
        Assert.False(evt.Shared);
    }

    [Fact]
    public void SetContactShared_SameValueTwice_RaisesOneEvent()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Student");

        profile.SetContactShared(TeacherContactDisclosureKind.Email, false, DateTimeOffset.UnixEpoch);
        profile.SetContactShared(TeacherContactDisclosureKind.Email, false, DateTimeOffset.UnixEpoch);

        Assert.Single(profile.DomainEvents.OfType<StudentContactSharingSet>());
    }

    [Theory]
    [InlineData(TeacherContactDisclosureKind.None)]
    [InlineData(TeacherContactDisclosureKind.Both)]
    public void SetContactShared_NonChannelKind_Throws(TeacherContactDisclosureKind kind)
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Student");

        var ex = Assert.Throws<InvalidOperationException>(() => profile.SetContactShared(kind, false, DateTimeOffset.UnixEpoch));

        Assert.Equal("student.teacher_contact_kind_invalid", ex.Message);
    }

    [Fact]
    public async Task ASwitchedOffChannel_IsHiddenFromEveryTeacher_AndTheOtherStaysVisible()
    {
        var student = PlatformActorId.New();
        var teacher = PlatformActorId.New();
        var edges = new FakeEdgeRepository();
        await edges.AddTeacherEdgeAsync(TeacherStudentEdge.Open(teacher, student), CancellationToken.None);
        var profiles = new FakeStudentProfileRepository();
        await profiles.AddAsync(StudentProfile.Provision(student, "Student"), CancellationToken.None);

        await new SetStudentContactSharingHandler(profiles).HandleAsync(
            new SetStudentContactSharingCommand(student, TeacherContactDisclosureKind.Phone, false), CancellationToken.None);

        var seen = await new GetStudentContactForTeacherHandler(edges, profiles)
            .HandleAsync(new GetStudentContactForTeacherQuery(teacher, student), CancellationToken.None);
        Assert.False(seen.Phone);
        Assert.True(seen.Email);
        Assert.True(profiles.SaveChangesCalled);
    }

    [Fact]
    public async Task APerTeacherYes_CannotWidenAChannelTheStudentDoesNotShare()
    {
        var student = PlatformActorId.New();
        var teacher = PlatformActorId.New();
        var edges = new FakeEdgeRepository();
        var edge = TeacherStudentEdge.Open(teacher, student);
        edge.SetContactDisclosureOverride(TeacherContactDisclosureKind.Phone, true, DateTimeOffset.UnixEpoch);
        await edges.AddTeacherEdgeAsync(edge, CancellationToken.None);
        var profiles = new FakeStudentProfileRepository();
        var profile = StudentProfile.Provision(student, "Student");
        profile.SetContactShared(TeacherContactDisclosureKind.Phone, false, DateTimeOffset.UnixEpoch);
        await profiles.AddAsync(profile, CancellationToken.None);

        var seen = await new GetStudentContactForTeacherHandler(edges, profiles)
            .HandleAsync(new GetStudentContactForTeacherQuery(teacher, student), CancellationToken.None);

        Assert.False(seen.Phone);
    }

    [Fact]
    public async Task SettingTheSwitchWithoutAProfile_Throws()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SetStudentContactSharingHandler(new FakeStudentProfileRepository()).HandleAsync(
                new SetStudentContactSharingCommand(PlatformActorId.New(), TeacherContactDisclosureKind.Phone, false), CancellationToken.None));

        Assert.Equal("student.profile_not_found", ex.Message);
    }
}
