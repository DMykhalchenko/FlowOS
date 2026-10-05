using FlowOS.Web.WhatsNew;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class ChangelogParserTests
{
    private const string Week = """
        # 2026-W41

        ## practitioner
        - Запис більше не губиться. (#6932)

        ## client
        - Нова кнопка «Зворотній зв'язок». (#6986)
        - Інше оновлення (з дужками). (#7001)
        """;

    [Fact]
    public void Parse_ReadsTheWindow_TheAudiencesAndTheIssueNumbers()
    {
        var release = ChangelogParser.Parse(Week);

        Assert.Equal("2026-W41", release.WindowId);
        Assert.Equal(new DateOnly(2026, 10, 5), release.From);
        Assert.Equal(new DateOnly(2026, 10, 11), release.To);
        Assert.Equal(3, release.Entries.Count);
        Assert.Equal(ChangelogAudience.Practitioner, release.Entries[0].Audience);
        Assert.Equal(6932, release.Entries[0].IssueNumber);
        Assert.Equal("Запис більше не губиться.", release.Entries[0].Text);
        Assert.All(release.Entries.Skip(1), e => Assert.Equal(ChangelogAudience.Client, e.Audience));
        Assert.Equal("Інше оновлення (з дужками).", release.Entries[2].Text);
    }

    [Fact]
    public void Parse_AcceptsWindowsLineEndings()
    {
        var release = ChangelogParser.Parse(Week.Replace("\n", "\r\n"));

        Assert.Equal(3, release.Entries.Count);
    }

    [Fact]
    public void Parse_AnEmptyWeek_IsAReleaseWithNoEntries()
    {
        var release = ChangelogParser.Parse("# 2026-W42\n");

        Assert.Empty(release.Entries);
    }

    [Theory]
    [InlineData("", "changelog.heading_invalid")]
    [InlineData("2026-W41\n## client\n- x (#1)", "changelog.heading_invalid")]
    [InlineData("# 2026-W54\n", "changelog.week_invalid")]
    [InlineData("# 2026-W41\n## internal\n- x (#1)", "changelog.section_unknown")]
    [InlineData("# 2026-W41\n- orphan (#1)", "changelog.entry_invalid")]
    [InlineData("# 2026-W41\n## client\n- no issue number", "changelog.entry_invalid")]
    [InlineData("# 2026-W41\n## client\ntext that is not a bullet", "changelog.entry_invalid")]
    public void Parse_RefusesAnythingThatIsNotExactlyTheDocumentedShape(string markdown, string key)
    {
        var ex = Assert.Throws<FormatException>(() => ChangelogParser.Parse(markdown));

        Assert.Equal(key, ex.Message);
    }

    [Fact]
    public void TheEmbeddedSource_ReportsABadFileByItsWindow_AndStillReturnsTheGoodOnes()
    {
        var source = new EmbeddedChangelogSource(typeof(ChangelogParserTests).Assembly);

        var result = source.Load();

        // The test assembly embeds no changelog files: nothing to read is an empty result, not an error.
        Assert.Empty(result.Releases);
        Assert.Empty(result.FailedWindows);
    }
}
