// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using Bunit;
using CataloguePage = FlowOS.Web.Components.Pages.Public.ClassCataloguePage;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.Platform;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #13234, D52-C16c — the preview a teacher's or a space's name opens, without leaving the catalogue.
public sealed class ClassCataloguePreviewTests : FlowOSTestContext
{
    private static readonly JsonCityReference Cities = JsonCityReference.FromJson(
        """{ "version": "v1", "cities": [ { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [] } ] }""");

    // Tuesday 10 November 2026, 10:00 in Kyiv.
    private static readonly DateTimeOffset Now = new(2026, 11, 10, 8, 0, 0, TimeSpan.Zero);

    private readonly CultureInfo _before = CultureInfo.CurrentUICulture;
    private IClassCatalogueClient _client = null!;

    public ClassCataloguePreviewTests() => CultureInfo.CurrentUICulture = new CultureInfo("uk");

    protected override void Dispose(bool disposing)
    {
        CultureInfo.CurrentUICulture = _before;
        base.Dispose(disposing);
    }

    private static ClassCatalogueRow Row(string title, int days, int? free = 8) =>
        new(Guid.NewGuid(), Now.AddDays(days).AddHours(9), Now.AddDays(days).AddHours(10), title, "yoga", "Марія", "prostir", "Простір",
            "вул. Хорива, 3", 35_000, false, "Vinyasa", FreeSeats: free, TeacherSlug: "maria");

    private static readonly ClassCataloguePeek Teacher = new(
        new ClassCataloguePeekTeacher("Марія Бондар", "Київ", 14, ["Хатха", "Віньяса"], true, []), null,
        [Row("Сьогодні ввечері", 0), Row("Завтра зранку", 1, free: 0), Row("Через сорок днів", 40)]);

    private static readonly ClassCataloguePeek Space = new(
        null, new ClassCataloguePeekSpace("Студія «Синтез»", "вул. Хорива, 3", "Київ", "kyiv", null, true, false), [Row("Сьогодні ввечері", 0)]);

