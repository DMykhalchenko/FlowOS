using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using Xunit;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Practitioner.Domain;

public sealed class PractitionerProfileDisciplineTests
{
    private static PractitionerProfile MakeProfile() =>
        PractitionerProfile.Create(new PlatformActorId(Guid.NewGuid()), "Test Teacher");

    private static PractitionerDiscipline Hatha =>
        new("Hatha", "Earth", DisciplineElement.Earth);

    [Fact]
    public void SetDisciplines_ThrowsForEmptyList()
    {
        var profile = MakeProfile();
        var ex = Assert.Throws<InvalidOperationException>(() => profile.SetDisciplines([]));
        Assert.Equal("practitioner.at_least_one_discipline_required", ex.Message);
    }

    [Fact]
    public void SetDisciplines_ReplacesPreviousDisciplines()
    {
        var profile = MakeProfile();
        profile.AddDiscipline(Hatha);
        var vinyasa = new PractitionerDiscipline("Vinyasa", "Wood", DisciplineElement.Wood);
        profile.SetDisciplines([vinyasa]);
        Assert.Single(profile.Disciplines);
        Assert.Equal("Vinyasa", profile.Disciplines.First().Name);
    }

    [Fact]
    public void Activate_ThrowsWithZeroDisciplines()
    {
        var profile = MakeProfile();
        var ex = Assert.Throws<InvalidOperationException>(profile.Activate);
        Assert.Equal("practitioner.at_least_one_discipline_required", ex.Message);
    }

    [Fact]
    public void RemoveDiscipline_ThrowsWhenActiveAndOnlyOneDiscipline()
    {
        var profile = MakeProfile();
        profile.AddDiscipline(Hatha);
        profile.Activate();
        var ex = Assert.Throws<InvalidOperationException>(() => profile.RemoveDiscipline("Hatha"));
        Assert.Equal("practitioner.cannot_remove_last_discipline_while_active", ex.Message);
    }

    private static PractitionerDiscipline Named(string name) => new(name, "Earth", DisciplineElement.Earth);

