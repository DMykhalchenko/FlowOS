using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Domain;

// #9974 — the one predicate every public surface asks before it links to or lists a profile.
public sealed class PractitionerProfileLinkableTests
{
    [Fact]
    public void IsLinkable_AnActiveProfileWithANormalSlug() =>
        Assert.True(Profile("anna-yoga", activate: true).IsLinkable);

    [Theory]
    [InlineData("380501234567")]
    [InlineData("38-050-123-45-67")]
    [InlineData("0501234567")]
    public void IsLinkable_IsFalse_ForAnActiveProfileWhoseSlugIsShapedLikeAPhoneNumber(string stored) =>
        Assert.False(Profile(stored, activate: true).IsLinkable);

    [Fact]
    public void IsLinkable_IsFalse_ForADraftProfile() =>
        Assert.False(Profile("anna-yoga", activate: false).IsLinkable);

    [Fact]
    public void IsLinkable_IsFalse_ForASuspendedProfile()
    {
        var profile = Profile("anna-yoga", activate: true);
        profile.Suspend("test");

        Assert.False(profile.IsLinkable);
    }

    // Stored, not From: the phone rule refuses a NEW slug (#6937), and rows written before it are what this predicate exists for.
    private static PractitionerProfile Profile(string storedSlug, bool activate)
    {
        var profile = PractitionerProfile.Create(PlatformActorId.New(), "Anna");
        profile.SetSlug(PractitionerSlug.FromStored(storedSlug));
        if (activate)
        {
            profile.AddDiscipline(new PractitionerDiscipline("Yoga", "Movement", DisciplineElement.Water));
            profile.Activate();
        }

        return profile;
    }
}
