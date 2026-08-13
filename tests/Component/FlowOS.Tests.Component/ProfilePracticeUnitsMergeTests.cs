using FlowOS.Modules.Practitioner.Domain.Mastery;
using FlowOS.Web.Profile;
using Xunit;

namespace FlowOS.Tests.Component;

// #4005 / #4008 — the aura's practice axis merges three sources instead of switching between them.
// The bug this closes: the old code took the occurrence distribution WHOLE or the declared set WHOLE,
// so a single sealed occurrence in ANY discipline made every newly declared discipline invisible.
public sealed class ProfilePracticeUnitsMergeTests
{
    private const int Base = DisciplineMastery.BaseUnitsOnDeclaration;

    private static IReadOnlyDictionary<string, int> Empty => new Dictionary<string, int>();

    [Fact]
    public void DeclaredDiscipline_GetsBaseWeight_BeforeAnyEvent()
    {
        var merged = ProfileHeroClient.MergePracticeUnits(Empty, Empty, ["Pilates"]);

        Assert.Equal(Base, merged["Pilates"]);
    }

    // The regression #4005 describes, asserted directly.
    [Fact]
    public void NewlyDeclaredDiscipline_IsNotStarvedByAnotherDisciplineHavingOccurrences()
    {
        var occurrences = new Dictionary<string, int> { ["Yin"] = 40 };

        var merged = ProfileHeroClient.MergePracticeUnits(Empty, occurrences, ["Yin", "Pilates"]);

        Assert.Equal(Base + 40, merged["Yin"]);
        Assert.Equal(Base, merged["Pilates"]);
    }

    [Fact]
    public void MasteryUnits_WinWhenTheyExceedTheOccurrenceStandIn()
    {
        var mastery = new Dictionary<string, int> { ["Pilates"] = Base + 99 };
        var occurrences = new Dictionary<string, int> { ["Pilates"] = 5 };

        var merged = ProfileHeroClient.MergePracticeUnits(mastery, occurrences, ["Pilates"]);

        Assert.Equal(Base + 99, merged["Pilates"]);
    }

    // The transitional stand-in (#4018): the counter starts empty against a history that already exists,
    // so a smaller counter value must never DROP a weight that occurrence history already justifies.
    [Fact]
    public void OccurrenceStandIn_WinsWhenTheCounterIsBehindTheExistingHistory()
    {
        var mastery = new Dictionary<string, int> { ["Pilates"] = Base + 1 };
        var occurrences = new Dictionary<string, int> { ["Pilates"] = 40 };

        var merged = ProfileHeroClient.MergePracticeUnits(mastery, occurrences, ["Pilates"]);

        Assert.Equal(Base + 40, merged["Pilates"]);
    }

    [Fact]
    public void PractisedButUndeclaredDiscipline_StillContributes()
    {
        var mastery = new Dictionary<string, int> { ["Yin"] = Base + 3 };

        var merged = ProfileHeroClient.MergePracticeUnits(mastery, Empty, ["Pilates"]);

        Assert.Equal(Base + 3, merged["Yin"]);
        Assert.Equal(Base, merged["Pilates"]);
    }

    [Fact]
    public void DisciplineNames_AreMergedCaseInsensitively()
    {
        var mastery = new Dictionary<string, int> { ["pilates"] = Base + 7 };
        var occurrences = new Dictionary<string, int> { ["PILATES"] = 2 };

        var merged = ProfileHeroClient.MergePracticeUnits(mastery, occurrences, ["Pilates"]);

        Assert.Single(merged);
        Assert.Equal(Base + 7, merged.Single().Value);
    }

    [Fact]
    public void BlankDisciplineNames_ContributeNothing()
    {
        var merged = ProfileHeroClient.MergePracticeUnits(Empty, Empty, ["", "   "]);

        Assert.Empty(merged);
    }

    [Fact]
    public void NoSources_YieldsAnEmptyMerge()
    {
        Assert.Empty(ProfileHeroClient.MergePracticeUnits(Empty, Empty, []));
    }
}