    private static readonly DateTimeOffset Now = new(2026, 11, 5, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void SetDisciplineDetail_StoresMainYearAndCredential()
    {
        var profile = MakeProfile();
        profile.AddDiscipline(Hatha);

        profile.SetDisciplineDetail("hatha", true, 2012, "  RYT 500  ", Now);

        var d = Assert.Single(profile.Disciplines);
        Assert.True(d.IsMain);
        Assert.Equal(2012, d.SinceYear);
        Assert.Equal("RYT 500", d.Credential);
    }

    [Fact]
    public void SetDisciplineDetail_ForAnUnchosenDiscipline_Throws()
    {
        var profile = MakeProfile();
        profile.AddDiscipline(Hatha);

        var ex = Assert.Throws<InvalidOperationException>(() => profile.SetDisciplineDetail("Vinyasa", true, null, null, Now));
        Assert.Equal("practitioner.discipline_not_found", ex.Message);
    }

    [Fact]
    public void AFourthMainDiscipline_IsRefused_ButUnstarringOneFreesASlot()
    {
        var profile = MakeProfile();
        foreach (var n in new[] { "A", "B", "C", "D" })
            profile.AddDiscipline(Named(n));
        foreach (var n in new[] { "A", "B", "C" })
            profile.SetDisciplineDetail(n, true, null, null, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => profile.SetDisciplineDetail("D", true, null, null, Now));
        Assert.Equal("practitioner.too_many_main_disciplines", ex.Message);

        profile.SetDisciplineDetail("A", false, null, null, Now);
        profile.SetDisciplineDetail("D", true, null, null, Now);
        Assert.Equal(3, profile.Disciplines.Count(d => d.IsMain));
    }

    [Fact]
    public void TheStartYear_CannotBeInTheFuture_NorBeforeTheEarliestYear()
    {
        var profile = MakeProfile();
        profile.AddDiscipline(Hatha);

        Assert.Equal("practitioner.discipline_since_year_in_future",
            Assert.Throws<InvalidOperationException>(() => profile.SetDisciplineDetail("Hatha", false, 2027, null, Now)).Message);
        Assert.Equal("practitioner.discipline_since_year_too_early",
            Assert.Throws<InvalidOperationException>(() => profile.SetDisciplineDetail("Hatha", false, 1200, null, Now)).Message);
        profile.SetDisciplineDetail("Hatha", false, 2026, null, Now);
    }

    [Fact]
    public void ACredentialOver300Characters_IsRefused_AndABlankOneIsCleared()
    {
        var profile = MakeProfile();
        profile.AddDiscipline(Hatha);

        Assert.Equal("practitioner.discipline_credential_too_long",
            Assert.Throws<InvalidOperationException>(() => profile.SetDisciplineDetail("Hatha", false, null, new string('x', 301), Now)).Message);
        profile.SetDisciplineDetail("Hatha", false, null, "   ", Now);
        Assert.Null(profile.Disciplines.Single().Credential);
    }

    [Fact]
    public void SetDisciplines_KeepsTheDetailOfADisciplineThatStays_AndDropsItWithTheDiscipline()
    {
        var profile = MakeProfile();
        profile.AddDiscipline(Hatha);
        profile.AddDiscipline(Named("Vinyasa"));
        profile.SetDisciplineDetail("Hatha", true, 2012, "RYT 500", Now);

        profile.SetDisciplines([Named("Hatha"), Named("Yin")]);

        var hatha = profile.Disciplines.Single(d => d.Name == "Hatha");
        Assert.True(hatha.IsMain);
        Assert.Equal(2012, hatha.SinceYear);
        Assert.Equal("RYT 500", hatha.Credential);
        Assert.False(profile.Disciplines.Single(d => d.Name == "Yin").HasDetail);
    }

    [Fact]
    public void TheEvents_NeverCarryTheCredentialText()
    {
        var profile = MakeProfile();
        profile.AddDiscipline(Hatha);
        profile.SetDisciplineDetail("Hatha", true, 2012, "RYT 500", Now);
        profile.SetDisciplines([Named("Hatha")]);

        var added = profile.DomainEvents.OfType<FlowOS.Modules.Practitioner.Domain.Events.DisciplineAdded>().Last();
        Assert.Null(added.Discipline.Credential);
        Assert.True(added.Discipline.IsMain);
        var detail = profile.DomainEvents.OfType<FlowOS.Modules.Practitioner.Domain.Events.PractitionerDisciplineDetailSet>().Single();
        Assert.True(detail.HasCredential);
    }

    [Fact]
    public void AddDiscipline_RefusesTheSameNameInAnotherCase()
    {
        var profile = MakeProfile();
        profile.AddDiscipline(Hatha);

        var ex = Assert.Throws<InvalidOperationException>(() => profile.AddDiscipline(Named("HATHA")));
        Assert.Equal("practitioner.discipline_already_added", ex.Message);
    }

    [Fact]
    public void SetAudiences_StoresTheNeutralOnes_InTheCatalogueOrder_AndEmptyClears()
    {
        var profile = MakeProfile();

        profile.SetAudiences(["audience.children", "audience.beginners", "audience.children"], Now);
        Assert.Equal(["audience.beginners", "audience.children"], profile.Audiences);

        profile.SetAudiences([], Now);
        Assert.Empty(profile.Audiences);
    }

    [Theory]
    [InlineData("audience.veterans")]
    [InlineData("audience.military-families")]
    [InlineData("audience.displaced")]
    [InlineData("audience.post-injury")]
    public void TheSensitiveAudiences_AreRefusedUntilThePrivacyReview(string key)
    {
        var profile = MakeProfile();

        var ex = Assert.Throws<InvalidOperationException>(() => profile.SetAudiences([key], Now));
        Assert.Equal("practitioner.audience_not_yet_available", ex.Message);
        Assert.Empty(profile.Audiences);
    }

    [Theory]
    [InlineData("audience.veterans")]
    [InlineData("audience.military-families")]
    [InlineData("audience.displaced")]
    [InlineData("audience.post-injury")]
    public void TheSensitiveAudiences_AreWritten_WhenTheRuleIsOn_InTheCataloguesOrder(string key)
    {
        var profile = MakeProfile();

        profile.SetAudiences([key, "audience.beginners"], Now, allowSensitive: true);

        Assert.Equal(["audience.beginners", key], profile.Audiences);
    }

    [Fact]
    public void AnAudienceThatIsConfidentialByDefault_IsAKnownOne_AndPostInjuryIsNot()
    {
        Assert.All(AudienceCatalogue.ConfidentialByDefault, k => Assert.Contains(k, AudienceCatalogue.All));
        Assert.Equal(["audience.veterans", "audience.military-families", "audience.displaced", "audience.pregnant"], AudienceCatalogue.ConfidentialByDefault);
        Assert.DoesNotContain("audience.post-injury", AudienceCatalogue.ConfidentialByDefault);
    }

    [Fact]
    public void AnUnknownAudience_IsRefused_AndADisciplineKeyIsNotOne()
    {
        var profile = MakeProfile();

        Assert.Equal("practitioner.audience_unknown",
            Assert.Throws<InvalidOperationException>(() => profile.SetAudiences(["Hatha"], Now)).Message);
    }

    [Fact]
    public void TheAudiencesEvent_CarriesTheKeys_AndTheyAreNotDisciplines()
    {
        var profile = MakeProfile();
        profile.AddDiscipline(Hatha);

        profile.SetAudiences(["audience.pregnant"], Now);

        var set = profile.DomainEvents.OfType<FlowOS.Modules.Practitioner.Domain.Events.PractitionerAudiencesSet>().Single();
        Assert.Equal(["audience.pregnant"], set.AudienceKeys);
        Assert.Single(profile.Disciplines);
    }
}
