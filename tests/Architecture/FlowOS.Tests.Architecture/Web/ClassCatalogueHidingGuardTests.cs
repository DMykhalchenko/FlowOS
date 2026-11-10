// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Architecture.Web;

// #9976 layer 4f, baseline §4.7 — a teacher hidden from the catalogue (DEC-139, level Catalogue or Everywhere) is on no row, in no count, no JSON-LD and no sitemap entry of it. Every one of those is derived from ONE
// read — `ClassCatalogueClient.ReadAsync`, which asks the Scheduling handler for the Catalogue level — so the guard is the wiring: the catalogue folder reads open slots only that way, and nothing else in the Web layer
// feeds a catalogue page. The behaviour of the read itself (a hidden teacher dropped, a cleared one back, a projection not ready showing nothing) is pinned by HiddenActorPublicScheduleTests.
public sealed class ClassCatalogueHidingGuardTests
{
    private static string CatalogueDir => Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "ClassCatalogue");

    [Fact]
    public void EveryReadOfOpenSlots_InTheCatalogue_AsksForTheCatalogueLevel()
    {
        var reads = Directory.EnumerateFiles(CatalogueDir, "*.cs")
            .SelectMany(file => Regex.Matches(File.ReadAllText(file), @"new GetPublicOpenSlotsQuery\([^;]*;").Select(m => (file, m.Value)))
            .ToList();

        Assert.NotEmpty(reads);   // the control: the guard does see the one read there is
        var wrong = reads.Where(r => !r.Value.Contains("HideLevel: HidingLevels.Catalogue", StringComparison.Ordinal)).Select(r => Path.GetFileName(r.file)).ToList();
        Assert.True(wrong.Count == 0, "A catalogue read of open slots must pass `HideLevel: HidingLevels.Catalogue` (DEC-139): " + string.Join(", ", wrong));
    }

    [Fact]
    public void ThePageContent_IsOnlyEverBuiltFromTheClientsPlacement()
    {
        // The pages, the sitemap and the markup read classes through IClassCatalogueClient / IClassCatalogueResolver — never through the open-slots handler or the slot repository directly.
        var root = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");
        var offenders = new[] { Path.Combine("Components", "Pages", "Public", "ClassCataloguePage.razor"), Path.Combine("SEO", "SitemapEndpoints.cs") }
            .Where(file => Regex.IsMatch(File.ReadAllText(Path.Combine(root, file)), @"GetPublicOpenSlotsHandler|IScheduleSlotRepository"))
            .ToList();

        Assert.Empty(offenders);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")) && !File.Exists(Path.Combine(dir.FullName, "FlowOS.slnx")))
            dir = dir.Parent;

        return dir?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }
}
