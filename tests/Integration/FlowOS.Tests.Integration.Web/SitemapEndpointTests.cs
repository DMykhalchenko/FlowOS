using System.Net;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.ContentHub.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using FlowOS.Web.SEO;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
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
// #3753 — own IClassFixture<ScenarioWorld>, deliberately NOT the shared ScenarioCollection this assembly's
// other scenarios join: this suite seeds specific tenant/practitioner/content-page slugs it asserts
// against by exact URL, so it needs a database no other test's data can land in, not the load-saving
// shared container. ScenarioWorld.StartAsync already returns a fresh, unshared world per class fixture —
// this only stops opting further INTO the shared one.
public sealed class SitemapEndpointTests(ScenarioWorld world) : IClassFixture<ScenarioWorld>, IAsyncLifetime
{
    private const string BaseUrl = "https://sitemap.test";

    // xUnit constructs a FRESH SitemapEndpointTests (and runs its IAsyncLifetime) once per [Fact], while
    // `world` — the class fixture — is the SAME instance across every fact in this class. Seeding and
    // hitting /sitemap.xml naively in InitializeAsync therefore re-seeds the shared database on every
    // fact, and the second fact's insert collides on `ix_tenants_slug` with the first fact's row. Cache
    // the seed+fetch as a Lazy<Task> keyed by the shared world instance so it runs exactly once per class
    // run, however many facts share it; ConditionalWeakTable lets each world's entry go with it.
    // Caches the raw DOCUMENT rather than the parsed <loc> list: since #5635 a URL carries a lastmod
    // as well as an address, and a cache of addresses cannot answer a question about dates.
    private static readonly ConditionalWeakTable<ScenarioWorld, Lazy<Task<string>>> SitemapByWorld = new();

    private static readonly XNamespace SitemapNs = "http://www.sitemaps.org/schemas/sitemap/0.9";

    private string _document = string.Empty;
    private IReadOnlyList<string> _locations = [];

    public async ValueTask InitializeAsync()
    {
        _document = await SitemapByWorld.GetValue(
            world,
            w => new Lazy<Task<string>>(
                () => SeedAndFetchAsync(w), LazyThreadSafetyMode.ExecutionAndPublication)).Value;

        _locations = Urls().Select(url => url.Element(SitemapNs + "loc")!.Value).ToList();
    }

    private IEnumerable<XElement> Urls() =>
        XDocument.Parse(_document).Root!.Elements(SitemapNs + "url");

    /// <summary>The <c>lastmod</c> of one advertised URL, or null when it carries none.</summary>
    private string? LastModifiedOf(string loc) =>
        Urls().Single(url => url.Element(SitemapNs + "loc")!.Value == loc)
              .Element(SitemapNs + "lastmod")?.Value;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static async Task<string> SeedAndFetchAsync(ScenarioWorld world)
    {
        var activity = await SeedAsync(world);

        using var factory = new SitemapWebFactory(world.ConnectionString, activity);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/sitemap.xml");

        // Read the status before anything else: a 500 here is the #3658 shape, and every "does not
        // contain" assertion below would pass on an error page.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var xml = await response.Content.ReadAsStringAsync();

        // Parsed here purely to fail loudly on a malformed document at fetch time rather than inside
        // whichever test happens to read it first.
        _ = XDocument.Parse(xml);
        return xml;
    }

