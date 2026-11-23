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

    // D52-V1 (#11042) — the same switch speaks for the spaces where the person trains.

    [Fact]
    public void ANewProfile_SharesBothChannelsWithSpaces()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Student");

        Assert.True(profile.ShareContactPhoneWithSpaces);
        Assert.True(profile.ShareContactEmailWithSpaces);
    }

    [Fact]
    public void TheSwitchWithSpaces_WritesTheTeacherAndTheSpaceFlagTogether_AndLeavesTheOtherChannel()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Student");

        profile.SetContactShared(TeacherContactDisclosureKind.Phone, false, DateTimeOffset.UnixEpoch, withSpaces: true);

        Assert.False(profile.ShareContactPhone);
        Assert.False(profile.ShareContactPhoneWithSpaces);
        Assert.True(profile.ShareContactEmail);
        Assert.True(profile.ShareContactEmailWithSpaces);
    }

    [Fact]
    public void TheSwitchWithoutSpaces_LeavesTheSpaceFlagAsItWas()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Student");

        profile.SetContactShared(TeacherContactDisclosureKind.Phone, false, DateTimeOffset.UnixEpoch);

        Assert.False(profile.ShareContactPhone);
        Assert.True(profile.ShareContactPhoneWithSpaces);
    }

    [Fact]
    public void TheSwitchWithSpaces_RaisesAnEventWhenOnlyTheSpaceFlagChanges_AndNoneOnARepeat()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Student");
        profile.SetContactShared(TeacherContactDisclosureKind.Phone, false, DateTimeOffset.UnixEpoch);
        profile.ClearDomainEvents();

        profile.SetContactShared(TeacherContactDisclosureKind.Phone, false, DateTimeOffset.UnixEpoch, withSpaces: true);
        profile.SetContactShared(TeacherContactDisclosureKind.Phone, false, DateTimeOffset.UnixEpoch, withSpaces: true);

        Assert.False(profile.ShareContactPhoneWithSpaces);
        Assert.Single(profile.DomainEvents.OfType<StudentContactSharingSet>());
    }

    [Fact]
    public async Task ASpaceReadsWhatTheStudentSharesWithSpaces_AndSwitchingOffTakesItAway()
    {
        var student = PlatformActorId.New();
        var profiles = new FakeStudentProfileRepository();
        await profiles.AddAsync(StudentProfile.Provision(student, "Student"), CancellationToken.None);
        var read = new GetStudentContactForSpaceHandler(profiles);

        var before = await read.HandleAsync(new GetStudentContactForSpaceQuery(student), CancellationToken.None);
        await new SetStudentContactSharingHandler(profiles).HandleAsync(
            new SetStudentContactSharingCommand(student, TeacherContactDisclosureKind.Phone, false, ContactAudience.Spaces), CancellationToken.None);
        var after = await read.HandleAsync(new GetStudentContactForSpaceQuery(student), CancellationToken.None);

        Assert.True(before.Phone);
        Assert.True(before.Email);
        Assert.False(after.Phone);
        Assert.True(after.Email);
    }

    [Fact]
    public async Task APersonWithNoProfile_ReadsToASpaceAsBefore_ThePhoneOfItsRecordAndNoEmail()
    {
        var seen = await new GetStudentContactForSpaceHandler(new FakeStudentProfileRepository())
            .HandleAsync(new GetStudentContactForSpaceQuery(PlatformActorId.New()), CancellationToken.None);

        Assert.True(seen.Phone);
        Assert.False(seen.Email);
    }
}