    private IRenderedComponent<CataloguePage> Render(ClassCataloguePeek? teacher, ClassCataloguePeek? space = null, string query = "", string? group = "yoga")
    {
        var target = new ClassCatalogueTarget("kyiv", group);
        var rows = new ClassCataloguePageContent(target, [Row("Сьогодні ввечері", 0)], 1, 1, 35_000);
        _client = Substitute.For<IClassCatalogueClient>();
        _client.GetPageAsync(Arg.Any<ClassCatalogueTarget>(), Arg.Any<CancellationToken>()).Returns(rows);
        _client.GetCalendarAsync(Arg.Any<ClassCatalogueTarget>(), Arg.Any<CancellationToken>()).Returns(rows);
        _client.GetPlacedAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<ClassCataloguePlaced>>([]));
        _client.GetPeekAsync(new ClassCataloguePeekSubject(ClassCataloguePeekKind.Teacher, "maria"), Arg.Any<CancellationToken>()).Returns(teacher);
        _client.GetPeekAsync(new ClassCataloguePeekSubject(ClassCataloguePeekKind.Space, "prostir"), Arg.Any<CancellationToken>()).Returns(space);
        var resolved = new ClassCatalogueResolution(target, ClassCataloguePageState.Indexable, 12, 4);
        var resolver = Substitute.For<IClassCatalogueResolver>();
        resolver.ResolveAsync(target, Arg.Any<CancellationToken>()).Returns(resolved);
        resolver.ResolveAllAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<ClassCatalogueResolution>>([resolved]));
        Services.AddSingleton<ICityReference>(Cities);
        Services.AddSingleton(_client);
        Services.AddSingleton(resolver);
        Services.AddSingleton<TimeProvider>(new FixedClock(Now));
        Services.AddSingleton(new StudioTime(new ConfigurationBuilder().Build(), new FixedClock(Now)));
        Services.GetRequiredService<NavigationManager>().NavigateTo("/classes/kyiv" + (group is null ? null : "/" + group) + query);

        return Render<CataloguePage>(p => p.Add(c => c.City, "kyiv").Add(c => c.Group, group));
    }

    [Theory]
    [InlineData("", "a.cc-teacher")]
    [InlineData("?view=week", "a.cc-card-who[href='/p/maria']")]
    public void ATeachersName_OpensThePreview_AndKeepsItsLink(string query, string name)
    {
        var cut = Render(Teacher, query: query);

        Assert.Equal("/p/maria", cut.Find(name).GetAttribute("href"));
        cut.Find(name).Click();

        Assert.Equal("Марія Бондар", cut.Find(".cc-peek-name").TextContent);
        Assert.Equal("Викладач · Київ · 14 років", cut.Find(".cc-peek-role").TextContent);
        Assert.Equal("Хатха · Віньяса · онлайн", cut.Find(".cc-peek-line").TextContent);
        Assert.Equal("/p/maria", cut.Find("a.cc-peek-page").GetAttribute("href"));
        Assert.Equal(["Сьогодні", "Завтра", "20 груд."], cut.FindAll(".cc-peek-day").Select(d => d.TextContent));
    }

    [Fact]
    public void ACitysPage_OpensTheSamePreview()
    {
        var cut = Render(Teacher, group: null);

        cut.Find("a.cc-teacher").Click();

        Assert.Single(cut.FindAll(".cc-peek"));
    }

    [Fact]
    public void AClassOfThePreview_BooksInOneTap_AndAFullOneOffersTheQueue()
    {
        var cut = Render(Teacher);
        cut.Find("a.cc-teacher").Click();

        var keys = cut.FindAll("a.cc-peek-key");
        Assert.Equal($"/s/prostir/book/{Teacher.Rows[0].SlotId}", keys[0].GetAttribute("href"));
        Assert.Equal("Записатися, 350 ₴", keys[0].GetAttribute("aria-label"));
        Assert.Contains("cc-peek-key--queue", keys[1].ClassName, StringComparison.Ordinal);
    }

    [Fact]
    public void ASpacesName_ShowsItsAddressItsConditionsAndTheRoute()
    {
        var cut = Render(null, Space);

        cut.Find(".cc-space a.cc-name").Click();

        Assert.Equal("СС", cut.Find(".cc-peek-avatar").TextContent); // a quote mark is not an initial
        Assert.Equal("Київ", cut.Find(".cc-peek-role").TextContent);
        Assert.Equal("вул. Хорива, 3", cut.Find(".cc-peek-line").TextContent);
        Assert.Equal("Є укриття", cut.Find(".cc-peek-fact").TextContent.Trim());
        Assert.Single(cut.FindAll(".cc-peek-fact"));
        Assert.StartsWith("https://www.google.com/maps/dir/", cut.Find("a.cc-peek-route").GetAttribute("href"), StringComparison.Ordinal);
        Assert.Equal("Марія · 8 місць", cut.Find(".cc-peek-meta").TextContent);
    }

    [Fact]
    public void WithNothingToShow_TheNameFollowsItsLink()
    {
        var cut = Render(null);

        cut.Find("a.cc-teacher").Click();

        Assert.Empty(cut.FindAll(".cc-peek"));
        Assert.EndsWith("/p/maria", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    // The client: the classes of one space over the whole calendar window, past the fortnight the pages are made of and whatever city page asked.
    [Fact]
    public async Task ASpacesPreview_HoldsEveryClassOfItsOverTheCalendar()
    {
        var tenant = Guid.NewGuid();
        var place = new ListablePlaceRef(new TenantId(tenant), "prostir", "Простір", "вул. Хорива, 3", "Київ", LogoRef: "logo.abc");
        ClassCataloguePlaced Placed(int days, string city, ListablePlaceRef at) =>
            new(city, "yoga", new PublicSlotDto(Guid.NewGuid(), at.TenantId.Value, "Class", Now.AddDays(days), Now.AddDays(days).AddHours(1), 10, null, null, "Vinyasa", null, 30_000, null, "Class", "InPerson"), at);
        ClassCataloguePlaced[] calendar = [Placed(40, "kyiv", place), Placed(1, "online", place), Placed(2, "kyiv", new ListablePlaceRef(new TenantId(Guid.NewGuid()), "inshyi", "Інший", null, "Київ"))];
        var placement = new ClassCataloguePlacement(new ClassCatalogueSupply(Now, Now.AddDays(14), [], 0, 0, new Dictionary<string, int>(), []), [calendar[1]]) { Calendar = calendar };
        await using var cached = PublicReadCacheHost.Create();
        var cache = cached.GetRequiredService<HybridCache>();
        await cache.SetAsync("class-catalogue-placement", placement);
        var client = new ClassCatalogueClient(Substitute.For<IServiceScopeFactory>(), new FixedClock(Now), cache, NullLogger<ClassCatalogueClient>.Instance);

        var peek = await client.GetPeekAsync(new ClassCataloguePeekSubject(ClassCataloguePeekKind.Space, "prostir"), CancellationToken.None);
        var none = await client.GetPeekAsync(new ClassCataloguePeekSubject(ClassCataloguePeekKind.Space, "nema"), CancellationToken.None);

        Assert.Equal([calendar[1].Slot.SlotId, calendar[0].Slot.SlotId], peek!.Rows.Select(r => r.SlotId));
        Assert.Equal("kyiv", peek.Space!.City);
        Assert.Equal("logo.abc", peek.Space.LogoRef);
        Assert.Null(none);
    }

    [Fact]
    public async Task ATeachersPreview_HoldsTheirClassesAndWhereTheyGive()
    {
        var profile = PractitionerProfile.Create(new PlatformActorId(Guid.NewGuid()), "Марія Бондар");
        profile.AddDiscipline(new PractitionerDiscipline("Vinyasa", "Yoga", DisciplineElement.Wood));
        profile.Activate();
        var slug = profile.Slug.Value;
        var profiles = Substitute.For<IPractitionerProfileRepository>();
        profiles.FindBySlugAsync(Arg.Any<PractitionerSlug>(), Arg.Any<CancellationToken>()).Returns(profile);
        var services = new ServiceCollection();
        services.AddSingleton(profiles);
        services.AddSingleton<IPractitionerHiddenActors, AllVisiblePractitionerHiddenActors>();
        var taxonomy = Substitute.For<IDisciplineTaxonomyReader>();
        taxonomy.GetAll().Returns([]);
        services.AddSingleton(taxonomy);
        services.AddScoped<GetPublicProfileBySlugHandler>();
        var avatars = Substitute.For<FlowOS.Web.Profile.IPersonAvatarClient>();
        avatars.GetAsync(profile.ActorId, Arg.Any<CancellationToken>()).Returns("photo.abc");
        services.AddSingleton(avatars);
        await using var provider = services.BuildServiceProvider();

        var place = new ListablePlaceRef(new TenantId(Guid.NewGuid()), "prostir", "Простір", "вул. Хорива, 3", "Київ");
        ClassCataloguePlaced Placed(int days, string city, string? teacher, string? district = null) =>
            new(city, "yoga", new PublicSlotDto(Guid.NewGuid(), place.TenantId.Value, "Class", Now.AddDays(days), Now.AddDays(days).AddHours(1), 10, null, null, "Vinyasa", null, 30_000, null, "Class", "InPerson"), place)
            { TeacherSlug = teacher, District = district };
        ClassCataloguePlaced[] calendar = [Placed(40, "kyiv", slug, "podil"), Placed(1, "online", slug), Placed(2, "kyiv", "inshyi")];
        var placement = new ClassCataloguePlacement(new ClassCatalogueSupply(Now, Now.AddDays(14), [], 0, 0, new Dictionary<string, int>(), []), [calendar[1]]) { Calendar = calendar };
        await using var cached = PublicReadCacheHost.Create();
        var cache = cached.GetRequiredService<HybridCache>();
        await cache.SetAsync("class-catalogue-placement", placement);
        var client = new ClassCatalogueClient(provider.GetRequiredService<IServiceScopeFactory>(), new FixedClock(Now), cache, NullLogger<ClassCatalogueClient>.Instance);

        var peek = await client.GetPeekAsync(new ClassCataloguePeekSubject(ClassCataloguePeekKind.Teacher, slug), CancellationToken.None);

        Assert.Equal([calendar[1].Slot.SlotId, calendar[0].Slot.SlotId], peek!.Rows.Select(r => r.SlotId));
        Assert.Equal("Марія Бондар", peek.Teacher!.Name);
        Assert.Equal("photo.abc", peek.Teacher.PhotoRef);
        Assert.True(peek.Teacher.Online);
        Assert.Equal([new ClassCataloguePeekDistrict("kyiv", "podil")], peek.Teacher.Districts);
        Assert.Equal(["Vinyasa"], peek.Teacher.Disciplines);
    }

    [Fact]
    public void ThePreviewOfATeacher_ShowsTheirPhoto()
    {
        var teacher = Render(Teacher with { Teacher = Teacher.Teacher! with { PhotoRef = "photo.abc" } });
        teacher.Find("a.cc-teacher").Click();
        Assert.StartsWith("/media/photo.abc", teacher.Find(".cc-peek-avatar img").GetAttribute("src"), StringComparison.Ordinal);
    }

    [Fact]
    public void ThePreviewOfASpace_ShowsItsLogo()
    {
        var space = Render(null, Space with { Space = Space.Space! with { LogoRef = "logo.abc" } });
        space.Find(".cc-space a.cc-name").Click();
        Assert.StartsWith("/media/logo.abc", space.Find(".cc-peek-avatar img").GetAttribute("src"), StringComparison.Ordinal);
    }
}
