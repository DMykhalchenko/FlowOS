using FlowOS.Modules.Practitioner.Domain.Mastery;
using FlowOS.Web.Profile;
using Xunit;

namespace FlowOS.Tests.Component;

// #4005 / #4008 / #4018 — the aura's practice axis merges declared-base with the persisted mastery
// counter, never switching between them. The bug this closes: the old code took the occurrence
// distribution WHOLE or the declared set WHOLE, so a single sealed occurrence in ANY discipline made
// every newly declared discipline invisible. #4018 backfilled the counter from pre-#4008 history and
// removed the transitional occurrence-distribution stand-in this merge used to take a third argument for.
public sealed class ProfilePracticeUnitsMergeTests
{
    private const int Base = DisciplineMastery.BaseUnitsOnDeclaration;

    private static IReadOnlyDictionary<string, int> Empty => new Dictionary<string, int>();

    [Fact]
    public void DeclaredDiscipline_GetsBaseWeight_BeforeAnyEvent()
    {
        var merged = ProfileHeroClient.MergePracticeUnits(Empty, ["Pilates"]);

        Assert.Equal(Base, merged["Pilates"]);
    }

    [Fact]
    public void MasteryUnits_SupplyMagnitudeForADeclaredDiscipline()
    {
        var mastery = new Dictionary<string, int> { ["Pilates"] = Base + 99 };

        var merged = ProfileHeroClient.MergePracticeUnits(mastery, ["Pilates"]);

        Assert.Equal(Base + 99, merged["Pilates"]);
    }

    // The counter is role-BLIND (every Present participant is credited) but it is merged into a
    // role-SCOPED declared set, so it may only supply MAGNITUDE for a discipline the surface already
    // shows — never a discipline of its own. Otherwise a yoga teacher who attends pilates as a student
    // would show pilates on the hero that is supposed to say what they TEACH.
    [Fact]
    public void MasteryDoesNotIntroduceADisciplineTheSurfaceHasNoReasonToShow()
    {
        var mastery = new Dictionary<string, int> { ["Yin"] = Base + 3 };

        var merged = ProfileHeroClient.MergePracticeUnits(mastery, ["Pilates"]);

        Assert.False(merged.ContainsKey("Yin"));
        Assert.Equal(Base, merged["Pilates"]);
    }

    // A discipline declared by mistake and then removed must leave the aura, even though the counter has
    // no removal path by design (mastery is height reached) and even if it was genuinely practised —
    // there is no occurrence-distribution source left to keep it alive once the declaration is gone.
    [Fact]
    public void RemovedDeclaration_DropsOutOfTheAura_EvenIfItWasPractised()
    {
        var mastery = new Dictionary<string, int> { ["Boxing"] = Base + 12 };

        var merged = ProfileHeroClient.MergePracticeUnits(mastery, ["Pilates"]);

        Assert.False(merged.ContainsKey("Boxing"));
    }

    [Fact]
    public void DisciplineNames_AreMergedCaseInsensitively()
    {
        var mastery = new Dictionary<string, int> { ["pilates"] = Base + 7 };

        var merged = ProfileHeroClient.MergePracticeUnits(mastery, ["Pilates"]);

        Assert.Single(merged);
        Assert.Equal(Base + 7, merged.Single().Value);
    }

    [Fact]
    public void BlankDisciplineNames_ContributeNothing()
    {
        var merged = ProfileHeroClient.MergePracticeUnits(Empty, ["", "   "]);

        Assert.Empty(merged);
    }

    [Fact]
    public void NoSources_YieldsAnEmptyMerge()
    {
        Assert.Empty(ProfileHeroClient.MergePracticeUnits(Empty, []));
    }
}
