using System.Net;
using System.Xml.Linq;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.ContentHub.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Testcontainers.PostgreSql;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// What <c>/sitemap.xml</c> advertises, against a real database (#3726).
/// </summary>
/// <remarks>
/// <para>
/// Two things force this to a container rather than the in-memory provider its neighbours use. First,
/// the defect being fixed is about which rows are enumerated, and the predicates are the whole point —
/// an in-memory store with hand-placed rows would let a wrong predicate pass. Second, and decisive: the
/// in-memory provider translates ANY LINQ, while Npgsql does not. The sitemap answered HTTP 500 to every
/// request for as long as #3658 lasted because a converter-mapped value object cannot be projected
/// through <c>.Value</c> — and the unit suite over <c>SitemapGenerator</c> was green throughout. This
/// change adds four more cross-context reads; each one is a fresh chance to make that same mistake, and
/// only a real provider can say so.
/// </para>
/// <para>
/// The assertions come in pairs on purpose. A sitemap that lists everything would satisfy every
/// "contains" assertion below, so each inclusion is matched by an exclusion that the same over-broad
/// bug would break. This matters more than usual here: an advertised URL that renders "not found" is a
/// soft-404, and because a missing slug on the public surface still answers HTTP 200 (#3719), a search
/// engine indexes it as a real page rather than discarding it. Advertising too much is therefore not a
/// milder failure than advertising too little — it is a different, worse one.
/// </para>
/// </remarks>
[Trait("Category", "RequiresContainer")]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class SitemapEndpointTests : IAsyncLifetime
{
    private const string BaseUrl = "https://sitemap.test";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("flowos_sitemap_test")
        .WithUsername("test")
        .WithPassword("test")
        .Build();

    private SitemapWebFactory _factory = default!;
    private IReadOnlyList<string> _locations = [];

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        var connectionString = _postgres.GetConnectionString();

        // Each context's history table must match what its own Add<Module>Infrastructure pins, or EF
        // silently skips a migration whose id another context already recorded (#3692).
        await MigrateAsync(new PlatformDbContext(Options<PlatformDbContext>(connectionString, "public")));
        await MigrateAsync(new PractitionerDbContext(Options<PractitionerDbContext>(connectionString, "public")));
        await MigrateAsync(new SchedulingDbContext(Options<SchedulingDbContext>(connectionString, "public")));
        await MigrateAsync(new ContentHubDbContext(Options<ContentHubDbContext>(connectionString, "public")));
        await MigrateAsync(new ContentHubPlatformDbContext(
            new DbContextOptionsBuilder<ContentHubPlatformDbContext>()
                .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(
                    "__ef_migrations_history_platform", "content_hub"))
                .Options));

        await SeedAsync(connectionString);

        _factory = new SitemapWebFactory(connectionString);
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/sitemap.xml");

        // Read the status before anything else: a 500 here is the #3658 shape, and every "does not
        // contain" assertion below would pass on an error page.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var xml = await response.Content.ReadAsStringAsync();
        XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
        _locations = XDocument.Parse(xml)
            .Root!
            .Elements(ns + "url")
            .Select(url => url.Element(ns + "loc")!.Value)
            .ToList();
    }

    public async Task DisposeAsync()
    {
        _factory?.Dispose();
        await _postgres.DisposeAsync();
    }

    /// <summary>
    /// The control for every other test in this class. A sweep that produced nothing would satisfy each
    /// "does not contain" assertion, and a sitemap listing one URL would look much like a correct one to
    /// an assertion that only checks for absences.
    /// </summary>
    [Fact]
    public void The_sitemap_was_actually_produced_and_parsed()
    {
        Assert.NotEmpty(_locations);
        Assert.All(_locations, loc => Assert.StartsWith(BaseUrl + "/", loc, StringComparison.Ordinal));
        Assert.Distinct(_locations);
    }

    [Fact]
    public void Advertises_the_storefront_front_door_not_only_the_class_list()
    {
        // The regression this issue names: the sitemap pointed search at a studio's class list and never
        // at the studio itself, so the address we advertised was the one page that may legitimately be
        // empty on opening day.
        Assert.Contains($"{BaseUrl}/s/sintez", _locations);
        Assert.Contains($"{BaseUrl}/s/sintez/classes", _locations);
    }

    [Fact]
    public void Advertises_published_content_hub_pages_of_both_kinds()
    {
        Assert.Contains($"{BaseUrl}/pages/sintez/pro-prostir", _locations);
        Assert.Contains($"{BaseUrl}/p/anna-yoga/pages/pro-zasnovnytsyu", _locations);
    }

    [Fact]
    public void Advertises_the_catalog_and_the_static_public_pages()
    {
        Assert.Contains($"{BaseUrl}/", _locations);
        Assert.Contains($"{BaseUrl}/practitioners", _locations);
        Assert.Contains($"{BaseUrl}/privacy", _locations);
        Assert.Contains($"{BaseUrl}/terms", _locations);
    }

    [Fact]
    public void Advertises_an_active_practitioner_profile()
        => Assert.Contains($"{BaseUrl}/p/anna-yoga", _locations);

    // ---- the exclusions: each one is a URL the page itself would answer as "not found" ----

    [Fact]
    public void Does_not_advertise_a_studio_the_catalog_withholds()
    {
        // Active, but with no published page and no bookable class — so the catalog does not list it.
        // Before #3726 the sitemap enumerated every Active tenant, which meant an opt-in the catalog
        // honoured and the sitemap did not. An opt-in observed by one public surface of two is not one.
        Assert.DoesNotContain($"{BaseUrl}/s/quiet-studio", _locations);
        Assert.DoesNotContain($"{BaseUrl}/s/quiet-studio/classes", _locations);
    }

    [Fact]
    public void Does_not_advertise_an_unpublished_content_page()
        => Assert.DoesNotContain($"{BaseUrl}/pages/sintez/chernetka", _locations);

    [Fact]
    public void Does_not_advertise_a_practitioner_profile_that_is_not_active()
    {
        // The defect neither the issue nor its reporter had spotted: the read carried NO status filter at
        // all, so every Draft, Suspended and Deleted profile was advertised — and `/p/{slug}` hides
        // exactly those. Every one of them was a recommendation to crawl a page with no content.
        Assert.DoesNotContain($"{BaseUrl}/p/borys-draft", _locations);
        Assert.DoesNotContain($"{BaseUrl}/p/kateryna-suspended", _locations);
    }

    [Fact]
    public void Does_not_advertise_an_actor_page_whose_author_is_not_active()
        => Assert.DoesNotContain($"{BaseUrl}/p/borys-draft/pages/chernetka-avtora", _locations);

    private async Task SeedAsync(string connectionString)
    {
        var now = DateTimeOffset.UtcNow;

        var sintez = TenantId.New();
        var quiet = TenantId.New();

        await using (var platform = new PlatformDbContext(Options<PlatformDbContext>(connectionString, "public")))
        {
            platform.Tenants.Add(Tenant.Create(sintez, "Сінтез Йога", "sintez"));
            platform.Tenants.Add(Tenant.Create(quiet, "Quiet Studio", "quiet-studio"));
            await platform.SaveChangesAsync();
        }

        var annaActor = PlatformActorId.New();
        var borysActor = PlatformActorId.New();

        await using (var practitioner = new PractitionerDbContext(Options<PractitionerDbContext>(connectionString, "public")))
        {
            practitioner.PractitionerProfiles.Add(ActiveProfile(annaActor, "Anna Yoga", "anna-yoga"));
            practitioner.PractitionerProfiles.Add(DraftProfile(borysActor, "Borys Draft", "borys-draft"));
            practitioner.PractitionerProfiles.Add(SuspendedProfile("Kateryna Suspended", "kateryna-suspended"));
            await practitioner.SaveChangesAsync();
        }

        await using (var contentHub = new ContentHubDbContext(Options<ContentHubDbContext>(connectionString, "public")))
        {
            // Published — and the reason `sintez` is listable at all, since it has no bookable class.
            var published = ContentPage.Create(sintez, Slug.Create("pro-prostir"), "Про простір", [Block()], now);
            published.Publish(now);
            contentHub.ContentPages.Add(published);

            contentHub.ContentPages.Add(
                ContentPage.Create(sintez, Slug.Create("chernetka"), "Чернетка", [Block()], now));

            await contentHub.SaveChangesAsync();
        }

        await using (var platformPages = new ContentHubPlatformDbContext(
            new DbContextOptionsBuilder<ContentHubPlatformDbContext>().UseNpgsql(connectionString).Options))
        {
            var published = PlatformContentPage.Create(annaActor, Slug.Create("pro-zasnovnytsyu"), "Про засновницю", now);
            published.UpdateContent("Про засновницю", [Block()], null, now);
            published.Publish(now);
            platformPages.PlatformContentPages.Add(published);

            // Published page, but its author's profile is Draft — so there is no public slug to build a
            // URL from, and the page has no address worth advertising.
            var orphaned = PlatformContentPage.Create(borysActor, Slug.Create("chernetka-avtora"), "Чернетка автора", now);
            orphaned.UpdateContent("Чернетка автора", [Block()], null, now);
            orphaned.Publish(now);
            platformPages.PlatformContentPages.Add(orphaned);

            await platformPages.SaveChangesAsync();
        }
    }

    private static ContentBlock Block() => ContentBlock.CreateHeading(0, new HeadingPayload("Заголовок", 2));

    private static PractitionerProfile ActiveProfile(PlatformActorId actorId, string name, string slug)
    {
        var profile = PractitionerProfile.Create(actorId, name);
        profile.SetSlug(PractitionerSlug.From(slug));
        profile.AddDiscipline(new PractitionerDiscipline("Yoga", "Movement", DisciplineElement.Water));
        profile.Activate();
        return profile;
    }

    private static PractitionerProfile DraftProfile(PlatformActorId actorId, string name, string slug)
    {
        var profile = PractitionerProfile.Create(actorId, name);
        profile.SetSlug(PractitionerSlug.From(slug));
        return profile;
    }

    private static PractitionerProfile SuspendedProfile(string name, string slug)
    {
        var profile = ActiveProfile(PlatformActorId.New(), name, slug);
        profile.Suspend("test");
        return profile;
    }

    private static DbContextOptions<TContext> Options<TContext>(string connectionString, string historySchema)
        where TContext : DbContext
        => new DbContextOptionsBuilder<TContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", historySchema))
            .Options;

    private static async Task MigrateAsync(DbContext context)
    {
        await using (context)
            await context.Database.MigrateAsync();
    }
}