    /// <summary>
    /// The control for every other test in this class. A sweep that produced nothing would satisfy each
    /// "does not contain" assertion, and a sitemap listing one URL would look much like a correct one to
    /// an assertion that only checks for absences.
    /// </summary>
    // #9976 — the class catalogue is advertised page by page, and only the pages the resolver calls Indexable: a Thin page answers but is in no sitemap. The resolver is a fixed three-page world here
    // (the index and a city and a group Indexable, a second group Thin), so the assertion that the Thin one is absent is made against a sitemap that does hold its siblings.
    [Fact]
    public void Only_the_Indexable_pages_of_the_class_catalogue_are_advertised()
    {
        Assert.Contains(BaseUrl + "/classes", _locations);
        Assert.Contains(BaseUrl + "/classes/kyiv", _locations);
        Assert.Contains(BaseUrl + "/classes/kyiv/yoga", _locations);
        Assert.DoesNotContain(BaseUrl + "/classes/kyiv/pilates-barre", _locations);
    }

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
        Assert.Contains($"{BaseUrl}/s/syntez", _locations);
        Assert.Contains($"{BaseUrl}/s/syntez/classes", _locations);
    }

    // #4765 — the public storefront, same listable-studio predicate as classes.
    [Fact]
    public void Advertises_the_storefront_shop()
        => Assert.Contains($"{BaseUrl}/s/syntez/shop", _locations);

    [Fact]
    public void Advertises_published_content_hub_pages_of_both_kinds()
    {
        Assert.Contains($"{BaseUrl}/pages/syntez/pro-prostir", _locations);
        Assert.Contains($"{BaseUrl}/p/anna-yoga/pages/pro-zasnovnytsyu", _locations);
    }

    [Fact]
    public void Advertises_the_catalog_and_the_static_public_pages()
    {
        Assert.Contains($"{BaseUrl}/", _locations);
        Assert.Contains($"{BaseUrl}/practitioners", _locations);
        Assert.Contains($"{BaseUrl}/privacy", _locations);
        Assert.Contains($"{BaseUrl}/terms", _locations);
        Assert.Contains($"{BaseUrl}/offer", _locations);
        Assert.Contains($"{BaseUrl}/refund-policy", _locations);
        Assert.Contains($"{BaseUrl}/pricing", _locations);
        Assert.Contains($"{BaseUrl}/contacts", _locations);
        Assert.Contains($"{BaseUrl}/help", _locations);
        // #9893 — one entry per article of the help centre, from the embedded catalogue.
        Assert.Contains($"{BaseUrl}/help/create-series", _locations);

        // #5635 — these three answered 200 in production while absent from the sitemap, and this test
        // asserted "the static public pages" without them, so it was green the whole time. A list that
        // names its members can only assert what its author remembered; SitemapCoverageGuardTests is the
        // half that reads the routing table instead, and it is what stops the next one going missing.
        Assert.Contains($"{BaseUrl}/bring-flowos", _locations);
        Assert.Contains($"{BaseUrl}/feedback", _locations);
        Assert.Contains($"{BaseUrl}/data-deletion", _locations);
    }

    /// <summary>
    /// #5635 — <c>lastmod</c> where the content carries a real modification time, and nowhere else.
    /// </summary>
    /// <remarks>
    /// Both halves matter. A crawler that is told every URL changed at fetch time learns to ignore the
    /// field on this site, so the absence on undatable URLs is the load-bearing assertion, not the
    /// presence on datable ones.
    /// </remarks>
    [Fact]
    public void Dates_only_the_urls_whose_content_carries_a_modification_time()
    {
        Assert.NotNull(LastModifiedOf($"{BaseUrl}/pages/syntez/pro-prostir"));
        Assert.Null(LastModifiedOf($"{BaseUrl}/practitioners"));
        Assert.Null(LastModifiedOf($"{BaseUrl}/s/syntez"));
    }

    [Fact]
    public void Emits_neither_changefreq_nor_priority()
    {
        Assert.DoesNotContain("changefreq", _document, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("priority", _document, StringComparison.OrdinalIgnoreCase);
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
        Assert.DoesNotContain($"{BaseUrl}/s/quiet-studio/shop", _locations);
    }

    [Fact]
    public void Does_not_advertise_an_unpublished_content_page()
        => Assert.DoesNotContain($"{BaseUrl}/pages/syntez/chernetka", _locations);

    [Fact]
    public void Does_not_advertise_a_practitioner_profile_that_is_not_active()
    {
        // The defect neither the issue nor its reporter had spotted: the read carried NO status filter at
        // all, so every Draft, Suspended and Deleted profile was advertised — and `/p/{slug}` hides
        // exactly those. Every one of them was a recommendation to crawl a page with no content.
        Assert.DoesNotContain($"{BaseUrl}/p/borys-draft", _locations);
        Assert.DoesNotContain($"{BaseUrl}/p/kateryna-deleted", _locations);
    }

    // #6939 — SeedAndFetchAsync already asserts the 200: before the fix this document did not exist at
    // all, because reading the stored phone-shaped slug threw inside the converter. This asserts the
    // other half — a document that reads fine must still not advertise the number (#6937).
    [Fact]
    public void Reads_a_stored_phone_shaped_slug_without_failing_and_does_not_advertise_it()
    {
        Assert.DoesNotContain("380501234567", _document);
        Assert.Contains($"{BaseUrl}/p/anna-yoga", _locations);
    }

    // #5423 — the two halves of this pair must be read together; either alone passes for the wrong reason.
    [Fact]
    public void Does_not_advertise_a_practitioner_profile_belonging_to_an_internal_account()
    {
        // A service account that went through onboarding is Active and correctly slugged, so every filter
        // the sitemap had before this change waved it through. #4859/#4888 shipped a manual suspension
        // path for exactly this and the accounts were still public a week later — a remedy that needs
        // someone to remember it is not one.
        Assert.DoesNotContain($"{BaseUrl}/p/flowos-harness", _locations);
    }

    [Fact]
    public void Still_advertises_a_real_person_whose_address_shares_the_service_accounts_domain()
    {
        // THE NEGATIVE CASE, and the reason the marker exists at all. This profile's account is
        // `host@flowos.in.ua` — the shape of the reference studio's host on production, a real person at
        // the same domain as two service accounts. Any implementation that reaches for the address
        // instead of the marker hides them, and hiding a real teacher is a worse defect than the one
        // being fixed. This assertion is what makes that regression impossible to reintroduce quietly.
        Assert.Contains($"{BaseUrl}/p/oksana-host", _locations);
    }

    [Fact]
    public void Does_not_advertise_an_actor_page_whose_author_is_not_active()
        => Assert.DoesNotContain($"{BaseUrl}/p/borys-draft/pages/chernetka-avtora", _locations);

    // #10314 — a /p or /s page is advertised only when it is not thin. The window read is replaced by the activity this seed returns, so the facts say exactly who has a class:
    // every advertised page below has one, and the three «thin» rows are each missing exactly one half of the rule.
    [Fact]
    public void Does_not_advertise_a_profile_whose_bio_is_shorter_than_the_line()
        => Assert.DoesNotContain($"{BaseUrl}/p/short-bio", _locations);

    [Fact]
    public void Does_not_advertise_a_profile_with_a_bio_and_no_class_in_the_window()
        => Assert.DoesNotContain($"{BaseUrl}/p/no-class", _locations);

    [Fact]
    public void Does_not_advertise_a_listable_space_with_no_class_in_the_window()
    {
        Assert.DoesNotContain($"{BaseUrl}/s/empty-studio", _locations);
        Assert.DoesNotContain($"{BaseUrl}/s/empty-studio/classes", _locations);
        Assert.DoesNotContain($"{BaseUrl}/s/empty-studio/shop", _locations);
    }

    // #13859 — the IndexNow sweep in the real host over the real table: exactly the sitemap's addresses go out once, and a second sweep, in a new scope, has nothing to say.
    [Fact]
    public async Task The_IndexNow_sweep_announces_the_sitemap_once_and_remembers_it()
    {
        var submitter = new AcceptingSubmitter();
        using var factory = new SitemapWebFactory(world.ConnectionString, await SitemapActivityAsync());
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<FlowOS.Web.SEO.IndexNow.IIndexNowSubmitter>();
            services.AddSingleton<FlowOS.Web.SEO.IndexNow.IIndexNowSubmitter>(submitter);
        }));

        var first = await SweepAsync(host.Services);
        Assert.True(first > 0);
        Assert.Contains("/pricing", submitter.Paths);
        Assert.Contains("/en/pricing", submitter.Paths);
        Assert.Contains("/s/syntez", submitter.Paths);
        Assert.Contains("/p/anna-yoga", submitter.Paths);
        Assert.DoesNotContain("/p/borys-draft", submitter.Paths);
        Assert.Equal(_locations.Count, submitter.Paths.Count);

        submitter.Paths.Clear();
        Assert.Equal(0, await SweepAsync(host.Services));
        Assert.Empty(submitter.Paths);
    }

    private static async Task<int> SweepAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var entries = await SitemapEndpoints.CollectAsync(scope.ServiceProvider, CancellationToken.None);
        return await scope.ServiceProvider.GetRequiredService<FlowOS.Web.SEO.IndexNow.IndexNowSitemapAnnouncer>().AnnounceAsync(entries, CancellationToken.None);
    }

    private sealed class AcceptingSubmitter : FlowOS.Web.SEO.IndexNow.IIndexNowSubmitter
    {
        public List<string> Paths { get; } = [];

        public Task SubmitAsync(string path, CancellationToken ct) => SubmitManyAsync([path], ct);

        public Task<bool> SubmitManyAsync(IReadOnlyList<string> paths, CancellationToken ct)
        {
            Paths.AddRange(paths);
            return Task.FromResult(true);
        }
    }

    // The activity the seed returned, rebuilt from the seeded rows: the fixture caches only the document.
    private async Task<PublicClassActivity> SitemapActivityAsync()
    {
        await using var practitioner = new PractitionerDbContext(world.OptionsFor<PractitionerDbContext>());
        await using var platform = new PlatformDbContext(world.OptionsFor<PlatformDbContext>());
        var profiles = await practitioner.PractitionerProfiles.AsNoTracking().OrderBy(p => p.DisplayName).ToListAsync();
        var tenants = await platform.Tenants.AsNoTracking().OrderBy(t => t.Name).ToListAsync();

        return new PublicClassActivity(
            profiles.Where(p => p.DisplayName is "Anna Yoga" or "Borys Draft" or "FlowOS Harness" or "Oksana Host" or "Short Bio").Select(p => p.ActorId.Value).ToHashSet(),
            tenants.Where(t => t.Name is "Синтез Йога" or "Quiet Studio").Select(t => t.Id.Value).ToHashSet());
    }

    private static async Task<PublicClassActivity> SeedAsync(ScenarioWorld world)
    {
        var now = DateTimeOffset.UtcNow;

        var syntez = TenantId.New();
        var quiet = TenantId.New();
        var empty = TenantId.New();

        await using (var platform = new PlatformDbContext(world.OptionsFor<PlatformDbContext>()))
        {
            platform.Tenants.Add(Tenant.Create(syntez, "Синтез Йога", "syntez"));
            platform.Tenants.Add(Tenant.Create(quiet, "Quiet Studio", "quiet-studio"));
            platform.Tenants.Add(Tenant.Create(empty, "Empty Studio", "empty-studio"));
            await platform.SaveChangesAsync();
        }

        var annaActor = PlatformActorId.New();
        var borysActor = PlatformActorId.New();
        var shortBioActor = PlatformActorId.New();
        var noClassActor = PlatformActorId.New();

        // #5423 — the accounts behind the internal/real pair below. Both are real rows in AspNetUsers on
        // the same email domain; the ONLY difference between them is the marker, which is the whole claim
        // under test. The actor id IS the account id, which is what lets a mark on the account reach a
        // profile in another module.
        var harnessActor = await AddAccountAsync(
            world, "browser-tests@flowos.in.ua", "+380501110001", internalReason: "E2E browser harness");
        var hostActor = await AddAccountAsync(
            world, "host@flowos.in.ua", "+380501110002", internalReason: null);

        await using (var practitioner = new PractitionerDbContext(world.OptionsFor<PractitionerDbContext>()))
        {
            practitioner.PractitionerProfiles.Add(ActiveProfile(annaActor, "Anna Yoga", "anna-yoga"));
            practitioner.PractitionerProfiles.Add(DraftProfile(borysActor, "Borys Draft", "borys-draft"));
            practitioner.PractitionerProfiles.Add(DeletedProfile("Kateryna Deleted", "kateryna-deleted"));
            practitioner.PractitionerProfiles.Add(ActiveProfile(harnessActor, "FlowOS Harness", "flowos-harness"));
            practitioner.PractitionerProfiles.Add(ActiveProfile(hostActor, "Oksana Host", "oksana-host"));
            practitioner.PractitionerProfiles.Add(ActiveProfile(PlatformActorId.New(), "Legacy Phone Slug", "legacy-phone-slug"));
            practitioner.PractitionerProfiles.Add(ActiveProfile(shortBioActor, "Short Bio", "short-bio", new string('а', PublicPageIndexing.MinBioLength - 1)));
            practitioner.PractitionerProfiles.Add(ActiveProfile(noClassActor, "No Class", "no-class"));
            await practitioner.SaveChangesAsync();

            // #6939 — a row written before the phone rule existed (#6937) cannot be built through
            // SetSlug any more, so it is planted at the column, the way production holds it.
            await practitioner.Database.ExecuteSqlRawAsync(
                "update practitioner.practitioner_profiles set slug = '380501234567' where slug = 'legacy-phone-slug'");
        }

        await using (var contentHub = new ContentHubDbContext(world.OptionsFor<ContentHubDbContext>()))
        {
            // Published — and the reason `syntez` is listable at all, since it has no bookable class.
            var published = ContentPage.Create(syntez, Slug.Create("pro-prostir"), "Про простір", [Block(), Closing()], now);
            published.Publish(now);
            contentHub.ContentPages.Add(published);

            // Listable by the same rule as syntez (a published page), but with no class in the window.
            var emptyPage = ContentPage.Create(empty, Slug.Create("pro-prostir"), "Про простір", [Block(), Closing()], now);
            emptyPage.Publish(now);
            contentHub.ContentPages.Add(emptyPage);

            contentHub.ContentPages.Add(
                ContentPage.Create(syntez, Slug.Create("chernetka"), "Чернетка", [Block()], now));

            await contentHub.SaveChangesAsync();
        }

        await using (var platformPages = new ContentHubPlatformDbContext(world.OptionsFor<ContentHubPlatformDbContext>()))
        {
            var published = PlatformContentPage.Create(annaActor, Slug.Create("pro-zasnovnytsyu"), "Про засновницю", now);
            published.UpdateContent("Про засновницю", [Block(), Closing()], null, now);
            published.Publish(now);
            platformPages.PlatformContentPages.Add(published);

            // Published page, but its author's profile is Draft — so there is no public slug to build a
            // URL from, and the page has no address worth advertising.
            var orphaned = PlatformContentPage.Create(borysActor, Slug.Create("chernetka-avtora"), "Чернетка автора", now);
            orphaned.UpdateContent("Чернетка автора", [Block(), Closing()], null, now);
            orphaned.Publish(now);
            platformPages.PlatformContentPages.Add(orphaned);

            await platformPages.SaveChangesAsync();
        }

        return new PublicClassActivity(
            new HashSet<Guid> { annaActor.Value, borysActor.Value, harnessActor.Value, hostActor.Value, shortBioActor.Value },
            new HashSet<Guid> { syntez.Value, quiet.Value });
    }

    // #5423 — a real account row, marked or not, returning the actor id its profile is keyed by.
    private static async Task<PlatformActorId> AddAccountAsync(
        ScenarioWorld world, string email, string phone, string? internalReason)
    {
        await using var platform = new PlatformDbContext(world.OptionsFor<PlatformDbContext>());

        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create(phone), email);
        if (internalReason is not null)
            user.MarkInternal(internalReason);

        platform.Users.Add(user);
        await platform.SaveChangesAsync();

        return PlatformActorId.From(user.Id);
    }

    private static ContentBlock Block() => ContentBlock.CreateHeading(0, new HeadingPayload("Заголовок", 2));

    private static ContentBlock Closing() => ContentBlock.CreateCta(9, CtaPayload.Literal("Book a class", "/s/demo/classes"));

    private static readonly string LongBio = new('а', PublicPageIndexing.MinBioLength);

    private static PractitionerProfile ActiveProfile(PlatformActorId actorId, string name, string slug, string? bio = null)
    {
        var profile = PractitionerProfile.Create(actorId, name);
        profile.SetSlug(PractitionerSlug.From(slug));
        profile.SetBio(new PractitionerBio(bio ?? LongBio));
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

    private static PractitionerProfile DeletedProfile(string name, string slug)
    {
        var profile = ActiveProfile(PlatformActorId.New(), name, slug);
        profile.Delete();
        return profile;
    }

}

