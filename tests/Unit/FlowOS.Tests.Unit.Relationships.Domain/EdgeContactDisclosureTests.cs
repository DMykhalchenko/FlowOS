using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// DEC-283 (D28-M2, K10) — a per-edge override over the student's global disclosure.
public sealed class EdgeContactDisclosureTests
{
    private const string Phone = "+380501234567";
    private const string Email = "student@example.com";

    private static StudentProfile ProfileWithBoth(PlatformActorId student)
    {
        var profile = StudentProfile.Provision(student, "Student");
        profile.SetTeacherContactDisclosure(TeacherContactDisclosureKind.Phone, Phone);
        profile.SetTeacherContactDisclosure(TeacherContactDisclosureKind.Email, Email);
        return profile;
    }

    private static async Task<(GetStudentContactForTeacherHandler Read, FakeEdgeRepository Edges, SetEdgeContactDisclosureHandler Write)>
        Arrange(PlatformActorId student, params PlatformActorId[] teachers)
    {
        var edges = new FakeEdgeRepository();
        foreach (var teacher in teachers)
            await edges.AddTeacherEdgeAsync(TeacherStudentEdge.Open(teacher, student), CancellationToken.None);
        var profiles = new FakeStudentProfileRepository();
        await profiles.AddAsync(ProfileWithBoth(student), CancellationToken.None);
        return (new GetStudentContactForTeacherHandler(edges, profiles), edges, new SetEdgeContactDisclosureHandler(edges));
    }

    [Fact]
    public void NewEdge_InheritsTheGlobalValue()
    {
        var edge = TeacherStudentEdge.Open(PlatformActorId.New(), PlatformActorId.New());

        Assert.Null(edge.PhoneDisclosureOverride);
        Assert.Null(edge.EmailDisclosureOverride);
        Assert.True(edge.CanSeeContact(TeacherContactDisclosureKind.Phone, globallyDisclosed: true));
        Assert.False(edge.CanSeeContact(TeacherContactDisclosureKind.Phone, globallyDisclosed: false));
    }

    [Fact]
    public void SetOverride_No_HidesOnlyThatChannelOnThatEdge()
    {
        var edge = TeacherStudentEdge.Open(PlatformActorId.New(), PlatformActorId.New());

        edge.SetContactDisclosureOverride(TeacherContactDisclosureKind.Phone, false, DateTimeOffset.UnixEpoch);

        Assert.False(edge.CanSeeContact(TeacherContactDisclosureKind.Phone, true));
        Assert.True(edge.CanSeeContact(TeacherContactDisclosureKind.Email, true));
        var evt = Assert.Single(edge.DomainEvents.OfType<EdgeContactDisclosureSet>());
        Assert.Equal(TeacherContactDisclosureKind.Phone, evt.Channel);
        Assert.False(evt.Show);
    }

    [Fact]
    public void SetOverride_Yes_CannotShowWhatTheStudentNeverDisclosed()
    {
        var edge = TeacherStudentEdge.Open(PlatformActorId.New(), PlatformActorId.New());

        edge.SetContactDisclosureOverride(TeacherContactDisclosureKind.Email, true, DateTimeOffset.UnixEpoch);

        Assert.False(edge.CanSeeContact(TeacherContactDisclosureKind.Email, globallyDisclosed: false));
    }

    [Fact]
    public void SetOverride_Null_ReturnsToInheriting()
    {
        var edge = TeacherStudentEdge.Open(PlatformActorId.New(), PlatformActorId.New());
        edge.SetContactDisclosureOverride(TeacherContactDisclosureKind.Phone, false, DateTimeOffset.UnixEpoch);

        edge.SetContactDisclosureOverride(TeacherContactDisclosureKind.Phone, null, DateTimeOffset.UnixEpoch);

        Assert.Null(edge.PhoneDisclosureOverride);
        Assert.True(edge.CanSeeContact(TeacherContactDisclosureKind.Phone, true));
    }

