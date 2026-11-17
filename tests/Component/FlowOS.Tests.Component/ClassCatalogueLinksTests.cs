// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.Localization;
using FlowOS.Web.Platform;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using BbTenantId = FlowOS.BuildingBlocks.Domain.Tenancy.TenantId;

namespace FlowOS.Tests.Component;

// #9976 layer 4d — the links INTO the catalogue are chosen from what the catalogue placed and shown only when the page they lead to is not Absent: a space's «Ще йога у Києві ›» is its biggest group in its city, a teacher's
// the same by the public profile, a landing chip leads to the page of the one group its direction has, and while the catalogue has no page there is nothing to link to at all.
public sealed class ClassCatalogueLinksTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Start = new(2026, 11, 11, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly ListablePlaceRef Prostir = new(new BbTenantId(Tenant), "prostir", "Простір", null, "Київ");

    private static readonly JsonCityReference Cities = JsonCityReference.FromJson("""
        { "version": "v1", "cities": [ { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [] }, { "slug": "lviv", "nameUk": "Львів", "locativeUk": "у Львові", "aliases": [] } ] }
        """);

    private static readonly JsonCatalogueReader Catalogue = JsonCatalogueReader.FromJson("""
        { "version": "v4",
          "directions": [
            { "key": "movement-body", "nameUk": "Рух", "nameEn": "Movement", "families": [
                { "key": "yoga", "nameUk": "Йога", "nameEn": "Yoga", "classesOfUk": "з йоги" },
                { "key": "dance", "nameUk": "Танці", "nameEn": "Dance", "classesOfUk": "з танців" } ] },
            { "key": "music", "nameUk": "Музика", "nameEn": "Music", "families": [], "classesOfUk": "з музики" },
            { "key": "rehabilitation", "nameUk": "Реабілітація", "nameEn": "Rehab", "families": [] } ],
          "disciplines": [
            { "name": "Vinyasa", "element": "Wood", "nameUk": "Віньяса", "nameEn": "Vinyasa", "direction": "movement-body", "family": "yoga" },
            { "name": "Piano", "element": "Water", "nameUk": "Піаніно", "nameEn": "Piano", "direction": "music" } ] }
        """);

    private readonly CultureInfo _before = CultureInfo.CurrentUICulture;

    public ClassCatalogueLinksTests() => CultureInfo.CurrentUICulture = new CultureInfo("uk");

    protected override void Dispose(bool disposing)
    {
        CultureInfo.CurrentUICulture = _before;
        base.Dispose(disposing);
    }

    private static ClassCataloguePlaced Placed(string city, string group, string? space = "prostir", string? teacher = null) =>
        new(city, group, new PublicSlotDto(Guid.NewGuid(), Tenant, "Клас", Start, Start.AddHours(1), 10, "T", Guid.NewGuid(), "Vinyasa", null, 30_000),
            space is null ? null : Prostir with { Slug = space })
        { TeacherSlug = teacher };

    private sealed class Client(IReadOnlyList<ClassCataloguePlaced> classes) : IClassCatalogueClient
    {
        public Task<ClassCatalogueSupply> GetSupplyAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new ClassCatalogueSupply(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, [], 0, 0, new Dictionary<string, int>(), []));

        public Task<ClassCataloguePageContent> GetPageAsync(ClassCatalogueTarget target, CancellationToken cancellationToken) =>
            Task.FromResult(new ClassCataloguePageContent(target, [], 0, 0, null));

        public Task<IReadOnlyList<ClassCataloguePlaced>> GetPlacedAsync(CancellationToken cancellationToken) => Task.FromResult(classes);
    }

    private sealed class Resolver(params (string? City, string? Group, ClassCataloguePageState State, int Classes)[] pages) : IClassCatalogueResolver
    {
        public Task<ClassCatalogueResolution> ResolveAsync(ClassCatalogueTarget target, CancellationToken cancellationToken) =>
            Task.FromResult(ResolveAll().FirstOrDefault(r => r.Target == target) ?? new ClassCatalogueResolution(target, ClassCataloguePageState.Absent, 0, 0));

        public Task<IReadOnlyList<ClassCatalogueResolution>> ResolveAllAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ClassCatalogueResolution>>(ResolveAll());

        private List<ClassCatalogueResolution> ResolveAll() => [.. pages.Select(p => new ClassCatalogueResolution(new ClassCatalogueTarget(p.City, p.Group), p.State, p.Classes, 3))];
    }

    private IClassCatalogueLinks Links(IReadOnlyList<ClassCataloguePlaced> classes, params (string? City, string? Group, ClassCataloguePageState State, int Classes)[] pages) =>
        new ClassCatalogueLinks(new Client(classes), new Resolver(pages), Cities, Catalogue, Services.GetRequiredService<IStringLocalizer<PublicResource>>(), Services.GetRequiredService<FlowOS.Web.Guides.IGuideCatalogue>());

    private static readonly (string?, string?, ClassCataloguePageState, int) KyivYoga = ("kyiv", "yoga", ClassCataloguePageState.Indexable, 20);

    [Fact]
    public async Task ASpace_LinksToItsBiggestGroupInItsCity()
    {
        var links = Links([Placed("kyiv", "yoga"), Placed("kyiv", "yoga"), Placed("kyiv", "dance")], KyivYoga, ("kyiv", "dance", ClassCataloguePageState.Thin, 3));

        var link = await links.ForSpaceAsync("prostir", CancellationToken.None);

        Assert.Equal("/classes/kyiv/yoga", link!.Path);
        Assert.Equal("Ще йога у Києві ›", link.Label);
    }

    [Fact]
    public async Task ASpaceWhoseBiggestGroupHasNoPage_AndASpaceWithNoClass_HaveNoLink()
    {
        var links = Links([Placed("kyiv", "yoga")], ("kyiv", "dance", ClassCataloguePageState.Thin, 3));

        Assert.Null(await links.ForSpaceAsync("prostir", CancellationToken.None));
        Assert.Null(await links.ForSpaceAsync("a-space-with-no-class", CancellationToken.None));
    }

    [Fact]
    public async Task AThinPage_IsStillLinkedTo_BecauseItAnswers()
    {
        var links = Links([Placed("kyiv", "dance")], ("kyiv", "dance", ClassCataloguePageState.Thin, 3));

        Assert.Equal("/classes/kyiv/dance", (await links.ForSpaceAsync("prostir", CancellationToken.None))!.Path);
    }

    [Fact]
    public async Task ATeacher_LinksByTheProfileSlug_AndAnOnlineGroupSaysOnline()
    {
        var links = Links([Placed("online", "yoga", space: null, teacher: "maria"), Placed("online", "yoga", space: null, teacher: "maria")], ("online", "yoga", ClassCataloguePageState.Thin, 9));

        var link = await links.ForTeacherAsync("maria", CancellationToken.None);

        Assert.Equal("/classes/online/yoga", link!.Path);
        Assert.Equal("Ще онлайн-йога ›", link.Label);
        Assert.Null(await links.ForTeacherAsync("someone-else", CancellationToken.None));
    }

    [Fact]
    public async Task ALandingDirection_WithOneGroup_LeadsToItsPageInTheCityWithTheMostClasses()
    {
        var links = Links([], ("kyiv", "music", ClassCataloguePageState.Indexable, 12), ("lviv", "music", ClassCataloguePageState.Thin, 4));

        Assert.Equal("/classes/kyiv/music", (await links.ForDirectionAsync("music", CancellationToken.None))!.Path);
    }

    [Fact]
    public async Task ALandingDirection_WithSeveralGroups_WithNone_OrWithNoPage_KeepsNoLink()
    {
        var links = Links([], KyivYoga, ("kyiv", "dance", ClassCataloguePageState.Indexable, 11));

        Assert.Null(await links.ForDirectionAsync("movement-body", CancellationToken.None));   // two groups: no map is invented
        Assert.Null(await links.ForDirectionAsync("rehabilitation", CancellationToken.None));   // no group at all
        Assert.Null(await links.ForDirectionAsync("music", CancellationToken.None));            // one group, no page
        Assert.Null(await links.ForDirectionAsync("not-a-direction", CancellationToken.None));
    }

    [Fact]
    public async Task TheCatalogueExists_OnlyWhileTheIndexIsNotAbsent()
    {
        Assert.True(await Links([], (null, null, ClassCataloguePageState.Thin, 5)).CatalogueExistsAsync(CancellationToken.None));
        Assert.False(await Links([]).CatalogueExistsAsync(CancellationToken.None));
    }
}