internal sealed class SitemapWebFactory : WebApplicationFactory<Program>
{
    private readonly string _connectionString;

    private readonly string _keyRoot =
        Path.Combine(Path.GetTempPath(), "flowos-sitemap-tests", Guid.NewGuid().ToString("N"));

    internal SitemapWebFactory(string connectionString) => _connectionString = connectionString;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(ConnectionStrings()));

        builder.ConfigureTestServices(services =>
        {
            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(_keyRoot, "dp-keys")))
                .SetApplicationName("FlowOS");

            // Config alone does NOT repoint the contexts, and the way it fails is silent: appsettings.json
            // declares `ConnectionStrings:Platform` as the empty string, and that empty value outranks the
            // in-memory source above — so the app registers Npgsql with no connection string and the first
            // query throws "The ConnectionString property has not been initialized" from deep inside a
            // repository, naming neither configuration nor the test. Re-registering the options here is
            // last-writer-wins and settles it. Every container-backed Web test in this project does the
            // same, for the same reason.
            Repoint<PlatformDbContext>(services);
            Repoint<PractitionerDbContext>(services);
            Repoint<SchedulingDbContext>(services);
            Repoint<ContentHubDbContext>(services);
            Repoint<ContentHubPlatformDbContext>(services);
        });
    }

    private void Repoint<TContext>(IServiceCollection services) where TContext : DbContext
    {
        services.RemoveAll<DbContextOptions<TContext>>();
        services.AddDbContext<TContext>(options => options.UseNpgsql(_connectionString));
    }

    // Every module points at the one container. Only the contexts the sitemap reads have tables there;
    // the rest are never touched by this request, and a DbContext that is never resolved never connects.
    // `Seo:BaseUrl` is set so the assertions do not depend on the TestServer's host name.
    private Dictionary<string, string?> ConnectionStrings() => new()
    {
        ["Seo:BaseUrl"] = "https://sitemap.test",
        ["ConnectionStrings:Platform"] = _connectionString,
        ["ConnectionStrings:Attendance"] = _connectionString,
        ["ConnectionStrings:Booking"] = _connectionString,
        ["ConnectionStrings:CRM"] = _connectionString,
        ["ConnectionStrings:ContentHub"] = _connectionString,
        ["ConnectionStrings:Gamification"] = _connectionString,
        ["ConnectionStrings:Integrations"] = _connectionString,
        ["ConnectionStrings:LearningPaths"] = _connectionString,
        ["ConnectionStrings:Memberships"] = _connectionString,
        ["ConnectionStrings:Notifications"] = _connectionString,
        ["ConnectionStrings:Payments"] = _connectionString,
        ["ConnectionStrings:Scheduling"] = _connectionString,
        ["ConnectionStrings:Shop"] = _connectionString,
        ["ConnectionStrings:Telegram"] = _connectionString,
    };

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_keyRoot))
            Directory.Delete(_keyRoot, recursive: true);
    }
}
