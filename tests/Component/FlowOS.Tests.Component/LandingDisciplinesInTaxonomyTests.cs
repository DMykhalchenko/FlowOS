// SPDX-License-Identifier: Apache-2.0
using System.Xml.Linq;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Practitioner.Application.Taxonomy;

namespace FlowOS.Tests.Component;

// #5715 — the landing named 23 disciplines and the taxonomy held 3 of them. AddDisciplineHandler
// rejects any name the taxonomy does not know, so every other one was a promise the door refused.
// The landing's names are checked against the taxonomy per culture: the English list against
// `name`, the Ukrainian list against `nameUk`, because that is what each visitor reads and then
// searches for in the picker.
public sealed class LandingDisciplinesInTaxonomyTests
{
    private const string ResourceDir = "src/Web/FlowOS.Web/Resources/Localization";

    [Theory]
    [InlineData("PublicResource.resx")]
    [InlineData("PublicResource.uk.resx")]
    public void EveryDisciplineTheLandingNames_IsInTheTaxonomy(string resxFileName)
    {
        var known = TaxonomyNames(resxFileName);

        var missing = LandingNames(resxFileName).Where(n => !known.Contains(n)).ToArray();

        Assert.True(missing.Length == 0,
            $"{resxFileName} names disciplines config/disciplines/taxonomy.json does not hold: {string.Join(", ", missing)}");
    }

    // Control (AGENTS.md → Evidence): the guard above passes if either side reads as empty.
    [Fact]
    public void TheGuardCanFail()
    {
        var landing = LandingNames("PublicResource.uk.resx");
        var known = TaxonomyNames("PublicResource.uk.resx");

        Assert.Contains("Скрипка", landing);
        Assert.Contains("Фортепіано", landing);
        Assert.DoesNotContain("Капоейра", known);
        Assert.Contains("Йога", known);
    }

    // Home.ScopeTitle is sentences — «Йога. Скрипка. Мова. Гончарство. Крав-мага. Усе, що
    // передається особисто.» — whose last one is the open end, not a discipline.
    private static IReadOnlyList<string> LandingNames(string resxFileName)
    {
        var title = ReadResxValue(resxFileName, "Home.ScopeTitle")
            .Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var list = ReadResxValue(resxFileName, "Home.ScopeDisciplines")
            .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        return [.. title[..^1], .. list];
    }

    private static HashSet<string> TaxonomyNames(string resxFileName)
    {
        var entries = JsonDisciplineTaxonomyReader
            .FromJson(File.ReadAllText(Path.Combine(FindRepoRoot(), "config", "disciplines", "taxonomy.json")))
            .GetAll();
        Func<DisciplineTaxonomyEntry, string?> pick = resxFileName.EndsWith(".uk.resx", StringComparison.Ordinal)
            ? e => e.NameUk
            : e => e.Name;

        return entries.Select(pick).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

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