internal sealed class SitemapWebFactory(string connectionString, PublicClassActivity activity) : FlowOSWebFactory(connectionString)
{
    // Every module points at the one container. Only the contexts the sitemap reads have tables there;
    // the rest are never touched by this request, and a DbContext that is never resolved never connects.
    protected override void ConfigureContexts(IServiceCollection services)
    {
        services.RemoveAll<FlowOS.Web.ClassCatalogue.IClassCatalogueResolver>();
        services.AddSingleton<FlowOS.Web.ClassCatalogue.IClassCatalogueResolver>(new FixedCatalogue());
        services.RemoveAll<IPublicClassActivity>();
        services.AddSingleton<IPublicClassActivity>(new FixedClassActivity(activity));
        Repoint<PlatformDbContext>(services);
        Repoint<PractitionerDbContext>(services);
        Repoint<SchedulingDbContext>(services);
        Repoint<ContentHubDbContext>(services);
        Repoint<ContentHubPlatformDbContext>(services);
    }

    // So the assertions do not depend on the TestServer's host name.
    protected override IDictionary<string, string?> AdditionalConfiguration()
        => new Dictionary<string, string?> { ["Seo:BaseUrl"] = "https://sitemap.test" };
}

internal sealed class FixedCatalogue : FlowOS.Web.ClassCatalogue.IClassCatalogueResolver
{
    private static FlowOS.Web.ClassCatalogue.ClassCatalogueResolution Page(string? city, string? group, FlowOS.Web.ClassCatalogue.ClassCataloguePageState state) =>
        new(new FlowOS.Web.ClassCatalogue.ClassCatalogueTarget(city, group), state, 12, 4);

