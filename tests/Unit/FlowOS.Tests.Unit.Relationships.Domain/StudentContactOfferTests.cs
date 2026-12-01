using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// DEC-422 item 7 (D52-V4, D52-X7b, #11042) — the one-time offer to show the contact to teachers, and the audience-by-audience switches. The eligible set is the profiles created BEFORE the DEC-391 migration whose channels FOR
// TEACHERS are both closed; the spaces' flags are not part of it (measured on production 2026-11-23: 27 of 28 old profiles had teachers closed and the spaces' phone at its default).
public sealed class StudentContactOfferTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 9, 0, 0, TimeSpan.Zero);

    // A profile as it was before the DEC-391 migration: created earlier, teachers closed, the spaces' phone at its default (on).
    private static StudentProfile Old(bool teacherPhone = false, bool teacherEmail = false, DateTimeOffset? createdAt = null)
    {
        var profile = StudentProfile.Provision(PlatformActorId.New(), "Марія");
        typeof(StudentProfile).GetProperty(nameof(StudentProfile.CreatedAtUtc))!.SetValue(profile, createdAt ?? StudentProfile.ContactOfferCutoffUtc.AddDays(-30));
        profile.SetContactShared(TeacherContactDisclosureKind.Phone, teacherPhone, Now);
        profile.SetContactShared(TeacherContactDisclosureKind.Email, teacherEmail, Now);
        profile.ClearDomainEvents();
        return profile;
    }

    [Fact]
    public void AnOldProfileClosedToTeachers_IsOfferedOnce_AndTheSpacesFlagsAreNotPartOfIt()
    {
        var profile = Old();
        Assert.True(profile.ShareContactPhoneWithSpaces);

        Assert.True(profile.IsEligibleForContactOffer);
        Assert.True(profile.OfferContactOnce(Now));

        Assert.Equal(ContactOfferState.Pending, profile.ContactOffer);
        var made = Assert.IsType<StudentContactOfferMade>(Assert.Single(profile.DomainEvents));
        Assert.Equal(profile.ActorId, made.ActorId);
        Assert.Equal(profile.Id, made.ProfileId);
    }

    [Fact]
    public void ASecondOffer_DoesNothing()
    {
        var profile = Old();
        profile.OfferContactOnce(Now);
        profile.ClearDomainEvents();

        Assert.False(profile.OfferContactOnce(Now.AddDays(30)));
        Assert.Empty(profile.DomainEvents);
    }

    [Fact]
    public void ANewProfile_AProfileThatShowsAChannelToTeachers_AndASuspendedOne_AreNotOffered()
    {
        Assert.False(StudentProfile.Provision(PlatformActorId.New(), "Нова").OfferContactOnce(Now));
        Assert.False(Old(teacherPhone: true).OfferContactOnce(Now));
        Assert.False(Old(teacherEmail: true).OfferContactOnce(Now));

        var suspended = Old();
        suspended.Suspend("test");
        Assert.False(suspended.OfferContactOnce(Now));
    }

    [Fact]
    public void TheCutoffIsTheDec391Migration_ExactlyAtItIsNotOld()
    {
        Assert.True(Old(createdAt: StudentProfile.ContactOfferCutoffUtc.AddSeconds(-1)).IsEligibleForContactOffer);
        Assert.False(Old(createdAt: StudentProfile.ContactOfferCutoffUtc).IsEligibleForContactOffer);
    }

    [Fact]
    public void NotNow_ClosesTheOfferForGood()
    {
        var profile = Old();
        profile.OfferContactOnce(Now);
        profile.ClearDomainEvents();

        profile.DeclineContactOffer(Now);

        Assert.Equal(ContactOfferState.Declined, profile.ContactOffer);
        Assert.IsType<StudentContactOfferDeclined>(Assert.Single(profile.DomainEvents));
        Assert.False(profile.OfferContactOnce(Now.AddDays(90)));
        Assert.Equal("relationships.contact_offer_not_pending", Assert.Throws<InvalidOperationException>(() => profile.DeclineContactOffer(Now)).Message);
    }

    [Fact]
    public void Show_TurnsOnTheChosenChannelsForTeachersOnly_AndLeavesTheSpacesFlagsAlone()
    {
        var profile = Old();
        profile.SetContactSharedWithSpaces(TeacherContactDisclosureKind.Email, true, Now);
        profile.SetContactSharedWithSpaces(TeacherContactDisclosureKind.Phone, false, Now);
        profile.OfferContactOnce(Now);
        profile.ClearDomainEvents();

        profile.AcceptContactOffer(phone: true, email: false, Now);

        Assert.Equal(ContactOfferState.Opened, profile.ContactOffer);
        Assert.True(profile.ShareContactPhone);
        Assert.False(profile.ShareContactEmail);
        Assert.False(profile.ShareContactPhoneWithSpaces);
        Assert.True(profile.ShareContactEmailWithSpaces);
        var opened = Assert.IsType<StudentContactOfferOpened>(Assert.Single(profile.DomainEvents));
        Assert.True(opened.OpensPhone);
        Assert.False(opened.OpensEmail);
    }

    [Fact]
    public void Show_NeedsAChannel_AndAnAnsweredOfferCannotBeAnsweredAgain()
    {
        var profile = Old();
        profile.OfferContactOnce(Now);

        Assert.Equal("relationships.contact_ask_channel_required", Assert.Throws<InvalidOperationException>(() => profile.AcceptContactOffer(false, false, Now)).Message);
        Assert.Equal(ContactOfferState.Pending, profile.ContactOffer);

        profile.AcceptContactOffer(true, true, Now);
        Assert.Equal("relationships.contact_offer_not_pending", Assert.Throws<InvalidOperationException>(() => profile.AcceptContactOffer(true, true, Now)).Message);
    }

    [Fact]
    public void ANeverOfferedProfile_CannotAnswer()
    {
        var profile = Old();

        Assert.Equal("relationships.contact_offer_not_pending", Assert.Throws<InvalidOperationException>(() => profile.DeclineContactOffer(Now)).Message);
        Assert.Equal("relationships.contact_offer_not_pending", Assert.Throws<InvalidOperationException>(() => profile.AcceptContactOffer(true, false, Now)).Message);
    }

    // D52-X7b: the spaces' switch writes the spaces' flag only, and says so in its event.
    [Fact]
    public void TheSpacesSwitch_WritesTheSpacesFlagOnly_AndRaisesItsOwnEvent()
    {
        var profile = Old();

        profile.SetContactSharedWithSpaces(TeacherContactDisclosureKind.Phone, false, Now);

        Assert.False(profile.ShareContactPhoneWithSpaces);
        Assert.False(profile.ShareContactPhone);
        var set = Assert.IsType<StudentContactSharingSet>(Assert.Single(profile.DomainEvents));
        Assert.True(set.ForSpaces);
        Assert.False(set.Shared);

        profile.ClearDomainEvents();
        profile.SetContactSharedWithSpaces(TeacherContactDisclosureKind.Phone, false, Now);
        Assert.Empty(profile.DomainEvents);
    }

    [Fact]
    public async Task TheSweep_OffersEveryEligibleProfile_AndOnlyThem_AndSavesOnce()
    {
        var repo = new FakeStudentProfileRepository();
        var eligible = Old();
        var open = Old(teacherPhone: true);
        var fresh = StudentProfile.Provision(PlatformActorId.New(), "Нова");
        foreach (var profile in new[] { eligible, open, fresh })
            await repo.AddAsync(profile, default);

        var offered = await new OfferContactOnceHandler(repo).HandleAsync(new OfferContactOnceCommand(Now), default);

        Assert.Equal(1, offered);
        Assert.Equal(ContactOfferState.Pending, eligible.ContactOffer);
        Assert.Null(open.ContactOffer);
        Assert.Null(fresh.ContactOffer);
        Assert.Equal(0, await new OfferContactOnceHandler(repo).HandleAsync(new OfferContactOnceCommand(Now), default));
    }

    [Fact]
    public async Task TheCommand_ChoosesTheAudience_ForTheSwitch()
    {
        var repo = new FakeStudentProfileRepository();
        var profile = Old();
        await repo.AddAsync(profile, default);
        var handler = new SetStudentContactSharingHandler(repo);

        await handler.HandleAsync(new SetStudentContactSharingCommand(profile.ActorId, TeacherContactDisclosureKind.Phone, true, ContactAudience.Teachers), default);
        Assert.True(profile.ShareContactPhone);

        await handler.HandleAsync(new SetStudentContactSharingCommand(profile.ActorId, TeacherContactDisclosureKind.Phone, false, ContactAudience.Spaces), default);
        Assert.False(profile.ShareContactPhoneWithSpaces);
        Assert.True(profile.ShareContactPhone);
    }

    // D52-X7c (owner, 2026-11-23): an offer nobody answered in thirty days lapses and counts as declined — never made again.
    [Fact]
    public void AnOfferNobodyAnswered_LapsesAfterThirtyDays_CountsAsDeclined_AndIsNeverMadeAgain()
    {
        var profile = Old();
        profile.OfferContactOnce(Now);
        profile.ClearDomainEvents();

        Assert.False(profile.IsContactOfferDue(Now + StudentProfile.ContactOfferExpiresAfter - TimeSpan.FromMinutes(1)));
        Assert.True(profile.IsContactOfferDue(Now + StudentProfile.ContactOfferExpiresAfter));

        profile.ExpireContactOffer(Now + StudentProfile.ContactOfferExpiresAfter);

        Assert.Equal(ContactOfferState.Declined, profile.ContactOffer);
        Assert.IsType<StudentContactOfferExpired>(Assert.Single(profile.DomainEvents));
        Assert.False(profile.OfferContactOnce(Now.AddDays(365)));
        Assert.Equal("relationships.contact_offer_not_pending", Assert.Throws<InvalidOperationException>(() => profile.AcceptContactOffer(true, false, Now)).Message);
    }

    [Fact]
    public void AnAnsweredOffer_IsNeverDue_AndNeverExpires()
    {
        var shown = Old();
        shown.OfferContactOnce(Now);
        shown.AcceptContactOffer(true, false, Now.AddDays(1));
        var declined = Old();
        declined.OfferContactOnce(Now);
        declined.DeclineContactOffer(Now.AddDays(1));

        Assert.False(shown.IsContactOfferDue(Now.AddDays(90)));
        Assert.False(declined.IsContactOfferDue(Now.AddDays(90)));
        Assert.Equal("relationships.contact_offer_not_pending", Assert.Throws<InvalidOperationException>(() => shown.ExpireContactOffer(Now.AddDays(90))).Message);
    }

    [Fact]
    public async Task TheExpirySweep_LapsesOnlyTheDueOffers_AndSavesOnce()
    {
        var repo = new FakeStudentProfileRepository();
        var due = Old();
        var young = Old();
        var never = Old();
        due.OfferContactOnce(Now);
        young.OfferContactOnce(Now.AddDays(20));
        foreach (var profile in new[] { due, young, never })
            await repo.AddAsync(profile, default);

        var expired = await new ExpireContactOffersHandler(repo).HandleAsync(new ExpireContactOffersCommand(Now.AddDays(30)), default);

        Assert.Equal(1, expired);
        Assert.Equal(ContactOfferState.Declined, due.ContactOffer);
        Assert.Equal(ContactOfferState.Pending, young.ContactOffer);
        Assert.Null(never.ContactOffer);
        Assert.Equal(0, await new ExpireContactOffersHandler(repo).HandleAsync(new ExpireContactOffersCommand(Now.AddDays(30)), default));
    }
}
