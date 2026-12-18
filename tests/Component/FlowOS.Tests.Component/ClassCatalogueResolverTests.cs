// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Web.ClassCatalogue;

namespace FlowOS.Tests.Component;

// #9976 layer 3 (the part with no pixels) — which URL is a catalogue page, and what state a page is in: Absent 404 · Thin noindex,follow · Indexable in the
// sitemap, with the keep-line memory, behind the default-off release flag. The page bodies wait for their boards; this decision is the one they will read.
public sealed class ClassCatalogueResolverTests
{
    private static readonly JsonCityReference Cities = JsonCityReference.FromJson("""
        { "version": "v1", "cities": [
          { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [] },
          { "slug": "lviv", "nameUk": "Львів", "locativeUk": "у Львові", "aliases": [] } ] }
        """);

    private static readonly JsonCatalogueReader Catalogue = JsonCatalogueReader.FromJson("""
        { "version": "v4",
          "directions": [
            { "key": "movement-body", "nameUk": "Рух", "nameEn": "Movement", "families": [
                { "key": "yoga", "nameUk": "Йога", "nameEn": "Yoga", "classesOfUk": "з йоги" },
                { "key": "dance", "nameUk": "Танець", "nameEn": "Dance" } ] },
            { "key": "music", "nameUk": "Музика", "nameEn": "Music", "families": [], "classesOfUk": "з музики" } ],
          "disciplines": [
            { "name": "Vinyasa", "element": "Wood", "nameUk": "Віньяса", "nameEn": "Vinyasa", "direction": "movement-body", "family": "yoga" },
            { "name": "Piano", "element": "Water", "nameUk": "Піаніно", "nameEn": "Piano", "direction": "music" } ] }
        """);

    private static ClassCatalogueTarget? Parse(string? city, string? group) => ClassCatalogueTarget.TryParse(city, group, Cities, Catalogue);

    [Theory]
    [InlineData(null, null, "/classes")]
    [InlineData("kyiv", null, "/classes/kyiv")]
    [InlineData("kyiv", "yoga", "/classes/kyiv/yoga")]
    [InlineData("KYIV", "Yoga", "/classes/kyiv/yoga")]
    [InlineData(" lviv ", "music", "/classes/lviv/music")]
    [InlineData("online", "yoga", "/classes/online/yoga")]
    public void AUrlThatNamesACityAndAGroupOfTheLists_IsATarget_WithItsLowerCaseCanonicalPath(string? city, string? group, string expectedPath) =>
        Assert.Equal(expectedPath, Parse(city, group)?.Path);

    [Theory]
    [InlineData("odesa", null)]            // a city not in the list is not a page, however plausible
    [InlineData("kyiv", "pilates")]        // a single discipline is a filter, never a page
    [InlineData("kyiv", "dance")]          // a group with no Ukrainian form has no page
    [InlineData("kyiv", "Hatha")]
    [InlineData("online", null)]           // online is a reserved slug with a page per group only
    [InlineData(null, "yoga")]             // a group with no city
    [InlineData("", "yoga")]
    public void AnythingElse_IsNotATarget_SoItIsAnUnknownRoute(string? city, string? group) =>
        Assert.Null(Parse(city, group));

    private sealed class FakeCatalogue(params ClassCataloguePage[] pages) : IClassCatalogueClient
    {
        public Task<IReadOnlyList<ClassCataloguePlaced>> GetPlacedAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ClassCataloguePlaced>>([]);

        public Task<ClassCatalogueSupply> GetSupplyAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new ClassCatalogueSupply(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(14), pages, pages.Sum(p => p.Classes), 0, new Dictionary<string, int>(), []));