    public Task<FlowOS.Web.ClassCatalogue.ClassCatalogueResolution> ResolveAsync(FlowOS.Web.ClassCatalogue.ClassCatalogueTarget target, CancellationToken cancellationToken) =>
        Task.FromResult(Page(target.City, target.Group, FlowOS.Web.ClassCatalogue.ClassCataloguePageState.Indexable));

    public Task<IReadOnlyList<FlowOS.Web.ClassCatalogue.ClassCatalogueResolution>> ResolveAllAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<FlowOS.Web.ClassCatalogue.ClassCatalogueResolution>>(
        [
            Page(null, null, FlowOS.Web.ClassCatalogue.ClassCataloguePageState.Indexable),
            Page("kyiv", null, FlowOS.Web.ClassCatalogue.ClassCataloguePageState.Indexable),
            Page("kyiv", "yoga", FlowOS.Web.ClassCatalogue.ClassCataloguePageState.Indexable),
            Page("kyiv", "pilates-barre", FlowOS.Web.ClassCatalogue.ClassCataloguePageState.Thin),
        ]);
}

internal sealed class FixedClassActivity(PublicClassActivity activity) : IPublicClassActivity
{
    public Task<PublicClassActivity> GetAsync(CancellationToken cancellationToken) => Task.FromResult(activity);
}
