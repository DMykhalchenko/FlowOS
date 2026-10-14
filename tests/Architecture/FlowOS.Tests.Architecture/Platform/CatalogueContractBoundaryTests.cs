// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Modules.Practitioner.Application.Taxonomy;

namespace FlowOS.Tests.Architecture.Platform;

// ADR-0027 — the catalogue contract is in BuildingBlocks, its only implementation is in Platform, and every
// other module reads it through the contract. Two things would break that silently: a module referencing the
// implementation, and the new reader drifting from the discipline reader it sits beside.
public sealed class CatalogueContractBoundaryTests
{
    private const string ImplementationNamespace = "FlowOS.Modules.Platform.Infrastructure.Catalogue";

    [Fact]
    public void NothingOutsidePlatformOrTheCompositionRoot_ReferencesTheCatalogueImplementation()
    {
        var root = RepoRoot();
        var offenders = Directory
            .EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}Platform{Path.DirectorySeparatorChar}FlowOS.Modules.Platform.Infrastructure{Path.DirectorySeparatorChar}"))
            .Where(f => File.ReadAllText(f).Contains(ImplementationNamespace, StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(root, f))
            .ToArray();

        // The control: the namespace string must be one a real type actually lives in, or an empty result
        // proves only that the search term was wrong.
        Assert.Equal(ImplementationNamespace, typeof(JsonCatalogueReader).Namespace);
        Assert.True(offenders.Length == 0, "Only Platform may reference the catalogue implementation: " + string.Join(", ", offenders));
    }

    [Fact]
    public void EveryShippedDiscipline_ReadsThroughTheCatalogue_WithTheSameNameElementAndUkName()
    {
        var json = File.ReadAllText(Path.Combine(RepoRoot(), "config", "disciplines", "taxonomy.json"));
        var legacy = JsonDisciplineTaxonomyReader.FromJson(json);
        var catalogue = JsonCatalogueReader.FromJson(json);

        var all = legacy.GetAll();
        Assert.NotEmpty(all);
        Assert.Equal(all.Count, catalogue.GetAll(CatalogueKind.Discipline).Count);

        foreach (var d in all)
        {
            Assert.True(catalogue.TryGet(CatalogueKind.Discipline, d.Name, out var entry), d.Name);
            Assert.Equal(d.Name, entry.Key);
            Assert.Equal(d.NameUk ?? d.Name, entry.NameUk);
            Assert.Equal(d.Name, entry.NameEn);
            Assert.True(legacy.TryGetElement(d.Name, out var element));
            Assert.Equal(element, entry.Presentation);
        }
    }

    private static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "AGENTS.md")))
            dir = Path.GetDirectoryName(dir);
        return dir ?? throw new InvalidOperationException("Repo root (AGENTS.md) not found.");
    }
}
