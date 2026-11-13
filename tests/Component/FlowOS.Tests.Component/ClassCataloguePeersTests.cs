// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.Localization;
using FlowOS.Web.SEO;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #10318 — «Інші викладачі напряму «Йога» у Києві»: the other teachers of the group and the city of this teacher's biggest page, each Active (the listed slug), each with a page a search engine may index (a bio of 100 characters and a class
// in the window), never the teacher, and only when two of them are left.
public sealed class ClassCataloguePeersTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Start = new(2026, 11, 14, 10, 0, 0, TimeSpan.Zero);
    private static readonly string LongBio = new('в', PublicPageIndexing.MinBioLength);

    private static readonly JsonCityReference Cities = JsonCityReference.FromJson("""
        { "version": "v1", "cities": [ { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [] } ] }
        """);

    private static readonly JsonCatalogueReader Catalogue = JsonCatalogueReader.FromJson("""
        { "version": "v4",
          "directions": [
            { "key": "movement-body", "nameUk": "Рух", "nameEn": "Movement", "families": [
                { "key": "yoga", "nameUk": "Йога", "nameEn": "Yoga", "classesOfUk": "з йоги" } ] } ],
          "disciplines": [
            { "name": "Vinyasa", "element": "Wood", "nameUk": "Віньяса", "nameEn": "Vinyasa", "direction": "movement-body", "family": "yoga" } ] }
        """);

    private readonly CultureInfo _before = CultureInfo.CurrentUICulture;
    private readonly Dictionary<Guid, PractitionerProfile> _profiles = [];
    private readonly HashSet<Guid> _active = [];
    private readonly List<ClassCataloguePlaced> _placed = [];

    public ClassCataloguePeersTests() => CultureInfo.CurrentUICulture = new CultureInfo("uk");

    protected override void Dispose(bool disposing)
    {
        CultureInfo.CurrentUICulture = _before;
        base.Dispose(disposing);
    }

    private string Teacher(string slug, string name, string? bio = null, bool inWindow = true, int classes = 1, string city = "kyiv")
    {
        var actor = Guid.NewGuid();
        var profile = PractitionerProfile.Create(new PlatformActorId(actor), name);
        profile.AddDiscipline(new PractitionerDiscipline("Vinyasa", "Yoga", DisciplineElement.Wood));
        profile.SetBio(new PractitionerBio(bio ?? LongBio));
        _profiles[actor] = profile;
        if (inWindow)
            _active.Add(actor);

        for (var i = 0; i < classes; i++)
            _placed.Add(new ClassCataloguePlaced(city, "yoga",
                new PublicSlotDto(Guid.NewGuid(), Guid.NewGuid(), "Клас", Start, Start.AddHours(1), 10, name, actor, "Vinyasa", null, 30_000), null)
            { TeacherSlug = slug });
        return slug;
    }

    private IClassCataloguePeers Reader(params (string? City, string? Group, ClassCataloguePageState State, int Classes)[] pages)
    {
        var repository = Substitute.For<IPractitionerProfileRepository>();
        repository.GetByActorIdsAsync(Arg.Any<IReadOnlyList<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<PractitionerProfile>>([.. call.Arg<IReadOnlyList<PlatformActorId>>().Where(a => _profiles.ContainsKey(a.Value)).Select(a => _profiles[a.Value])]));
        var scopes = new ServiceCollection().AddSingleton(repository).BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
        var pageList = pages.Length == 0 ? [("kyiv", "yoga", ClassCataloguePageState.Indexable, 20)] : pages;
        return new ClassCataloguePeersReader(new Client(_placed), new Resolver(pageList), scopes, new FixedActivity(new PublicClassActivity(_active, new HashSet<Guid>())),
            Cities, Catalogue, Services.GetRequiredService<IDisciplineTaxonomyReader>(), Services.GetRequiredService<IStringLocalizer<PublicResource>>());
    }

    [Fact]
    public async Task ListsTheOtherTeachers_BiggestFirst_NeverTheTeacher_AndNamesTheGroupAndTheCity()
    {
        Teacher("olha", "Ольга Русіна", classes: 3);
        Teacher("olena", "Олена Коваль", classes: 2);
        Teacher("iryna", "Ірина Мельник", classes: 5);
        Teacher("taras", "Тарас Ткач", classes: 1);

        var peers = await Reader().ForTeacherAsync("olha", CancellationToken.None);

        Assert.Equal("Інші викладачі напряму «Йога» у Києві", peers!.Heading);
        Assert.Equal(["iryna", "olena", "taras"], peers.Teachers.Select(t => t.Slug));
        Assert.Equal("Ірина Мельник", peers.Teachers[0].Name);
    }

    [Fact]
    public async Task ShowsAtMostFour()
    {
        Teacher("me", "Я");
        for (var i = 0; i < 6; i++)
            Teacher($"t{i}", $"Викладач {i}", classes: 6 - i);

        var peers = await Reader().ForTeacherAsync("me", CancellationToken.None);

        Assert.Equal(["t0", "t1", "t2", "t3"], peers!.Teachers.Select(t => t.Slug));
    }

    [Fact]
    public async Task APeerWhosePageIsThin_IsLeftOut_AndTheBlockGoesWhenLessThanTwoRemain()
    {
        Teacher("me", "Я");
        Teacher("full", "Ольга Русіна");
        Teacher("short-bio", "Олена Коваль", bio: "Коротко.");
        var reader = Reader();

        Assert.Null(await reader.ForTeacherAsync("me", CancellationToken.None));

        Teacher("second", "Ірина Мельник");
        Assert.Equal(["full", "second"], (await reader.ForTeacherAsync("me", CancellationToken.None))!.Teachers.Select(t => t.Slug));
    }

    [Fact]
    public async Task APeerWithNoClassInTheWindow_IsLeftOut()
    {
        Teacher("me", "Я");
        Teacher("full", "Ольга Русіна");
        Teacher("gone", "Олена Коваль", inWindow: false);

        Assert.Null(await Reader().ForTeacherAsync("me", CancellationToken.None));
    }

    [Fact]
    public async Task OnlyTheTeachersOfTheSameCity_AreOfferedAndATeacherOnNoPageHasNoBlock()
    {
        Teacher("me", "Я");
        Teacher("a", "Ольга Русіна");
        Teacher("b", "Олена Коваль", city: "lviv");

        Assert.Null(await Reader().ForTeacherAsync("me", CancellationToken.None));
        Assert.Null(await Reader().ForTeacherAsync("nobody", CancellationToken.None));
        Assert.Null(await Reader(("kyiv", "yoga", ClassCataloguePageState.Absent, 0)).ForTeacherAsync("me", CancellationToken.None));
    }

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

    private sealed class FixedActivity(PublicClassActivity activity) : IPublicClassActivity
    {
        public Task<PublicClassActivity> GetAsync(CancellationToken cancellationToken) => Task.FromResult(activity);
    }
}
