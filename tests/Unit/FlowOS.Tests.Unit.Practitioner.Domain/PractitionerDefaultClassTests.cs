// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Domain;

// #6957 / DEC-165 — the format and room link the teacher's create form opens with.
public sealed class PractitionerDefaultClassTests
{
    private const string Room = "https://meet.example.com/room-42";

    private static PractitionerProfile MakeProfile() =>
        PractitionerProfile.Create(new PlatformActorId(Guid.NewGuid()), "Test Teacher");

    [Fact]
    public void NewProfile_HasNoDefaults()
    {
        var profile = MakeProfile();

        Assert.Null(profile.DefaultClassFormat);
        Assert.Null(profile.DefaultMeetingLink);
    }

    [Fact]
    public void SetDefaultClassFormat_StoresAndClears()
    {
        var profile = MakeProfile();

        profile.SetDefaultClassFormat(ClassFormat.Online);
        Assert.Equal(ClassFormat.Online, profile.DefaultClassFormat);

        profile.SetDefaultClassFormat(null);
        Assert.Null(profile.DefaultClassFormat);
    }

    [Fact]
    public void SetDefaultMeetingLink_StoresTheValidatedLink()
    {
        var profile = MakeProfile();

        profile.SetDefaultMeetingLink("  " + Room + " ");

        Assert.Equal(Room, profile.DefaultMeetingLink);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void SetDefaultMeetingLink_BlankClears(string? blank)
    {
        var profile = MakeProfile();
        profile.SetDefaultMeetingLink(Room);

        profile.SetDefaultMeetingLink(blank);

        Assert.Null(profile.DefaultMeetingLink);
    }

    [Theory]
    [InlineData("http://meet.example.com/room")]
    [InlineData("https://127.0.0.1/room")]
    [InlineData("https://user:pw@meet.example.com/room")]
    [InlineData("not a link")]
    public void SetDefaultMeetingLink_RefusesWhatTheSlotRefuses(string link)
    {
        var profile = MakeProfile();

        var ex = Assert.Throws<InvalidOperationException>(() => profile.SetDefaultMeetingLink(link));

        Assert.Equal("schedule.meeting_link_invalid", ex.Message);
        Assert.Null(profile.DefaultMeetingLink);
    }

    [Fact]
    public void SetDefaultMeetingLink_AloneIsAllowedWithoutAFormat()
    {
        var profile = MakeProfile();

        profile.SetDefaultMeetingLink(Room);

        Assert.Null(profile.DefaultClassFormat);
        Assert.Equal(Room, profile.DefaultMeetingLink);
    }

    [Fact]
    public void Setters_OnDeletedProfile_Throw()
    {
        var profile = MakeProfile();
        profile.Delete();

        Assert.Throws<InvalidOperationException>(() => profile.SetDefaultClassFormat(ClassFormat.Online));
        Assert.Throws<InvalidOperationException>(() => profile.SetDefaultMeetingLink(Room));
    }

    [Fact]
    public void ChangingTheDefaults_RaisesNoDomainEvent()
    {
        var profile = MakeProfile();
        profile.ClearDomainEvents();

        profile.SetDefaultClassFormat(ClassFormat.Online);
        profile.SetDefaultMeetingLink(Room);

        Assert.Empty(profile.DomainEvents);
    }
}
