// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.Events;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Domain;

// #12080 (owner, 04.12) — a deleted account's practitioner profile: Deleted at once, everything the person wrote about themselves erased with the name and the photos, the address freed for someone else.
public sealed class PractitionerProfileAccountErasureTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    private static PractitionerProfile Filled()
    {
        var profile = PractitionerProfile.Create(PlatformActorId.New(), "Олена Коваль");
        profile.SetLocation(new Location("Kyiv"));
        profile.SetBio(new PractitionerBio("Вчу хатха-йогу з 2012 року"));
        profile.SetPracticeSince(2012, Now);
        profile.SetDefaultMeetingLink("https://meet.example.com/room-42");
        profile.SetSocialLink(SocialLink.Create(SocialNetwork.Instagram, "olena.yoga"));
        profile.SetAudiences(["audience.beginners"], Now);
        profile.AddDiscipline(new PractitionerDiscipline("Hatha Yoga", "Yoga", DisciplineElement.Earth));
        profile.AddOwnDiscipline("Йога в гамаках", "yoga");
        profile.SetDisciplineDetail("Hatha Yoga", true, 2012, "Сертифікат RYT-200", Now);
        profile.AddGalleryItem(MediaRef.From($"p.{Guid.NewGuid():N}.{Guid.NewGuid():N}"));
        profile.Activate();
        profile.ClearDomainEvents();
        return profile;
    }

    [Fact]
    public void AnActiveProfile_IsDeleted_WithEverythingThePersonWroteAndAnAddressNobodyHas()
    {
        var profile = Filled();
        var slugBefore = profile.Slug;

        profile.EraseForAccountDeletion(Now);

        Assert.Equal(PractitionerStatus.Deleted, profile.Status);
        Assert.True(profile.IsErased);
        Assert.Equal(PractitionerProfile.ErasedDisplayName, profile.DisplayName);
        Assert.NotEqual(slugBefore, profile.Slug);
        Assert.Equal($"deleted-{profile.Id.Value:N}", profile.Slug.Value);
        Assert.Equal((null, null, null, null), (profile.Location, profile.Bio, profile.PracticeSince, profile.DefaultMeetingLink));
        Assert.Empty(profile.SocialLinks);
        Assert.Empty(profile.Audiences);
        Assert.Empty(profile.Disciplines);
        Assert.Empty(profile.Gallery);
        var deleted = Assert.IsType<PractitionerProfileDeleted>(Assert.Single(profile.DomainEvents));
        Assert.Equal(profile.Id, deleted.ProfileId);
    }

    [Fact]
    public void ADraftProfile_IsErasedToo_AndASecondCallChangesNothing()
    {
        var profile = PractitionerProfile.Create(PlatformActorId.New(), "Олена");
        profile.EraseForAccountDeletion(Now);
        profile.ClearDomainEvents();

        profile.EraseForAccountDeletion(Now.AddHours(1));

        Assert.True(profile.IsErased);
        Assert.Empty(profile.DomainEvents);
    }

    [Theory]
    [InlineData("deleted-olena")]
    [InlineData("deleted-0123456789abcdef0123456789abcdef")]
    public void ANewAddress_CannotTakeTheTombstonePrefix(string raw)
    {
        var refused = Assert.Throws<InvalidOperationException>(() => PractitionerSlug.From(raw));

        Assert.Equal("practitioner.slug_reserved", refused.Message);
        Assert.True(PractitionerSlug.IsReserved(raw));
    }

    [Fact]
    public void AProfileNamedDeleted_GetsAnOpaqueAddress_NotATombstone()
    {
        var profile = PractitionerProfile.Create(PlatformActorId.New(), "Deleted Olena");

        Assert.False(PractitionerSlug.IsTombstone(profile.Slug.Value));
        Assert.StartsWith("profile-", profile.Slug.Value, StringComparison.Ordinal);
    }
}
