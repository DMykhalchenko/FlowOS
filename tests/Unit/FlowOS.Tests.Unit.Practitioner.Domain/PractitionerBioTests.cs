using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.Events;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Domain;

// #2773 — the practitioner's self-declared «Про себе» bio. Mirrors the Location value-object + aggregate
// contract: non-empty, length-bounded, set/cleared through the aggregate, guarded on a deleted profile.
public sealed class PractitionerBioTests
{
    private static PractitionerProfile MakeProfile() =>
        PractitionerProfile.Create(new PlatformActorId(Guid.NewGuid()), "Test Teacher");

    [Fact]
    public void Bio_Blank_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new PractitionerBio("   "));
        Assert.Equal("practitioner.bio_required", ex.Message);
    }

    [Fact]
    public void Bio_TooLong_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => new PractitionerBio(new string('x', PractitionerBio.MaxLength + 1)));
        Assert.Equal("practitioner.bio_too_long", ex.Message);
    }

    [Fact]
    public void Bio_AtMaxLength_IsAccepted()
    {
        var bio = new PractitionerBio(new string('x', PractitionerBio.MaxLength));
        Assert.Equal(PractitionerBio.MaxLength, bio.Text.Length);
    }

    [Fact]
    public void Bio_Trims()
    {
        var bio = new PractitionerBio("  I teach Hatha in the mornings.  ");
        Assert.Equal("I teach Hatha in the mornings.", bio.Text);
    }

    [Fact]
    public void SetBio_SetsValueAndRaisesEventOnce()
    {
        var profile = MakeProfile();
        profile.SetBio(new PractitionerBio("Ten years of Vinyasa."));

        Assert.Equal("Ten years of Vinyasa.", profile.Bio!.Value.Text);
        Assert.Single(profile.DomainEvents.OfType<PractitionerBioSet>());
    }

    [Fact]
    public void ClearBio_ResetsToNull()
    {
        var profile = MakeProfile();
        profile.SetBio(new PractitionerBio("Ten years of Vinyasa."));
        profile.ClearBio();
        Assert.Null(profile.Bio);
    }

    [Fact]
    public void SetBio_OnDeletedProfile_Throws()
    {
        var profile = MakeProfile();
        profile.Delete();
        var ex = Assert.Throws<InvalidOperationException>(() => profile.SetBio(new PractitionerBio("hi")));
        Assert.Equal("practitioner.profile_deleted", ex.Message);
    }
}
