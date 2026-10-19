// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application.Catalogue;

// Content guard for config/disciplines/taxonomy.json v4 (DEC-353 D49-D1..D11, #7667).
// The readers (JsonCatalogueReader, JsonDisciplineTaxonomyReader) do not yet consume
// direction/family/synonyms — those are read by the downstream «Що викладаю» (#7668)
// and search-by-synonyms (P3) tasks — so the v4 content invariants are asserted here
// directly against the shipped file.
public sealed class TaxonomyV4ContentTests
{
    private static JsonDocument Taxonomy()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "config", "disciplines", "taxonomy.json")))
            dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        return JsonDocument.Parse(File.ReadAllText(Path.Combine(dir!, "config", "disciplines", "taxonomy.json")));
    }

    [Fact]
    public void Version_IsV4()
    {
        using var doc = Taxonomy();
        Assert.Equal("v4", doc.RootElement.GetProperty("version").GetString());
    }

    [Fact]
    public void EveryDiscipline_HasADirectionAndANameEn()
    {
        using var doc = Taxonomy();
        var directionKeys = doc.RootElement.GetProperty("directions")
            .EnumerateArray().Select(d => d.GetProperty("key").GetString()).ToHashSet();

        foreach (var d in doc.RootElement.GetProperty("disciplines").EnumerateArray())
        {
            var name = d.GetProperty("name").GetString();
            var direction = d.GetProperty("direction").GetString();
            var nameEn = d.GetProperty("nameEn").GetString();

            Assert.False(string.IsNullOrWhiteSpace(name));
            Assert.False(string.IsNullOrWhiteSpace(nameEn), $"'{name}' has no nameEn (DEC-353, ADR-0027).");
            Assert.False(string.IsNullOrWhiteSpace(direction), $"'{name}' has no direction (DEC-353 D49-D11).");
            Assert.Contains(direction, directionKeys);
        }
    }

    [Fact]
    public void EveryNonEmptyFamily_BelongsToItsDirection()
    {
        using var doc = Taxonomy();
        var familiesByDirection = doc.RootElement.GetProperty("directions").EnumerateArray()
            .ToDictionary(
                d => d.GetProperty("key").GetString()!,
                d => d.GetProperty("families").EnumerateArray()
                      .Select(f => f.GetProperty("key").GetString()).ToHashSet());

        foreach (var d in doc.RootElement.GetProperty("disciplines").EnumerateArray())
        {
            var family = d.GetProperty("family").GetString();
            if (string.IsNullOrEmpty(family))
                continue; // the five directions D49-D2 names no family for — owner fills later.
            var direction = d.GetProperty("direction").GetString()!;
            Assert.Contains(family, familiesByDirection[direction]);
        }
    }

    [Theory]
    [InlineData("Vinyasa", "power yoga")]
    [InlineData("Violin", "violin")]
    public void Synonym_ResolvesToTheExpectedDiscipline(string name, string synonym)
    {
        using var doc = Taxonomy();
        var entry = doc.RootElement.GetProperty("disciplines").EnumerateArray()
            .Single(d => d.GetProperty("name").GetString() == name);
        var synonyms = entry.TryGetProperty("synonyms", out var s)
            ? s.EnumerateArray().Select(x => x.GetString()!.ToLowerInvariant())
            : [];
        Assert.Contains(synonym.ToLowerInvariant(), synonyms);
    }

    [Fact]
    public void NineDirections_ArePresent()
    {
        using var doc = Taxonomy();
        var keys = doc.RootElement.GetProperty("directions").EnumerateArray()
            .Select(d => d.GetProperty("key").GetString()).ToHashSet();
        Assert.Equal(9, keys.Count);
        Assert.Contains("movement-body", keys);
        Assert.Contains("psychological-support", keys);
        Assert.Contains("first-aid-safety", keys);
        Assert.Contains("rehabilitation", keys);
    }
}
