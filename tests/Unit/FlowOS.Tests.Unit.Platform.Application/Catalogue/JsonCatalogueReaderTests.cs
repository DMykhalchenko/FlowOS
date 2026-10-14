// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application.Catalogue;

public sealed class JsonCatalogueReaderTests
{
    private const string Legacy = """
        "disciplines": [
          { "name": "Contemporary Dance", "element": "Wood", "nameUk": "Сучасний танець" },
          { "name": "Vinyasa", "element": "Wood" }
        ]
        """;

    private static string Doc(string entries = "") =>
        "{ \"version\": \"v4\", " + Legacy + (entries.Length == 0 ? "" : ", \"entries\": [" + entries + "]") + " }";

    private static string Entry(string key, string kind = "Amenity") =>
        $$"""{ "key": "{{key}}", "kind": "{{kind}}", "nameUk": "Генератор", "nameEn": "Generator", "group": "power", "synonyms": ["генер"] }""";

    [Fact]
    public void LegacyDisciplines_KeepTheirStoredNameAsKey_AndTheKeyIsTheEnglishName()
    {
        var reader = JsonCatalogueReader.FromJson(Doc());

        Assert.True(reader.TryGet(CatalogueKind.Discipline, "Contemporary Dance", out var entry));
        Assert.Equal("Contemporary Dance", entry.Key);
        Assert.Equal("Contemporary Dance", entry.NameEn);
        Assert.Equal("Сучасний танець", entry.NameUk);
        Assert.Equal("Wood", entry.Presentation);
        Assert.True(reader.TryGet(CatalogueKind.Discipline, "Vinyasa", out var noUk));
        Assert.Equal("Vinyasa", noUk.NameUk);
    }

    [Fact]
    public void NewEntry_WithAWellFormedKey_IsReadWithItsGroup_AndOnlyUnderItsKind()
    {
        var reader = JsonCatalogueReader.FromJson(Doc(Entry("power.generator")));

        Assert.True(reader.TryGet(CatalogueKind.Amenity, "power.generator", out var entry));
        Assert.Equal("power", entry.Group);
        Assert.False(reader.TryGet(CatalogueKind.Discipline, "power.generator", out _));
        Assert.Single(reader.GetAll(CatalogueKind.Amenity));
        Assert.Equal(2, reader.GetAll(CatalogueKind.Discipline).Count);
    }

    [Theory]
    [InlineData("Generator")]
    [InlineData("power")]
    [InlineData("Power.generator")]
    [InlineData("power.gen erator")]
    public void NewEntry_WithAMalformedKey_IsRefused(string key)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => JsonCatalogueReader.FromJson(Doc(Entry(key))));
        Assert.Contains("key format", ex.Message);
    }

    [Fact]
    public void DuplicateKey_InTheSameKind_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            JsonCatalogueReader.FromJson(Doc(Entry("power.generator") + "," + Entry("power.generator"))));
        Assert.Contains("duplicated", ex.Message);
    }

    [Fact]
    public void SameKey_InDifferentKinds_IsAllowed()
    {
        var reader = JsonCatalogueReader.FromJson(Doc(Entry("music.violin", "Discipline") + "," + Entry("music.violin", "Amenity")));

        Assert.True(reader.TryGet(CatalogueKind.Discipline, "music.violin", out _));
        Assert.True(reader.TryGet(CatalogueKind.Amenity, "music.violin", out _));
    }

    [Fact]
    public void Lookup_IgnoresCase_LikeTheDisciplineReaderItReplaces()
    {
        var reader = JsonCatalogueReader.FromJson(Doc(Entry("power.generator")));

        Assert.True(reader.TryGet(CatalogueKind.Discipline, "vinyasa", out var entry));
        Assert.Equal("Vinyasa", entry.Key);
        Assert.True(reader.TryGet(CatalogueKind.Amenity, "POWER.generator", out _));
    }

    [Fact]
    public void CaseOnlyDuplicateDisciplines_AreRefused()
    {
        const string json = """
            { "version": "v3", "disciplines": [
              { "name": "Vinyasa", "element": "Wood" },
              { "name": "vinyasa", "element": "Wood" } ] }
            """;

        var ex = Assert.Throws<InvalidOperationException>(() => JsonCatalogueReader.FromJson(json));
        Assert.Contains("duplicated", ex.Message);
    }

    [Fact]
    public void UnknownElement_IsRefused()
    {
        const string json = """{ "version": "v3", "disciplines": [ { "name": "Vinyasa", "element": "Air" } ] }""";

        var ex = Assert.Throws<InvalidOperationException>(() => JsonCatalogueReader.FromJson(json));
        Assert.Contains("unknown element", ex.Message);
    }

    [Fact]
    public void ShippedDocument_LoadsAndIsNotEmpty()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "config", "disciplines", "taxonomy.json")))
            dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);

        var reader = JsonCatalogueReader.FromJson(
            File.ReadAllText(Path.Combine(dir, "config", "disciplines", "taxonomy.json")));

        Assert.NotEmpty(reader.GetAll(CatalogueKind.Discipline));
    }
}
