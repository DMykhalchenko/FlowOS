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
        "{ \"version\": \"v4\", " + Legacy
        + ", \"groups\": [ { \"key\": \"power\", \"kind\": \"Amenity\", \"nameUk\": \"Світло\", \"nameEn\": \"Power\" } ]"
        + (entries.Length == 0 ? "" : ", \"entries\": [" + entries + "]") + " }";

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

    [Theory]
    [InlineData("Генератор")]
    [InlineData("  генератор ")]
    [InlineData("generator")]
    [InlineData("GENERATOR")]
    public void ASynonym_ThatRepeatsTheEntrysOwnName_IsRefused(string synonym)
    {
        var entry = Entry("power.generator").Replace("\"генер\"", $"\"генер\", \"{synonym}\"");

        var ex = Assert.Throws<InvalidOperationException>(() => JsonCatalogueReader.FromJson(Doc(entry)));

        Assert.Contains("repeats the entry's own name", ex.Message);
    }

    [Fact]
    public void ASynonym_ThatIsAnotherSpellingOrAPartOfTheName_IsAllowed()
    {
        var entry = Entry("power.generator").Replace("\"генер\"", "\"генер\", \"електрогенератор\", \"power generator\"");

        var reader = JsonCatalogueReader.FromJson(Doc(entry));

        Assert.True(reader.TryGet(CatalogueKind.Amenity, "power.generator", out var found));
        Assert.Equal(3, found.Synonyms!.Count);
    }

    [Fact]
    public void Pinned_IsReadAsThePlaceInTheShortList()
    {
        var reader = JsonCatalogueReader.FromJson(
            Doc(Entry("power.generator").Replace("\"synonyms\"", "\"pinned\": 3, \"synonyms\"")));

        Assert.True(reader.TryGet(CatalogueKind.Amenity, "power.generator", out var entry));
        Assert.Equal(3, entry.Pinned);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9)]
    public void Pinned_OutsideOneToEight_IsRefused(int pinned)
    {
        var entry = Entry("power.generator").Replace("\"synonyms\"", $"\"pinned\": {pinned}, \"synonyms\"");

        var ex = Assert.Throws<InvalidOperationException>(() => JsonCatalogueReader.FromJson(Doc(entry)));

        Assert.Contains("pinned must be 1–8", ex.Message);
    }

    [Fact]
    public void Pinned_TwoEntriesOfOneKindWithTheSamePlace_IsRefused()
    {
        string Pin(string key) => Entry(key).Replace("\"synonyms\"", "\"pinned\": 2, \"synonyms\"");

        var ex = Assert.Throws<InvalidOperationException>(() =>
            JsonCatalogueReader.FromJson(Doc(Pin("power.generator") + "," + Pin("power.shelter"))));

        Assert.Contains("already taken", ex.Message);
    }

    [Fact]
    public void ShippedAmenities_PinTheEightTheOwnerNamed_InOrder()
    {
        var reader = ShippedReader();

        var pinned = reader.GetAll(CatalogueKind.Amenity)
            .Where(e => e.Pinned is not null).OrderBy(e => e.Pinned).Select(e => e.Key).ToList();

        Assert.Equal(
            ["power.generator", "safety.shelter", "power.internet_offline", "access.step_free",
             "access.accessible_toilet", "comfort.shower", "comfort.changing_room", "props.mats"],
            pinned);
    }

    [Fact]
    public void SameKey_InDifferentKinds_IsAllowed()
    {
        var reader = JsonCatalogueReader.FromJson(Doc(Entry("music.violin", "Discipline").Replace(", \"group\": \"power\"", "") + "," + Entry("music.violin", "Amenity")));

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
    public void Entry_NamingAnUnknownGroup_IsRefused()
    {
        var bad = Entry("power.generator").Replace("\"group\": \"power\"", "\"group\": \"nope\"");

        var ex = Assert.Throws<InvalidOperationException>(() => JsonCatalogueReader.FromJson(Doc(bad)));
        Assert.Contains("unknown group", ex.Message);
    }

    [Theory]
    [InlineData("detail", "99")]
    [InlineData("kind", "7")]
    public void NumericEnumValue_IsRefused_NotSilentlyAccepted(string field, string value)
    {
        var bad = field == "detail"
            ? Entry("power.generator").Replace("}", $", \"detail\": \"{value}\" }}")
            : Entry("power.generator").Replace("\"kind\": \"Amenity\"", $"\"kind\": \"{value}\"");

        Assert.Throws<InvalidOperationException>(() => JsonCatalogueReader.FromJson(Doc(bad)));
    }

    [Fact]
    public void ChoiceDetail_NeedsOptions_AndOnlyChoiceMayHaveThem()
    {
        var noOptions = Entry("power.generator").Replace("}", ", \"detail\": \"Choice\" }");
        var strayOptions = Entry("power.generator").Replace("}", ", \"detail\": \"Hours\", \"detailOptions\": [\"a\"] }");

        Assert.Throws<InvalidOperationException>(() => JsonCatalogueReader.FromJson(Doc(noOptions)));
        Assert.Throws<InvalidOperationException>(() => JsonCatalogueReader.FromJson(Doc(strayOptions)));
    }

    [Fact]
    public void ShippedAmenities_AreTheD48Catalogue_FiveGroupsEachEntryInOne()
    {
        var reader = ShippedReader();

        var groups = reader.GetGroups(CatalogueKind.Amenity);
        var entries = reader.GetAll(CatalogueKind.Amenity);
        Assert.Equal(["safety", "access", "comfort", "props", "welcome"], groups.Select(g => g.Key));
        Assert.Equal(26, entries.Count);
        Assert.All(entries, e =>
        {
            Assert.Contains(groups, g => g.Key == e.Group);
            Assert.NotEmpty(e.NameUk);
            Assert.NotEmpty(e.NameEn);
        });
        Assert.All(groups, g => Assert.Contains(entries, e => e.Group == g.Key));
    }

    [Fact]
    public void ShippedAmenities_OnlyTheD48A3EntriesCarryADetail()
    {
        var withDetail = ShippedReader().GetAll(CatalogueKind.Amenity)
            .Where(e => e.Detail != CatalogueDetailKind.None)
            .ToDictionary(e => e.Key, e => e.Detail);

        Assert.Equal(
            new Dictionary<string, CatalogueDetailKind>
            {
                ["power.generator"] = CatalogueDetailKind.Hours,
                ["safety.shelter"] = CatalogueDetailKind.Shelter,
                ["access.lift"] = CatalogueDetailKind.Floor,
                ["comfort.parking"] = CatalogueDetailKind.Choice,
            },
            withDetail);
    }

    private static JsonCatalogueReader ShippedReader()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "AGENTS.md")))
            dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);

        return JsonCatalogueReader.FromJson(
        [
            File.ReadAllText(Path.Combine(dir, "config", "disciplines", "taxonomy.json")),
            File.ReadAllText(Path.Combine(dir, "config", "catalogues", "amenities.json")),
        ]);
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

    [Fact]
    public void ShippedDisciplines_CarryDirectionFamilyNamesAndSynonyms()
    {
        var reader = ShippedReader();

        Assert.True(reader.TryGet(CatalogueKind.Discipline, "Vinyasa", out var vinyasa));
        Assert.Equal("movement-body", vinyasa.Group);
        Assert.Equal("yoga", vinyasa.Family);
        Assert.Equal("Vinyasa", vinyasa.NameEn);
        Assert.Contains("Power yoga", vinyasa.Synonyms!);
        Assert.Equal(9, reader.GetGroups(CatalogueKind.Discipline).Count);
        Assert.Equal(7, reader.GetGroups(CatalogueKind.Discipline).First(g => g.Key == "movement-body").Families!.Count);
        Assert.All(reader.GetAll(CatalogueKind.Discipline), d => Assert.NotNull(d.Group));
    }

    [Fact]
    public void ShippedAudiences_AreNineAndNotDisciplines()
    {
        var reader = ShippedReader();

        Assert.Equal(9, reader.GetAll(CatalogueKind.Audience).Count);
        Assert.False(reader.TryGet(CatalogueKind.Discipline, "audience.beginners", out _));
        Assert.True(reader.TryGet(CatalogueKind.Audience, "audience.veterans", out _));
    }

    [Theory]
    [InlineData("power yoga", "Vinyasa")]
    [InlineData("віньяса", "Vinyasa")]
    public void Search_FindsADisciplineByNameOrSynonym(string text, string expected)
    {
        var found = CatalogueSearch.Match(ShippedReader().GetAll(CatalogueKind.Discipline), text);

        Assert.Contains(found, e => e.Key == expected);
    }

    [Fact]
    public void ADisciplineWithAnUnknownDirection_FailsFast()
    {
        const string json = """{"version":"v4","directions":[{"key":"a","nameUk":"А","nameEn":"A","families":[]}],"disciplines":[{"name":"X","element":"Wood","direction":"zzz"}]}""";

        var ex = Assert.Throws<InvalidOperationException>(() => JsonCatalogueReader.FromJson(json));
        Assert.Contains("unknown direction", ex.Message);
    }
}