    [Fact]
    public void SetOverride_SameValueTwice_RaisesOneEvent()
    {
        var edge = TeacherStudentEdge.Open(PlatformActorId.New(), PlatformActorId.New());

        edge.SetContactDisclosureOverride(TeacherContactDisclosureKind.Phone, false, DateTimeOffset.UnixEpoch);
        edge.SetContactDisclosureOverride(TeacherContactDisclosureKind.Phone, false, DateTimeOffset.UnixEpoch);

        Assert.Single(edge.DomainEvents.OfType<EdgeContactDisclosureSet>());
    }

    [Theory]
    [InlineData(TeacherContactDisclosureKind.None)]
    [InlineData(TeacherContactDisclosureKind.Both)]
    public void SetOverride_NonChannelKind_Throws(TeacherContactDisclosureKind kind)
    {
        var edge = TeacherStudentEdge.Open(PlatformActorId.New(), PlatformActorId.New());

        var ex = Assert.Throws<InvalidOperationException>(() => edge.SetContactDisclosureOverride(kind, true, DateTimeOffset.UnixEpoch));

        Assert.Equal("relationships.contact_disclosure_channel_invalid", ex.Message);
    }

    [Fact]
    public void SetOverride_OnClosedChannel_Throws()
    {
        var edge = TeacherStudentEdge.Open(PlatformActorId.New(), PlatformActorId.New());
        edge.RevokeChannel();

        var ex = Assert.Throws<InvalidOperationException>(() => edge.SetContactDisclosureOverride(TeacherContactDisclosureKind.Phone, true, DateTimeOffset.UnixEpoch));

        Assert.Equal("relationships.channel_closed", ex.Message);
    }

    [Fact]
    public async Task Read_TeacherWithNo_GetsNoPhone_WhileAnotherTeacherDoes()
    {
        var student = PlatformActorId.New();
        var hidden = PlatformActorId.New();
        var shown = PlatformActorId.New();
        var (read, _, write) = await Arrange(student, hidden, shown);

        await write.HandleAsync(new SetEdgeContactDisclosureCommand(student, hidden, TeacherContactDisclosureKind.Phone, false), CancellationToken.None);

        var forHidden = await read.HandleAsync(new GetStudentContactForTeacherQuery(hidden, student), CancellationToken.None);
        var forShown = await read.HandleAsync(new GetStudentContactForTeacherQuery(shown, student), CancellationToken.None);
        Assert.Null(forHidden.Phone);
        Assert.Equal(Email, forHidden.Email);
        Assert.Equal(Phone, forShown.Phone);
        Assert.Equal(Email, forShown.Email);
    }

    [Fact]
    public async Task Read_AfterTheChannelIsClosed_ShowsNothing_WhateverTheOverrideIs()
    {
        var student = PlatformActorId.New();
        var teacher = PlatformActorId.New();
        var (read, edges, write) = await Arrange(student, teacher);
        await write.HandleAsync(new SetEdgeContactDisclosureCommand(student, teacher, TeacherContactDisclosureKind.Phone, true), CancellationToken.None);

        await new RevokeRelationshipChannelHandler(edges).HandleAsync(new RevokeRelationshipChannelCommand(student, teacher), CancellationToken.None);

        var result = await read.HandleAsync(new GetStudentContactForTeacherQuery(teacher, student), CancellationToken.None);
        Assert.True(result.IsEmpty);
    }

    [Fact]
    public async Task Read_WithoutAnEdge_ShowsNothing()
    {
        var student = PlatformActorId.New();
        var (read, _, _) = await Arrange(student);

        var result = await read.HandleAsync(new GetStudentContactForTeacherQuery(PlatformActorId.New(), student), CancellationToken.None);

        Assert.True(result.IsEmpty);
    }

    [Fact]
    public async Task Write_WithoutAnEdge_Throws()
    {
        var student = PlatformActorId.New();
        var (_, _, write) = await Arrange(student);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            write.HandleAsync(new SetEdgeContactDisclosureCommand(student, PlatformActorId.New(), TeacherContactDisclosureKind.Phone, false), CancellationToken.None));

        Assert.Equal("relationships.edge_not_found", ex.Message);
    }
}
