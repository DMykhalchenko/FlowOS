// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application.Catalogue;

// #9976 — which discipline groups have a page in the class catalogue (visibility baseline §4.1): the family where the
// direction has families, the direction where it has none, and only where the taxonomy carries the Ukrainian form
// («з йоги») the page's sentences need. The shipped file is read, not a copy.
public sealed class ClassCatalogueGroupsTests
{
    private static JsonCatalogueReader Shipped()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "config", "disciplines", "taxonomy.json")))
            dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        return JsonCatalogueReader.FromJson(File.ReadAllText(Path.Combine(dir!, "config", "disciplines", "taxonomy.json")));
    }

    [Fact]
    public void TheShippedTaxonomy_HasThirteenPageGroups_EachWithItsUkrainianForm()
    {
        var groups = ClassCatalogueGroups.All(Shipped());

        Assert.Equal(
            ["yoga", "pilates-barre", "dance", "martial-arts", "mobility-stretching", "qigong-taichi", "fitness", "art-therapy", "music", "arts-crafts", "languages", "mind-breath", "skills"],
            groups.Select(g => g.Key));
        Assert.Equal("з йоги", groups.Single(g => g.Key == "yoga").ClassesOfUk);
        Assert.All(groups, g => Assert.StartsWith("з ", g.ClassesOfUk));
    }

    // The reason the form is data: a discipline that exists but whose group has no form would have a class on no page, and the
    // catalogue would silently under-count. Every discipline the taxonomy holds today lands on a page group.
    [Fact]
    public void EveryShippedDiscipline_BelongsToAPageGroup()
    {
        var reader = Shipped();

        foreach (var entry in reader.GetAll(CatalogueKind.Discipline))
            Assert.True(ClassCatalogueGroups.Of(reader, entry.Key) is not null, $"{entry.Key} has no class-catalogue group.");
    }

    [Theory]
    [InlineData("Vinyasa", "yoga")]
    [InlineData("Pilates", "pilates-barre")]
    [InlineData("Krav Maga", "martial-arts")]
    [InlineData("Piano", "music")]
    [InlineData("Meditation", "mind-breath")]
    public void ADisciplineIsOnItsFamilyPage_OrItsDirectionPageWhenTheDirectionHasNoFamilies(string discipline, string expectedGroup) =>
        Assert.Equal(expectedGroup, ClassCatalogueGroups.Of(Shipped(), discipline)?.Key);

    [Fact]
    public void AnUnknownDiscipline_IsOnNoPage() => Assert.Null(ClassCatalogueGroups.Of(Shipped(), "NoSuchDiscipline"));

    [Fact]
    public void AGroupWithNoUkrainianForm_HasNoPage_AndItsDisciplinesAreOnNone()
    {
        const string json = """
            {
              "version": "v4",
              "directions": [
                { "key": "movement-body", "nameUk": "Рух", "nameEn": "Movement", "families": [
                    { "key": "yoga", "nameUk": "Йога", "nameEn": "Yoga", "classesOfUk": "з йоги" },
                    { "key": "dance", "nameUk": "Танець", "nameEn": "Dance" },
                    { "key": "fitness", "nameUk": "Фітнес", "nameEn": "Fitness", "classesOfUk": "   " } ] },
                { "key": "music", "nameUk": "Музика", "nameEn": "Music", "families": [] }
              ],
              "disciplines": [
                { "name": "Vinyasa", "element": "Wood", "nameUk": "Віньяса", "nameEn": "Vinyasa", "direction": "movement-body", "family": "yoga" },
                { "name": "Salsa", "element": "Fire", "nameUk": "Сальса", "nameEn": "Salsa", "direction": "movement-body", "family": "dance" },
                { "name": "Sculpt", "element": "Fire", "nameUk": "Скульпт", "nameEn": "Sculpt", "direction": "movement-body", "family": "fitness" },
                { "name": "Piano", "element": "Water", "nameUk": "Піаніно", "nameEn": "Piano", "direction": "music" }
              ]
            }
            """;
        var reader = JsonCatalogueReader.FromJson(json);

        Assert.Equal(["yoga"], ClassCatalogueGroups.All(reader).Select(g => g.Key));
        Assert.Equal("yoga", ClassCatalogueGroups.Of(reader, "Vinyasa")?.Key);
        Assert.Null(ClassCatalogueGroups.Of(reader, "Salsa"));
        Assert.Null(ClassCatalogueGroups.Of(reader, "Sculpt"));
        Assert.Null(ClassCatalogueGroups.Of(reader, "Piano"));
    }
}