        public Task<ClassCataloguePageContent> GetPageAsync(ClassCatalogueTarget target, CancellationToken cancellationToken) =>
            Task.FromResult(new ClassCataloguePageContent(target, [], 0, 0, null));
    }

    private static ClassCatalogueResolver On(ClassCatalogueIndexMemory memory, params ClassCataloguePage[] pages) =>
        new(new FakeCatalogue(pages), memory, new OnlyReleaseFlagGate(ReleaseFlags.ClassesCatalogue), Catalogue);

    private static ClassCataloguePage P(string city, string? group, int classes, int teachers) => new(city, group, classes, teachers);

    private static readonly ClassCatalogueTarget KyivYoga = new("kyiv", "yoga");

    [Fact]
    public async Task ADirectionWithNoClass_AnswersThinAndOutOfTheSitemap_OnlyBehindTheClassDoorsFlag()
    {
        var doors = new ClassCatalogueResolver(new FakeCatalogue(), new ClassCatalogueIndexMemory(),
            new OnlyReleaseFlagGate(ReleaseFlags.ClassesCatalogue, ReleaseFlags.LandingClassDoors), Catalogue);

        foreach (var target in new[] { new ClassCatalogueTarget("kyiv", "movement-body"), new ClassCatalogueTarget("kyiv", "music") })
        {
            var page = await doors.ResolveAsync(target, default);

            Assert.Equal(ClassCataloguePageState.Thin, page.State);
            Assert.False(page.InSitemap);
            Assert.Equal(ClassCataloguePageState.Absent, (await On(new ClassCatalogueIndexMemory()).ResolveAsync(target, default)).State);
        }

        Assert.Equal(ClassCataloguePageState.Absent, (await doors.ResolveAsync(KyivYoga, default)).State);
        Assert.Equal(ClassCataloguePageState.Absent, (await doors.ResolveAsync(new("online", "movement-body"), default)).State);
    }

    [Theory]
    [InlineData("kyiv", "movement-body", "/classes/kyiv/movement-body")]
    [InlineData("kyiv", "music", "/classes/kyiv/music")]
    public void ADirectionKey_IsATargetOfACity(string city, string direction, string path) => Assert.Equal(path, Parse(city, direction)?.Path);

    [Fact]
    public void AnOnlineAddressOfADirectionWithGroups_IsNotATarget() => Assert.Null(Parse("online", "movement-body"));

    [Fact]
    public async Task WhileTheFlagIsOff_EveryPageIsAbsent_AndNothingIsListed()
    {
        var resolver = new ClassCatalogueResolver(new FakeCatalogue(P("kyiv", "yoga", 40, 8)), new ClassCatalogueIndexMemory(), new OffReleaseFlagGate(), Catalogue);

        Assert.Equal(ClassCataloguePageState.Absent, (await resolver.ResolveAsync(KyivYoga, default)).State);
        Assert.Empty(await resolver.ResolveAllAsync(default));
    }

    [Fact]
    public async Task APageIsAbsentThinOrIndexable_ByTheLine_AndOnlyTheIndexableOneIsInTheSitemap()
    {
        var resolver = On(new ClassCatalogueIndexMemory(),
            P("kyiv", null, 12, 4), P("kyiv", "yoga", 10, 3), P("kyiv", "music", 2, 1));

        var yoga = await resolver.ResolveAsync(KyivYoga, default);
        var music = await resolver.ResolveAsync(new("kyiv", "music"), default);
        var dance = await resolver.ResolveAsync(new("kyiv", "dance"), default);

        Assert.Equal(ClassCataloguePageState.Indexable, yoga.State);
        Assert.True(yoga.InSitemap);
        Assert.Null(yoga.RobotsDirective);
        Assert.Equal("/classes/kyiv/yoga", yoga.CanonicalPath);
        Assert.Equal(ClassCataloguePageState.Thin, music.State);
        Assert.False(music.InSitemap);
        Assert.Equal("noindex, follow", music.RobotsDirective);
        Assert.Equal(ClassCataloguePageState.Absent, dance.State);
        Assert.False(dance.InSitemap);
    }

    [Fact]
    public async Task APageThatWasIndexable_KeepsItDownToHalfTheLine_ThenFallsToThin_AndStartsAgainAtTheFullLine()
    {
        var memory = new ClassCatalogueIndexMemory();

        Assert.Equal(ClassCataloguePageState.Indexable, (await On(memory, P("kyiv", "yoga", 10, 3)).ResolveAsync(KyivYoga, default)).State);
        Assert.Equal(ClassCataloguePageState.Indexable, (await On(memory, P("kyiv", "yoga", 6, 2)).ResolveAsync(KyivYoga, default)).State);
        Assert.Equal(ClassCataloguePageState.Thin, (await On(memory, P("kyiv", "yoga", 4, 2)).ResolveAsync(KyivYoga, default)).State);
        // Once it fell, six classes no longer hold it: it must climb back to the full line.
        Assert.Equal(ClassCataloguePageState.Thin, (await On(memory, P("kyiv", "yoga", 6, 2)).ResolveAsync(KyivYoga, default)).State);
        Assert.Equal(ClassCataloguePageState.Indexable, (await On(memory, P("kyiv", "yoga", 10, 3)).ResolveAsync(KyivYoga, default)).State);
    }

    [Fact]
    public async Task TheIndexPage_ExistsWhenAnyPageDoes_AndIsIndexableWhenAChildIs()
    {
        var thinOnly = await On(new ClassCatalogueIndexMemory(), P("kyiv", null, 2, 1), P("kyiv", "yoga", 2, 1)).ResolveAsync(new(null, null), default);
        var withIndexable = await On(new ClassCatalogueIndexMemory(), P("kyiv", null, 12, 4), P("kyiv", "yoga", 12, 4)).ResolveAsync(new(null, null), default);
        var empty = await On(new ClassCatalogueIndexMemory()).ResolveAsync(new(null, null), default);

        Assert.Equal(ClassCataloguePageState.Thin, thinOnly.State);
        Assert.Equal(ClassCataloguePageState.Indexable, withIndexable.State);
        Assert.Equal(ClassCataloguePageState.Absent, empty.State);
        Assert.Equal("/classes", withIndexable.CanonicalPath);
    }

    [Fact]
    public async Task ResolveAll_ListsEveryPageThatExists_TheIndexFirst_AndNoAbsentOne()
    {
        var all = await On(new ClassCatalogueIndexMemory(), P("kyiv", null, 12, 4), P("kyiv", "yoga", 10, 3), P("online", "yoga", 3, 1))
            .ResolveAllAsync(default);

        Assert.Equal(["/classes", "/classes/kyiv", "/classes/kyiv/yoga", "/classes/online/yoga"], all.Select(r => r.CanonicalPath));
        Assert.Equal(["/classes", "/classes/kyiv", "/classes/kyiv/yoga"], all.Where(r => r.InSitemap).Select(r => r.CanonicalPath));
    }
}
