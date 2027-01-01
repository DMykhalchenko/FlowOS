// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.PlatformServices;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Web.ClassCatalogue;
using Xunit;

namespace FlowOS.Tests.Unit.App;

// #13990 — the pages of «Заняття» are named by the repository's own directions, read as they stand.
public sealed class ShellCatalogueTests
{
    private static ShellCatalogue Read()
    {
        using var file = typeof(ShellCatalogueTests).Assembly.GetManifestResourceStream("disciplines.json")!;
        return ShellCatalogue.Read(file);
    }

    [Fact]
    public void TheRepositorysDirections_AreRead_WithTheirFamiliesAndDisciplines()
    {
        var read = Read();

        Assert.NotEmpty(read.GetGroups(CatalogueKind.Discipline));
        Assert.Contains(read.GetGroups(CatalogueKind.Discipline), g => g.ClassesOfUk is not null || g.Families!.Any(f => f.ClassesOfUk is not null));
        Assert.True(read.TryGet(CatalogueKind.Discipline, "HATHA", out var hatha));
        Assert.Equal(("Hatha", "Хатха"), (hatha.Key, hatha.NameUk));
        Assert.Contains(read.GetGroups(CatalogueKind.Discipline), g => g.Key == hatha.Group && g.Families!.Any(f => f.Key == hatha.Family));
        Assert.Empty(read.GetAll(CatalogueKind.Amenity));
        Assert.False(read.TryGet(CatalogueKind.Amenity, "Hatha", out _));
    }

    [Fact]
    public void AnAddressOfTheCatalogue_IsUnderstood()
    {
        using var file = typeof(ShellCatalogueTests).Assembly.GetManifestResourceStream("cities.json")!;
        var cities = ShellCities.Read(file);

        Assert.Equal(new ClassCatalogueTarget("kyiv", "yoga"), ClassCatalogueTarget.TryParse("Kyiv", "yoga", cities, Read()));
        Assert.Null(ClassCatalogueTarget.TryParse("kyiv", "no-such-group", cities, Read()));
    }
}
