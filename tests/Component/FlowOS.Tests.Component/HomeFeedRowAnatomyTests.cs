using System.Xml.Linq;
using Xunit;

namespace FlowOS.Tests.Component;

// #4739 — community report: the landing's sample feed strip exists to show a visitor the real
// /me/feed's cell anatomy (page-canon docs/ui/pages/index/spec.md: "tabs + avatar-initial rows +
// time/status"), but row 5 («Соматична терапія · Приватно») carried only Ctx/Title/Day — no Time,
// no Status divs in the markup at all, and no Home.FeedRow5Time/Home.FeedRow5Status resx keys to
// back them. It rendered with an empty time column, reading as a cell that failed to load rather
// than a by-request offering. This asserts every row (not just row 5) carries the full anatomy, so
// a future row added the same way as row 5 was fails here instead of shipping quietly broken.
public sealed class HomeFeedRowAnatomyTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void EveryFeedRow_RendersTimeDayAndStatus(int row)
    {
        var source = ReadRepoFile("src", "Web", "FlowOS.Web", "Components", "Pages", "Home.razor");

        Assert.Contains($"lp-feed-time\">@Localizer[\"Home.FeedRow{row}Time\"]", source);
        Assert.Contains($"lp-feed-day\">@Localizer[\"Home.FeedRow{row}Day\"]", source);
        Assert.Contains($"lp-feed-status\">@Localizer[\"Home.FeedRow{row}Status\"]", source);
    }

    [Theory]
    [InlineData("PublicResource.resx", 1)]
    [InlineData("PublicResource.resx", 2)]
    [InlineData("PublicResource.resx", 3)]
    [InlineData("PublicResource.resx", 4)]
    [InlineData("PublicResource.resx", 5)]
    [InlineData("PublicResource.resx", 6)]
    [InlineData("PublicResource.uk.resx", 1)]
    [InlineData("PublicResource.uk.resx", 2)]
    [InlineData("PublicResource.uk.resx", 3)]
    [InlineData("PublicResource.uk.resx", 4)]
    [InlineData("PublicResource.uk.resx", 5)]
    [InlineData("PublicResource.uk.resx", 6)]
    public void EveryFeedRow_HasNonEmptyTimeDayAndStatusResources(string resxFileName, int row)
    {
        Assert.False(string.IsNullOrWhiteSpace(ReadResxValue(resxFileName, $"Home.FeedRow{row}Time")));
        Assert.False(string.IsNullOrWhiteSpace(ReadResxValue(resxFileName, $"Home.FeedRow{row}Day")));
        Assert.False(string.IsNullOrWhiteSpace(ReadResxValue(resxFileName, $"Home.FeedRow{row}Status")));
    }

    private static string ReadResxValue(string fileName, string key)
    {
        var path = FindRepoFile("src", "Web", "FlowOS.Web", "Resources", "Localization", fileName);
        var doc = XDocument.Load(path);
        var data = doc.Root!.Elements("data")
            .SingleOrDefault(e => (string?)e.Attribute("name") == key);
        Assert.NotNull(data);
        return data!.Element("value")!.Value;
    }

    private static string ReadRepoFile(params string[] segments) =>
        File.ReadAllText(FindRepoFile(segments));

    private static string FindRepoFile(params string[] segments)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return Path.Combine(new[] { dir! }.Concat(segments).ToArray());
    }
}
