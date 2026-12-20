// SPDX-License-Identifier: Apache-2.0
using System.Xml.Linq;
using FlowOS.Web.Components.Pages;

namespace FlowOS.Tests.Component;

// #5096 — the imitation feed panel (tabs + fake avatar rows) is replaced by a plain scope field.
// These tests guard the two properties that made the old block a defect, not the styling that
// replaced it: it named product structure the product does not have, and it was the only element
// on the page that promised interactivity while giving none.
public sealed class LandingScopeFieldTests : FlowOSTestContext
{
    private const string ResourceDir = "src/Web/FlowOS.Web.UI/Resources/Localization";

    [Fact]
    public void ScopeSection_ContainsNothingInteractive()
    {
        var cut = Render<Home>();

        var section = cut.Find("section.lp-scope");

        // The old panel had to carry aria-hidden="true" precisely because it was decorative
        // fiction. The replacement is real prose, so it must be exposed — and must contain nothing
        // that reads as a control. A bordered/pill-shaped item would read as a filter chip, which
        // is the same false affordance in a new coat.
        Assert.Null(section.GetAttribute("aria-hidden"));
        Assert.Empty(section.QuerySelectorAll("a, button, input, select, [tabindex], [role='tab'], [role='button']"));
    }

    [Fact]
    public void ScopeField_RendersEveryDisciplineFromTheResource_PlusAnOpenEnd()
    {
        var cut = Render<Home>();

        var items = cut.FindAll("section.lp-scope .lp-scope-item");
        var declared = ReadResxValue("PublicResource.resx", "Home.ScopeDisciplines")
            .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        // +1 for the open end: the list must read as an invitation, not a closed menu, because it is
        // a sample of the taxonomy, which grows (#5715). Every name here must still be IN the
        // taxonomy — LandingDisciplinesInTaxonomyTests holds that.
        Assert.Equal(declared.Length + 1, items.Count);
        Assert.All(declared, d => Assert.Contains(items, i => i.TextContent.Trim() == d));
        Assert.Contains(items, i => i.ClassList.Contains("lp-scope-open"));
    }

    [Theory]
    [InlineData("PublicResource.resx")]
    [InlineData("PublicResource.uk.resx")]
    public void BothCultures_DeclareTheSameNumberOfDisciplines(string resxFileName)
    {
        var neutral = ReadResxValue("PublicResource.resx", "Home.ScopeDisciplines").Split('|');
        var culture = ReadResxValue(resxFileName, "Home.ScopeDisciplines").Split('|');

        Assert.Equal(neutral.Length, culture.Length);
        Assert.All(culture, d => Assert.False(string.IsNullOrWhiteSpace(d)));
        Assert.False(string.IsNullOrWhiteSpace(ReadResxValue(resxFileName, "Home.ScopeOpenEnd")));
    }

    // The imitation panel owned 36 `Home.Feed*` keys — one per fake row field. #3976 left the
    // wheel-era `Home.B2*` keys behind the same way and they had to be swept later; this asserts
    // the sweep happened rather than trusting that it did.
    [Theory]
    [InlineData("PublicResource.resx")]
    [InlineData("PublicResource.uk.resx")]
    public void NoFeedPanelResourceKeysSurvive(string resxFileName)
    {
        var orphans = Names(resxFileName)
            .Where(n => n.StartsWith("Home.Feed", StringComparison.Ordinal)
                     || n is "Home.OurThesis" or "Home.OpenSource" or "Home.ComingSoon")
            .ToArray();

        Assert.True(orphans.Length == 0, $"Orphaned keys in {resxFileName}: {string.Join(", ", orphans)}");
    }

    // Control (AGENTS.md → Evidence): every assertion above passes if the instrument silently reads
    // nothing — a moved resource directory, a renamed file. This proves it can still see the file
    // and can still say "no".
    [Fact]
    public void TheResourceReaderCanFail()
    {
        Assert.NotEmpty(Names("PublicResource.resx"));
        Assert.Throws<InvalidOperationException>(
            () => ReadResxValue("PublicResource.resx", "Home.ThisKeyDoesNotExist"));
    }

    private static IEnumerable<string> Names(string resxFileName) =>
        XDocument.Load(Path.Combine(FindRepoRoot(), ResourceDir, resxFileName))
            .Root!.Elements("data")
            .Select(d => (string)d.Attribute("name")!);

    private static string ReadResxValue(string resxFileName, string key)
    {
        var value = XDocument.Load(Path.Combine(FindRepoRoot(), ResourceDir, resxFileName))
            .Root!.Elements("data")
            .FirstOrDefault(d => (string)d.Attribute("name")! == key)
            ?.Element("value")?.Value;

        return value ?? throw new InvalidOperationException($"'{key}' not found in {resxFileName}");
    }

    private static string FindRepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        return dir ?? throw new InvalidOperationException("FlowOS.sln not found above the test binary");
    }
}
