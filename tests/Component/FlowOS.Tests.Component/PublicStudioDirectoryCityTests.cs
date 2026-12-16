// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Web.Platform;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #11423 — «Київ» and «Киев» are one city: the filter offers one option and choosing it lists the spaces of both spellings.
public sealed class PublicStudioDirectoryCityTests
{
    private static readonly DateTimeOffset Anchor = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);

    private static Tenant Studio(string name, string? locality)
    {
        var tenant = Tenant.Create(TenantId.New(), name, name.ToLowerInvariant());
        tenant.ChangeAddress("test", null, locality, null, null, Anchor);
        return tenant;
    }

    private static JsonCityReference RealCities()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "config", "catalogues", "cities.json")))
            dir = Path.GetDirectoryName(dir);
        return JsonCityReference.FromJson(File.ReadAllText(Path.Combine(dir!, "config", "catalogues", "cities.json")));
    }

    private static PublicStudioDirectoryClient Client(IReadOnlyList<Tenant> tenants, IHallRepository? halls = null)
    {
        var tenantRepo = Substitute.For<ITenantRepository>();
        tenantRepo.ListActiveAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>(), Arg.Any<string?>())
            .Returns(call =>
            {
                var locality = (string?)call[3];
                var matching = tenants
                    .Where(t => locality is null || string.Equals(t.AddressLocality, locality, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                return Task.FromResult<(IReadOnlyList<Tenant>, int)>((matching.Skip((int)call[0]).Take((int)call[1]).ToList(), matching.Count));
            });

        var allIds = (IReadOnlySet<TenantId>)tenants.Select(t => t.Id).ToHashSet();
        var pages = Substitute.For<IContentPageRepository>();
        pages.ListTenantIdsWithPublishedPageAsync(Arg.Any<IReadOnlyCollection<TenantId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(allIds));
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.ListTenantIdsWithBookingOpenSlotAsync(
                Arg.Any<IReadOnlyCollection<TenantId>>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult((IReadOnlySet<TenantId>)new HashSet<TenantId>()));

        var services = new ServiceCollection();
        services.AddScoped(_ => tenantRepo);
        services.AddScoped(_ => pages);
        services.AddScoped(_ => slots);
        services.AddSingleton<ICityReference>(RealCities());
        if (halls is null)
        {
            halls = Substitute.For<IHallRepository>();
            halls.GetByTenantAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Hall>>([]));
        }

        services.AddScoped(_ => halls);
        services.AddScoped<GetHallsHandler>();
        services.AddScoped<IWithheldTenants>(_ => new NoWithheldTenants());
        return new PublicStudioDirectoryClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }

    private static List<Tenant> Tenants() =>
    [
        Studio("A", "Київ"),
        Studio("B", "Киев"),
        Studio("C", "Львів"),
        Studio("D", "Невідоме село"),
    ];

    [Fact]
    public async Task TheSpellingsOfOneCity_AreOneOption_UnderTheUkrainianName()
    {
        var localities = await Client(Tenants()).GetListableLocalitiesAsync(CancellationToken.None);

        Assert.Equal(["Київ", "Львів", "Невідоме село"], localities);
    }

    // #11449 (L1) — the city filter is read in the alphabet of the person: «Ірпінь» comes after «Алчевськ», not before it as its code point would put it (І is U+0406, А is U+0410).
    [Fact]
    public async Task TheCities_AreOrderedByTheUkrainianAlphabet_NotByCodePoint()
    {
        var before = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("uk");
        try
        {
            var localities = await Client([Studio("A", "Ірпінь"), Studio("B", "Алчевськ"), Studio("C", "Єнакієве")]).GetListableLocalitiesAsync(CancellationToken.None);

            Assert.Equal(["Алчевськ", "Єнакієве", "Ірпінь"], localities);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public async Task ChoosingTheCity_ListsTheSpacesOfEverySpelling()
    {
        var (items, hasMore) = await Client(Tenants()).GetListableStudiosAsync(take: 10, CancellationToken.None, addressLocality: "Київ");

        Assert.Equal(["A", "B"], items.Select(i => i.Name).Order());
        Assert.False(hasMore);
    }

    [Fact]
    public async Task ChoosingTheCity_CutsTheWindowAfterTheCityDecided()
    {
        var (items, hasMore) = await Client(Tenants()).GetListableStudiosAsync(take: 1, CancellationToken.None, addressLocality: "Київ");

        Assert.Single(items);
        Assert.True(hasMore);
    }

    [Fact]
    public async Task TheTenantIdsOfTheCity_CoverEverySpelling_AndAPlaceOutsideTheCatalogueStaysExact()
    {
        var tenants = Tenants();
        var client = Client(tenants);

        Assert.Equal(2, (await client.GetListableTenantIdsAsync("Киев", CancellationToken.None)).Count);
        Assert.Equal([tenants[3].Id], await client.GetListableTenantIdsAsync("Невідоме село", CancellationToken.None));
    }

    // #13032 — the catalogue card opens on the same photo as the space's page: its gallery first, then a hall's.
    [Fact]
    public async Task TheCover_IsTheFirstOfTheGallery_WithItsFocus()
    {
        var tenant = Studio("A", "Київ");
        tenant.AddGalleryItem(new MediaRef("u.a.front"));
        tenant.AddGalleryItem(new MediaRef("u.a.second"));
        tenant.SetCoverFocus(CoverFocus.From(0.25, 0.75));

        var (items, _) = await Client([tenant]).GetListableStudiosAsync(take: 10, CancellationToken.None);

        var card = Assert.Single(items);
        Assert.Equal("/media/u.a.front", card.CoverSrc);
        Assert.Equal((0.25, 0.75), (card.CoverFocusX, card.CoverFocusY));
    }

    [Fact]
    public async Task WithoutAGallery_TheCoverIsAHallsPhoto_AndWithNeitherThereIsNone()
    {
        var withHall = Studio("A", "Київ");
        var bare = Studio("B", "Київ");
        var hall = Hall.Create(withHall.Id, "Велика зала", 10, photoUrl: "/media/u.a.hall");
        var halls = Substitute.For<IHallRepository>();
        halls.GetByTenantAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<Hall>>((TenantId)call[0] == withHall.Id ? [hall] : []));

        var (items, _) = await Client([withHall, bare], halls).GetListableStudiosAsync(take: 10, CancellationToken.None);

        Assert.Equal("/media/u.a.hall", items[0].CoverSrc);
        Assert.Null(items[1].CoverSrc);
    }

    private sealed class NoWithheldTenants : IWithheldTenants
    {
        public Task<IReadOnlySet<TenantId>> WithheldAmongAsync(IReadOnlyCollection<TenantId> candidateIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<TenantId>>(new HashSet<TenantId>());

        public Task<bool> IsWithheldAsync(TenantId tenantId, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<bool> IsReviewAccountOfAsync(TenantId tenantId, Guid actorId, CancellationToken cancellationToken) => Task.FromResult(false);
    }
}
