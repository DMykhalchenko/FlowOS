using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// #5948 — a tier whose value is identical on every loaded row is not row data. These lock the decision
// FeedPage delegates to FeedEyebrowPolicy, without a browser.
public sealed class FeedEyebrowPolicyTests
{
    private static FeedEventItemDto Row(string studio) =>
        new(Guid.NewGuid(), "Class", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(1), studio, "Teacher");

    // #8166 — the class row asks «do these rows come from more than one studio», not «is the eyebrow constant»: a lone row is never constant (it needs two), yet a set of one
    // studio names none (DEC-370 item 3).
    [Fact]
    public void ALoneRow_AndASetOfOneStudio_DoNotMixStudios()
    {
        Assert.False(FeedEyebrowPolicy.MixesStudios([Row("Простір Дихання")]));
        Assert.False(FeedEyebrowPolicy.MixesStudios([Row("Простір Дихання"), Row("Простір Дихання")]));
        Assert.False(FeedEyebrowPolicy.MixesStudios([]));
    }

    [Fact]
    public void TwoStudios_MixStudios()
    {
        Assert.True(FeedEyebrowPolicy.MixesStudios([Row("Простір Дихання"), Row("Студія Лотос")]));
    }

    [Fact]
    public void AClassWithNoStudio_IsNotASecondStudio()
    {
        Assert.False(FeedEyebrowPolicy.MixesStudios([Row(""), Row("Простір Дихання"), Row("  ")]));
    }

    [Fact]
    public void SixtyThreeRowsAllReadingTheSameWord_Collapse()
    {
        Assert.True(FeedEyebrowPolicy.IsConstant(Enumerable.Repeat("Активний", 63)));
    }

    [Fact]
    public void TwoDistinctValues_DoNotCollapse()
    {
        Assert.False(FeedEyebrowPolicy.IsConstant(["Студія А", "Студія Б"]));
    }

    [Fact]
    public void OneOddRowAmongMany_KeepsEveryEyebrow()
    {
        var eyebrows = Enumerable.Repeat("Активний", 62).Append("Архів");
        Assert.False(FeedEyebrowPolicy.IsConstant(eyebrows));
    }

    [Fact]
    public void ALoneRow_KeepsItsOnlyContext()
    {
        Assert.False(FeedEyebrowPolicy.IsConstant(["Студія А"]));
    }

    [Fact]
    public void AnEmptySet_IsNotConstant()
    {
        Assert.False(FeedEyebrowPolicy.IsConstant(Array.Empty<string>()));
    }

    [Fact]
    public void RowsWithNoEyebrow_HaveNothingToCollapse()
    {
        Assert.False(FeedEyebrowPolicy.IsConstant(["", ""]));
    }
}
