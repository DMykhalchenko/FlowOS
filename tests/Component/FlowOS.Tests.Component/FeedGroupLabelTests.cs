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

    private static string ReadResource(string name)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!,
            "src", "Web", "FlowOS.Web.UI", "Resources", "Localization", name));
    }
}
