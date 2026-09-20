using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// #5948 — a tier whose value is identical on every loaded row is not row data. These lock the decision
// FeedPage delegates to FeedEyebrowPolicy, without a browser.
public sealed class FeedEyebrowPolicyTests
{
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
