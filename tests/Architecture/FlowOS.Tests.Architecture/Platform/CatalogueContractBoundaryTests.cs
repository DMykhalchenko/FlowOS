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
        var sep = Path.DirectorySeparatorChar;
        var sources = Directory
            .EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}"))
            .ToArray();
        var mentioning = sources
            .Where(f => File.ReadAllText(f).Contains(ImplementationNamespace, StringComparison.Ordinal))
            .ToArray();
        var offenders = mentioning
            .Where(f => !f.Contains($"{sep}Platform{sep}FlowOS.Modules.Platform.Infrastructure{sep}"))
            .Select(f => Path.GetRelativePath(root, f))
            .ToArray();

        // The controls: the file set must be non-empty, and the search must be able to say "yes" — the
        // implementation itself declares the namespace, so it has to be among the matches before the
        // Platform filter drops it. Without both, an empty offender list could mean "scanned nothing".
        Assert.True(sources.Length > 100, $"Scanned only {sources.Length} source files — the scan root is wrong.");
        Assert.Contains(mentioning, f => f.EndsWith("JsonCatalogueReader.cs", StringComparison.Ordinal));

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

            // The legacy lookup is case-insensitive; a drop-in must answer the same for a differently cased name.
            Assert.True(legacy.TryGetElement(d.Name.ToUpperInvariant(), out _));
            Assert.True(catalogue.TryGet(CatalogueKind.Discipline, d.Name.ToUpperInvariant(), out _), d.Name);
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
