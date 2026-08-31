using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// #2120 — every feed group's tab label comes from its own LabelKey (single source; FeedPage no longer
// maps ids to labels via a switch that silently fell through to the raw id — «my-studios» instead of
// «Мої студії»). Guard that each group carries a real resource key, present in EN and UK.
public sealed class FeedGroupLabelTests
{
    private static readonly string[] AllRoles = [FlowOSRoles.Student, FlowOSRoles.Teacher, FlowOSRoles.Host];

    [Fact]
    public void EveryFeedGroup_LabelKey_IsAResourceKey_NotTheRawId()
    {
        var groups = FeedGroupPolicy.Resolve(AllRoles);
        Assert.NotEmpty(groups);
        foreach (var g in groups)
        {
            Assert.NotEqual(g.Id, g.LabelKey);                 // must not be the raw id
            Assert.StartsWith("Feed.Group", g.LabelKey);
        }
    }

    [Theory]
    [InlineData("PublicResource.resx")]
    [InlineData("PublicResource.uk.resx")]
    public void EveryFeedGroup_LabelKey_ExistsInResource(string resxName)
    {
        var resx = ReadResource(resxName);
        foreach (var g in FeedGroupPolicy.Resolve(AllRoles))
            Assert.Contains($"name=\"{g.LabelKey}\"", resx);
    }

    [Theory]
    [InlineData("PublicResource.resx")]
    [InlineData("PublicResource.uk.resx")]
    public void EverySection_LabelKey_ExistsInResource(string resxName)
    {
        var resx = ReadResource(resxName);
        foreach (var sectionId in SectionIds())
            Assert.Contains($"name=\"{FeedGroupPolicy.SectionLabelKey(sectionId)}\"", resx);
    }

    // #4800 — a SECTION label must not be a CELL label. On a two-level ring both levels are on screen
    // within one ratchet of each other: the section «Заняття» would have held the cell «Заняття», so the
    // parent cell at the wrap seam, the section it returns to and one of its own members were three
    // different things wearing one word. It shipped past the taxonomy review and past every unit test —
    // only driving the live ring surfaced it — so the durable fix is this assertion, not the rename it
    // caused («Заняття» → «Графік»).
    [Theory]
    [InlineData("PublicResource.resx")]
    [InlineData("PublicResource.uk.resx")]
    public void NoSectionLabel_CollidesWithACellLabel(string resxName)
    {
        var resx = ReadResource(resxName);

        var cellLabels = FeedGroupPolicy.Resolve(AllRoles)
            .Select(g => Value(resx, g.LabelKey))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // The control: the lookup must be able to FIND labels at all, or an empty set passes vacuously.
        Assert.Contains("Feed.GroupActual", resx);
        Assert.NotEmpty(cellLabels);

        foreach (var sectionId in SectionIds())
        {
            var label = Value(resx, FeedGroupPolicy.SectionLabelKey(sectionId));
            Assert.False(cellLabels.Contains(label),
                $"section '{sectionId}' is labelled «{label}» in {resxName}, which is also a ring cell's label");
        }
    }

    private static string[] SectionIds() =>
    [
        FeedGroupPolicy.SectionMoney, FeedGroupPolicy.SectionPeople,
        FeedGroupPolicy.SectionClasses, FeedGroupPolicy.SectionCommunity,
    ];

    private static string Value(string resx, string key)
    {
        var m = System.Text.RegularExpressions.Regex.Match(
            resx, $"name=\"{System.Text.RegularExpressions.Regex.Escape(key)}\"[^>]*>\\s*<value>(?<v>[^<]*)</value>");
        Assert.True(m.Success, $"no <value> for '{key}'");
        return m.Groups["v"].Value.Trim();
    }

    private static string ReadResource(string name)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!,
            "src", "Web", "FlowOS.Web", "Resources", "Localization", name));
    }
}
