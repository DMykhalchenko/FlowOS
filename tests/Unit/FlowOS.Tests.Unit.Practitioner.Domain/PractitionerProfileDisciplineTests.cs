using FlowOS.BuildingBlocks.Domain.Platform;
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
}
