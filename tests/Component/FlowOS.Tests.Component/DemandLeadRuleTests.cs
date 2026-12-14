// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Relationships;

namespace FlowOS.Tests.Component;

public sealed class DemandLeadRuleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Maria = Guid.NewGuid();
    private static readonly Guid Olena = Guid.NewGuid();

    private static string? Family(string key) => key.ToLowerInvariant() switch
    {
        "yoga" or "hatha" or "iyengar" => "yoga",
        "pilates" => "pilates-barre",
        _ => null,
    };

    private static DemandLeadClass Class(string discipline, int daysFromNow, Guid? leader = null, string name = "Марія")
        => new(discipline, Now.AddDays(daysFromNow), leader ?? Maria, name);

    [Fact]
    public void ASlotOfTheFamilyCoversANarrowerInterest()
    {
        var lead = DemandLeadRule.Resolve("Hatha", [Class("Yoga", 2)], Now, Family);

        Assert.False(lead.NobodyLeads);
        var leader = Assert.Single(lead.Leaders);
        Assert.Equal("Марія", leader.Name);
        Assert.Equal(["Yoga"], leader.Disciplines);
        Assert.Null(lead.LastClassUtc);
    }

    [Fact]
    public void ANarrowSlotCoversTheFamilyInterest()
    {
        var lead = DemandLeadRule.Resolve("Yoga", [Class("Hatha", 2)], Now, Family);

        Assert.False(lead.NobodyLeads);
    }

    [Fact]
    public void ADisciplineOfAnotherFamilyDoesNotCover()
    {
        var lead = DemandLeadRule.Resolve("Hatha", [Class("Pilates", 2)], Now, Family);

        Assert.True(lead.NobodyLeads);
    }

    [Fact]
    public void TheKeysAreComparedWithoutCaseAndTheNameIsNeverUsed()
    {
        Assert.False(DemandLeadRule.Resolve("hatha", [Class("HATHA", 1)], Now, _ => null).NobodyLeads);
        Assert.True(DemandLeadRule.Resolve("Хатха", [Class("Hatha", 1)], Now, _ => null).NobodyLeads);
    }

    [Fact]
    public void AVisitingPractitionersSlotCountsAndItsLeaderIsTheOwner()
    {
        var owner = Guid.NewGuid();

        var lead = DemandLeadRule.Resolve("Hatha", [Class("Yoga", 3, owner, "Гостя")], Now, Family);

        Assert.Equal("Гостя", Assert.Single(lead.Leaders).Name);
    }

    [Fact]
    public void LeadersAreNamedOnceWithEveryDisciplineTheyLeadHere()
    {
        var lead = DemandLeadRule.Resolve("Yoga", [Class("Yoga", 1), Class("Hatha", 2), Class("Hatha", 3, Olena, "Олена")], Now, Family);

        Assert.Equal(2, lead.Leaders.Count);
        Assert.Equal(["Yoga", "Hatha"], lead.Leaders.Single(l => l.Name == "Марія").Disciplines);
    }

    [Fact]
    public void OnlyPastClassesInsideEightWeeksCountAndSayWhenTheLastOneWas()
    {
        var lead = DemandLeadRule.Resolve("Hatha", [Class("Yoga", -11), Class("Yoga", -30)], Now, Family);

        Assert.False(lead.NobodyLeads);
        Assert.Equal(Now.AddDays(-11), lead.LastClassUtc);
    }

    [Fact]
    public void AFutureClassHidesThePastOnes()
    {
        var lead = DemandLeadRule.Resolve("Hatha", [Class("Yoga", -11), Class("Yoga", 4, Olena, "Олена")], Now, Family);

        Assert.Equal("Олена", Assert.Single(lead.Leaders).Name);
        Assert.Null(lead.LastClassUtc);
    }

    [Fact]
    public void AClassOlderThanEightWeeksDoesNotCount()
    {
        var lead = DemandLeadRule.Resolve("Hatha", [Class("Yoga", -57)], Now, Family);

        Assert.True(lead.NobodyLeads);
    }

    [Fact]
    public void AClassWithNoDisciplineCoversNothing()
    {
        var lead = DemandLeadRule.Resolve("Hatha", [new DemandLeadClass(null, Now.AddDays(1), Maria, "Марія")], Now, Family);

        Assert.True(lead.NobodyLeads);
    }

    // The real catalogue: only a family covers, so two disciplines of one direction without a family do not cover each other.
    [Theory]
    [InlineData("Painting", "Pottery")]
    [InlineData("Piano", "Guitar")]
    public void TwoFamilylessDisciplinesOfOneDirectionDoNotCoverEachOther(string interest, string slot)
    {
        var path = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(path.FullName, "config", "disciplines", "taxonomy.json")))
            path = path.Parent!;
        var catalogue = FlowOS.Modules.Platform.Infrastructure.Catalogue.JsonCatalogueReader.FromJson([File.ReadAllText(Path.Combine(path.FullName, "config", "disciplines", "taxonomy.json"))]);

        var lead = DemandLeadRule.Resolve(interest, [Class(slot, 2)], Now, key => DemandLeadRule.FamilyOf(catalogue, key));

        Assert.True(lead.NobodyLeads);
    }

    [Fact]
    public void InTheRealCatalogueHathaAndYogaShareAFamily()
    {
        var path = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(path.FullName, "config", "disciplines", "taxonomy.json")))
            path = path.Parent!;
        var catalogue = FlowOS.Modules.Platform.Infrastructure.Catalogue.JsonCatalogueReader.FromJson([File.ReadAllText(Path.Combine(path.FullName, "config", "disciplines", "taxonomy.json"))]);

        Assert.False(DemandLeadRule.Resolve("Hatha", [Class("Yoga", 2)], Now, key => DemandLeadRule.FamilyOf(catalogue, key)).NobodyLeads);
    }
}
