// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// #7673 (R8, F11) — the profile of a student held the declared disciplines and the city in no export and no erasure.
public sealed class StudentProfileErasureTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private static StudentProfile Declared(PlatformActorId actor)
    {
        var profile = StudentProfile.Provision(actor, "Nina");
        profile.SetDisciplinePreferences(["yoga", "pilates"]);
        profile.SetLocation(new Location("Lviv"));
        return profile;
    }

    [Fact]
    public void Erase_RemovesWhatDescribesThePerson_AndSharesNothing()
    {
        var profile = Declared(PlatformActorId.New());

        profile.Erase(Now);

        Assert.Equal(StudentProfile.ErasedDisplayName, profile.DisplayName);
        Assert.Empty(profile.DisciplinePreferences);
        Assert.Null(profile.Location);
        Assert.False(profile.ShareContactPhone);
        Assert.False(profile.ShareContactEmail);
        Assert.False(profile.ShareContactPhoneWithSpaces);
        Assert.False(profile.ShareContactEmailWithSpaces);
    }

    private static StudentProfile OldWithBothChannelsClosed()
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Nina");
        typeof(StudentProfile).GetProperty(nameof(StudentProfile.CreatedAtUtc))!.SetValue(profile, StudentProfile.ContactOfferCutoffUtc.AddDays(-30));
        profile.SetContactShared(TeacherContactDisclosureKind.Phone, false, Now);
        profile.SetContactShared(TeacherContactDisclosureKind.Email, false, Now);
        return profile;
    }

    // Review of #11290 — a profile made before the cutoff with both teacher channels closed is what the one-time offer sweep picks; Erase closes both channels, so without this the erased account was offered a contact.
    [Fact]
    public void Erase_ClosesTheOneTimeOffer_ForAnAccountThatWasNeverOffered()
    {
        var profile = OldWithBothChannelsClosed();
        Assert.True(profile.IsEligibleForContactOffer);

        profile.Erase(Now);

        Assert.Equal(ContactOfferState.Declined, profile.ContactOffer);
        Assert.False(profile.IsEligibleForContactOffer);
        Assert.False(profile.OfferContactOnce(Now));
    }

    [Fact]
    public void Erase_ExpiresAPendingOffer_SoItsRowCloses()
    {
        var profile = OldWithBothChannelsClosed();
        Assert.True(profile.OfferContactOnce(Now.AddDays(-1)));
        profile.ClearDomainEvents();

        profile.Erase(Now);

        Assert.Equal(ContactOfferState.Declined, profile.ContactOffer);
        Assert.IsType<StudentContactOfferExpired>(Assert.Single(profile.DomainEvents));
    }

    [Fact]
    public void Erase_LeavesAnAnsweredOfferAsItWas()
    {
        var profile = OldWithBothChannelsClosed();
        profile.OfferContactOnce(Now.AddDays(-1));
        profile.DeclineContactOffer(Now.AddHours(-1));
        profile.ClearDomainEvents();

        profile.Erase(Now);

        Assert.Equal(ContactOfferState.Declined, profile.ContactOffer);
        Assert.Empty(profile.DomainEvents);
    }

    [Fact]
    public void Erase_IsIdempotent_AndKeepsTheRowItsEdgesPointAt()
    {
        var profile = Declared(PlatformActorId.New());
        var id = profile.Id;
        var actor = profile.ActorId;

        profile.Erase(Now);
        profile.Erase(Now);

        Assert.Equal(id, profile.Id);
        Assert.Equal(actor, profile.ActorId);
        Assert.Equal(StudentProfile.ErasedDisplayName, profile.DisplayName);
    }

    [Fact]
    public async Task EraseHandler_ErasesTheProfileOfThatActorOnly()
    {
        var mine = PlatformActorId.New();
        var other = PlatformActorId.New();
        var repo = new FakeStudentProfileRepository();
        await repo.AddAsync(Declared(mine), CancellationToken.None);
        await repo.AddAsync(Declared(other), CancellationToken.None);

        var erased = await new EraseStudentProfileHandler(repo).HandleAsync(new EraseStudentProfileCommand(mine), CancellationToken.None);

        Assert.True(erased);
        Assert.True(repo.SaveChangesCalled);
        Assert.Empty((await repo.FindByActorAsync(mine, CancellationToken.None))!.DisciplinePreferences);
        Assert.Equal(["yoga", "pilates"], (await repo.FindByActorAsync(other, CancellationToken.None))!.DisciplinePreferences);
        Assert.Equal("Lviv", (await repo.FindByActorAsync(other, CancellationToken.None))!.Location!.Value.City);
    }

    [Fact]
    public async Task EraseHandler_WithNoProfile_IsNothingToDo()
    {
        var repo = new FakeStudentProfileRepository();

        var erased = await new EraseStudentProfileHandler(repo).HandleAsync(new EraseStudentProfileCommand(PlatformActorId.New()), CancellationToken.None);

        Assert.False(erased);
        Assert.False(repo.SaveChangesCalled);
    }

    [Fact]
    public async Task ExportHandler_ReadsTheProfileOfThatActor_AndNullForSomeoneWithNone()
    {
        var mine = PlatformActorId.New();
        var repo = new FakeStudentProfileRepository();
        await repo.AddAsync(Declared(mine), CancellationToken.None);
        var handler = new ExportStudentProfileHandler(repo);

        var exported = await handler.HandleAsync(new ExportStudentProfileQuery(mine), CancellationToken.None);

        Assert.NotNull(exported);
        Assert.Equal("Nina", exported.DisplayName);
        Assert.Equal(["yoga", "pilates"], exported.DisciplinePreferences);
        Assert.Equal("Lviv", exported.City);
        Assert.Null(await handler.HandleAsync(new ExportStudentProfileQuery(PlatformActorId.New()), CancellationToken.None));
    }
}
