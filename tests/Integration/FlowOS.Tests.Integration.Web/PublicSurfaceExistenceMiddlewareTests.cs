using FlowOS.Web;
using System.Net;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.ContentHub.Infrastructure.Persistence;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using FlowOS.Modules.LearningPaths.Infrastructure.Persistence;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using FlowOS.Modules.Messenger.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #3719 — the whole public storefront/profile/content-page surface answered HTTP 200 for a slug that
// does not exist. Two page-local fixes were tried and both failed against a REAL server (a component
// test cannot see either failure: bUnit never runs the real status-code-pages pipeline, and it renders a
// component directly rather than issuing an HTTP request). This is why the regression test for this bug
// has to be a real `WebApplicationFactory` request, not a component render — see
// `PublicSurfaceExistenceMiddleware`'s own comment for what the two failed attempts were.
//
// Every negative here carries its positive control in the SAME class, against the SAME running app: an
// assertion that a fake slug answers 404 would pass for a middleware that answers 404 to everything, so
// each route type also proves its real slug still answers 200 with a real body.
[Trait("Category", "RequiresContainer")]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
// #5256 — the world is a CLASS fixture: seven module migrations, a seeded studio and a host, built ONCE
// for this class rather than once per [Fact]. xUnit constructs a test class per test, so IAsyncLifetime
// on the class itself meant sixteen of each — 101 seconds for sixteen read-only assertions.
//
// Nothing here writes: every test asks the front door whether a slug exists, so one seeded world answers
// them all exactly as sixteen identical ones did.
public sealed class PublicSurfaceWorld : IAsyncLifetime
{
    // #4236 — was its own dedicated PostgreSqlContainer ("flowos_public404_test"), held as a private
    // field so xUnit re-created it for EACH of this class's [Fact]s. SharedPostgresContainer's
    // .WithReuse(true) collapses this to the SAME physical container every other integration-test
    // project asks for; a fresh GUID-suffixed database on it keeps every fact exactly as isolated as its
    // own dedicated container was.
    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_public404_test_" + Guid.NewGuid().ToString("N");

    public PublicSurfaceWebFactory Factory { get; private set; } = default!;

    public string ConnectionString { get; private set; } = "";

    public HttpClient Client { get; private set; } = default!;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        var connectionString = _postgres.GetConnectionString(_databaseName);

        await MigrateAsync(new PlatformDbContext(Options<PlatformDbContext>(connectionString)));
        await MigrateAsync(new PractitionerDbContext(Options<PractitionerDbContext>(connectionString)));
        await MigrateAsync(new SchedulingDbContext(Options<SchedulingDbContext>(connectionString)));
        await MigrateAsync(new ContentHubDbContext(Options<ContentHubDbContext>(connectionString)));
        // The practitioner page also lists the author's PLATFORM (actor-scoped) content pages, a
        // different context/table than the tenant-scoped one above — same split SitemapEndpointTests hits.
        await MigrateAsync(new ContentHubPlatformDbContext(
            new DbContextOptionsBuilder<ContentHubPlatformDbContext>()
                .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(
                    "__ef_migrations_history_platform", "content_hub"))
                .Options));
        // #3740 — the front door's Абонементи region now reads MembershipsDbContext through this same
        // request path (StudioPublicHomeClient → GetMembershipPlansHandler), which needs its table to
        // exist even though this test class asserts nothing about plans.
        await MigrateAsync(new MembershipsDbContext(Options<MembershipsDbContext>(connectionString)));
        // #4903 — the front door and class list now also read PaymentsDbContext (trial-offer mark,
        // StudioPublicHomeClient/PublicScheduleClient → GetTrialClassPolicyQueryHandler), same reason
        // as MembershipsDbContext above — its table must exist even though nothing here asserts on it.
        await MigrateAsync(new PaymentsDbContext(Options<PaymentsDbContext>(connectionString)));
        // #5456 — same reason: StudioClassesPage now reads IntegrationsDbContext (feed subscribe URL,
        // PublicScheduleClient.GetStudioFeedSubscribeUrlAsync → GetTenantFeedTokenForActorHandler)
        // from the same request path — its table must exist even though nothing here asserts on it.
        await MigrateAsync(new IntegrationsDbContext(Options<IntegrationsDbContext>(connectionString)));
        // #6793 — the studio front door now lists the teachers who rent its hall, read through
        // LeasingDbContext (StudioPublicHomeClient → leasing query) on the same request path.
        await MigrateAsync(new LeasingDbContext(Options<LeasingDbContext>(connectionString)));
        // #7572 — the practitioner profile page reads «В обране» from RelationshipsDbContext on the same request path.
        await MigrateAsync(new RelationshipsDbContext(Options<RelationshipsDbContext>(connectionString)));
        // #10243 — same reason: the «Зв'язок» of /p/{slug} reads the teacher's confirmed Instagram via MessengerDbContext.
        await MigrateAsync(new MessengerDbContext(Options<MessengerDbContext>(connectionString)));
        // #10318 — same reason: the teacher's held-class count is read through AttendanceDbContext.
        await MigrateAsync(new AttendanceDbContext(Options<AttendanceDbContext>(connectionString)));
        await MigrateAsync(new LearningPathsDbContext(Options<LearningPathsDbContext>(connectionString)));

        await SeedAsync(connectionString);

        ConnectionString = connectionString;
        Factory = new PublicSurfaceWebFactory(connectionString);
        Client = Factory.CreateClient();
    }

    public async ValueTask DisposeAsync()
    {
        Client?.Dispose();
        Factory?.Dispose();
        await _postgres.DisposeAsync();
    }

    private static async Task SeedAsync(string connectionString)
    {
        var now = DateTimeOffset.UtcNow;
        var realTenant = TenantId.New();

        await using (var platform = new PlatformDbContext(Options<PlatformDbContext>(connectionString)))
        {
            platform.Tenants.Add(Tenant.Create(realTenant, "Real Studio", "real-studio"));

            // #3898 — the tenant the renamed-slug redirect points AT. Named for the real rename because
            // the map in the middleware holds that one pair; a redirect to a slug no tenant holds would
            // be a 301 into a 404, which is what the second assertion of the test below checks it is not.
            platform.Tenants.Add(Tenant.Create(TenantId.New(), "Синтез", "syntez"));

            var suspended = Tenant.Create(TenantId.New(), "Suspended Studio", "suspended-studio");
            suspended.Suspend("test", "unpaid subscription", now);
            platform.Tenants.Add(suspended);

            await platform.SaveChangesAsync();
        }

        var realPractitionerActor = PlatformActorId.New();

        await using (var practitioner = new PractitionerDbContext(Options<PractitionerDbContext>(connectionString)))
        {
            practitioner.PractitionerProfiles.Add(ActiveProfile(realPractitionerActor, "Real Practitioner", "real-practitioner"));

            var draft = PractitionerProfile.Create(PlatformActorId.New(), "Draft Practitioner");
            draft.SetSlug(PractitionerSlug.From("draft-practitioner"));
            practitioner.PractitionerProfiles.Add(draft);

            await practitioner.SaveChangesAsync();
        }

        await using (var contentHub = new ContentHubDbContext(Options<ContentHubDbContext>(connectionString)))
        {
            var published = ContentPage.Create(realTenant, Slug.Create("about"), "Про нас", [Block(), Closing()], now);
            published.Publish(now);
            contentHub.ContentPages.Add(published);

            contentHub.ContentPages.Add(
                ContentPage.Create(realTenant, Slug.Create("draft-page"), "Чернетка", [Block()], now));

            await contentHub.SaveChangesAsync();
        }

        await using (var platformPages = new ContentHubPlatformDbContext(
            new DbContextOptionsBuilder<ContentHubPlatformDbContext>().UseNpgsql(connectionString).Options))
        {
            var page = PlatformContentPage.Create(realPractitionerActor, Slug.Create("about-me"), "About Real Practitioner", now);
            page.UpdateContent("About Real Practitioner", [Block(), Closing()], null, now);
            page.Publish(now);
            platformPages.PlatformContentPages.Add(page);

            await platformPages.SaveChangesAsync();
        }
    }

    private static ContentBlock Block() => ContentBlock.CreateHeading(0, new HeadingPayload("Заголовок", 2));

    private static ContentBlock Closing() => ContentBlock.CreateCta(9, CtaPayload.Literal("Book a class", "/s/demo/classes"));

    private static PractitionerProfile ActiveProfile(PlatformActorId actorId, string name, string slug)
    {
        var profile = PractitionerProfile.Create(actorId, name);
        profile.SetSlug(PractitionerSlug.From(slug));
        profile.AddDiscipline(new PractitionerDiscipline("Yoga", "Movement", DisciplineElement.Water));
        profile.Activate();
        return profile;
    }

    private static DbContextOptions<TContext> Options<TContext>(string connectionString) where TContext : DbContext
        => new DbContextOptionsBuilder<TContext>().UseNpgsql(connectionString).Options;

    private static async Task MigrateAsync(DbContext context)
    {
        await using (context)
            await context.Database.MigrateAsync();
    }
}

public sealed class PublicSurfaceExistenceMiddlewareTests(PublicSurfaceWorld world)
    : IClassFixture<PublicSurfaceWorld>
{
    private readonly HttpClient _client = world.Client;
    private readonly PublicSurfaceWebFactory _factory = world.Factory;

    [Fact]
    public async Task UnknownStudioSlug_AnswersHttp404_WhileTheRealOneAnswers200()
    {
        var real = await _client.GetAsync("/s/real-studio");
        var fake = await _client.GetAsync("/s/no-such-studio");

        Assert.Equal(HttpStatusCode.OK, real.StatusCode);
        var realBody = await real.Content.ReadAsStringAsync();
        Assert.Contains("Real Studio", realBody);

        Assert.Equal(HttpStatusCode.NotFound, fake.StatusCode);
        var fakeBody = await fake.Content.ReadAsStringAsync();
        Assert.NotEmpty(fakeBody);
        Assert.DoesNotContain("Real Studio", fakeBody);
    }

    [Fact]
    public async Task UnknownStudioClassesSlug_AnswersHttp404_WhileTheRealOneAnswers200()
    {
        var real = await _client.GetAsync("/s/real-studio/classes");
        var fake = await _client.GetAsync("/s/no-such-studio/classes");

        Assert.Equal(HttpStatusCode.OK, real.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, fake.StatusCode);
        Assert.NotEmpty(await fake.Content.ReadAsStringAsync());
    }

    // #4765 — the new StudioShopRoute joins the same studioMatch chain as classes/home; asserted
    // directly since a regex slip (e.g. matching "/shopping" or missing the trailing-slash case) would
    // otherwise only be caught by inspection.
    [Fact]
    public async Task UnknownStudioShopSlug_AnswersHttp404_WhileTheRealOneAnswers200()
    {
        var real = await _client.GetAsync("/s/real-studio/shop");
        var fake = await _client.GetAsync("/s/no-such-studio/shop");

        Assert.Equal(HttpStatusCode.OK, real.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, fake.StatusCode);
        Assert.NotEmpty(await fake.Content.ReadAsStringAsync());
    }

    // #10314 — the fixture has no class at all and no bio, so the real studio and the real teacher are both thin: they answer 200, and say
    // «noindex, follow» in the header and in the rendered head. The control is a public page outside the rule, which carries neither.
    [Theory]
    [InlineData("/s/real-studio")]
    [InlineData("/s/real-studio/classes")]
    [InlineData("/p/real-practitioner")]
    public async Task ThinStudioOrTeacherPage_Answers200_AndSaysNoindexFollow_InHeaderAndHead(string path)
    {
        var response = await _client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.TryGetValues("X-Robots-Tag", out var robots));
        Assert.Equal(FlowOS.Web.SEO.PublicPageIndexing.ThinDirective, Assert.Single(robots));
        Assert.Contains($"<meta name=\"robots\" content=\"{FlowOS.Web.SEO.PublicPageIndexing.ThinDirective}\"", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task APageOutsideTheThinRule_CarriesNoThinDirective()
    {
        var response = await _client.GetAsync("/pricing");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains("X-Robots-Tag"));
        Assert.DoesNotContain($"content=\"{FlowOS.Web.SEO.PublicPageIndexing.ThinDirective}\"", await response.Content.ReadAsStringAsync());
    }

    // D32-K-E3 (DEC-292, #7532) — the one exception to «a suspended tenant answers like an unknown one»: the HOME of a suspended space answers 200 and tells its visitor (the page says «зараз не приймає
    // записи»); every deeper address of it stays the public 404, exactly as for a slug nobody holds.
    [Fact]
    public async Task SuspendedStudio_HomeAnswersItsNotice_WhileTheDeeperAddressesStayA404()
    {
        var home = await _client.GetAsync("/s/suspended-studio");
        var classes = await _client.GetAsync("/s/suspended-studio/classes");
        var shop = await _client.GetAsync("/s/suspended-studio/shop");

        Assert.Equal(HttpStatusCode.OK, home.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, classes.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, shop.StatusCode);
    }

    [Fact]
    public async Task UnknownPractitionerSlug_AnswersHttp404_WhileTheRealOneAnswers200()
    {
        var real = await _client.GetAsync("/p/real-practitioner");
        var fake = await _client.GetAsync("/p/no-such-practitioner");

        Assert.Equal(HttpStatusCode.OK, real.StatusCode);
        var realBody = await real.Content.ReadAsStringAsync();
        Assert.Contains("Real Practitioner", realBody);

        Assert.Equal(HttpStatusCode.NotFound, fake.StatusCode);
    }

    // #5229 — a slug that is not even WELL-FORMED. The route captures `[^/]+`, so these reach the
    // middleware exactly like any other value; before the fix each one threw, because the repository
    // parsed the raw string inside its EF query predicate and EF re-wrapped the throw as its own
    // "LINQ parameter expression" message. A crawler, a stale bookmark or a typo produced a 500 with an
    // internal string in it, on an anonymous surface. Malformed and unknown must be indistinguishable:
    // telling them apart would also say which shapes are reservable.
    [Theory]
    [InlineData("/p/ab")]                    // shorter than the minimum
    [InlineData("/p/-leading-hyphen")]
    [InlineData("/p/trailing-hyphen-")]
    [InlineData("/p/under_score")]
    [InlineData("/p/спец")]                  // non-ASCII
    [InlineData("/p/ab/pages/whatever")]     // the same, on the content-page route
    public async Task MalformedPractitionerSlug_AnswersHttp404_NotAnInternalError(string path)
    {
        var response = await _client.GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        // The status alone would pass if the page 404'd for an unrelated reason, so also assert the
        // body carries none of the EF wrapper's vocabulary — that string is what a visitor saw.
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("LINQ", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Exception", body, StringComparison.OrdinalIgnoreCase);
    }

    // A Draft profile has a slug but is not yet public — same 404 as a slug nobody ever claimed, or the
    // route would leak which unclaimed-looking slugs are actually reserved (spec → Pre-Намір / not found).
    [Fact]
    public async Task DraftPractitionerProfile_AnswersHttp404_SameAsAnUnknownSlug()
    {
        var response = await _client.GetAsync("/p/draft-practitioner");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // #3719 review (Yoda) — a fifth anonymous surface, `/p/{ActorSlug}/pages/{PageSlug}`, was missing
    // from the first version of the middleware and measured live on staging still answering 200 for
    // BOTH an unknown page slug under a real practitioner AND an unknown actor entirely — the exact
    // case the issue's own title names ("...for a studio OR PRACTITIONER that does not exist").
    [Fact]
    public async Task UnknownPractitionerContentPageSlug_AnswersHttp404_WhileTheRealOneAnswers200()
    {
        var real = await _client.GetAsync("/p/real-practitioner/pages/about-me");
        var unknownPage = await _client.GetAsync("/p/real-practitioner/pages/no-such-page");
        var unknownActor = await _client.GetAsync("/p/no-such-practitioner/pages/whatever");

        Assert.Equal(HttpStatusCode.OK, real.StatusCode);
        var realBody = await real.Content.ReadAsStringAsync();
        Assert.Contains("About Real Practitioner", realBody);

        Assert.Equal(HttpStatusCode.NotFound, unknownPage.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknownActor.StatusCode);
    }

    [Fact]
    public async Task UnknownContentPageSlug_AnswersHttp404_WhileTheRealOneAnswers200()
    {
        var real = await _client.GetAsync("/pages/real-studio/about");
        var fake = await _client.GetAsync("/pages/real-studio/no-such-page");

        Assert.Equal(HttpStatusCode.OK, real.StatusCode);
        var realBody = await real.Content.ReadAsStringAsync();
        // Non-ASCII page text renders as numeric character references in the static-SSR output, so this
        // checks for the real-content wrapper class rather than the (correctly encoded) title text.
        Assert.Contains("pub-content-title", realBody);

        Assert.Equal(HttpStatusCode.NotFound, fake.StatusCode);
    }

    // A real tenant with a page slug it never published — same 404 as a tenant that does not exist at
    // all, so a stranger cannot use the status line to fingerprint which slugs are reserved-but-draft.
    [Fact]
    public async Task UnpublishedContentPage_AnswersHttp404_SameAsAnUnknownTenant()
    {
        var real = await _client.GetAsync("/pages/real-studio/draft-page");
        var fake = await _client.GetAsync("/pages/no-such-tenant/whatever");

        Assert.Equal(HttpStatusCode.NotFound, real.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, fake.StatusCode);
    }

    // #4380 — PublicSurfaceExistenceMiddleware is registered before UseFlowOsRequestLocalization ran (it
    // must short-circuit before Blazor renders anything), so its IStringLocalizer<PublicResource>
    // resolved against whatever culture was ambient rather than the visitor's — always the English
    // (neutral resx) body, cookie or not. Both directions are asserted in one test against the SAME
    // unknown slug: a middleware that always answers Ukrainian (the app default) would pass only the
    // first assertion, and one that ignores the cookie entirely would fail both.
    [Fact]
    public async Task Unknown404Body_IsLocalizedPerTheVisitorsCultureCookie_NotAlwaysEnglish()
    {
        using var ukrainianClient = _factory.CreateClient();
        ukrainianClient.DefaultRequestHeaders.Add(
            "Cookie",
            $"{CookieRequestCultureProvider.DefaultCookieName}={CookieRequestCultureProvider.MakeCookieValue(new RequestCulture("uk"))}");

        using var englishClient = _factory.CreateClient();
        englishClient.DefaultRequestHeaders.Add(
            "Cookie",
            $"{CookieRequestCultureProvider.DefaultCookieName}={CookieRequestCultureProvider.MakeCookieValue(new RequestCulture("en"))}");

        var ukrainianBody = await (await ukrainianClient.GetAsync("/s/no-such-studio")).Content.ReadAsStringAsync();
        var englishBody = await (await englishClient.GetAsync("/s/no-such-studio")).Content.ReadAsStringAsync();

        Assert.Contains("Цієї сторінки не існує", ukrainianBody);
        Assert.DoesNotContain("This page", ukrainianBody);

        Assert.Contains("This page", englishBody);
        Assert.DoesNotContain("Цієї сторінки не існує", englishBody);
    }

    // Routes this middleware does not govern must be entirely unaffected — a booking route is
    // [Authorize] and answers its own redirect regardless of slug validity, never this middleware's 404.
    [Fact]
    public async Task RoutesOutsideTheFourGovernedShapes_AreNotTouched()
    {
        using var noRedirectClient = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var booking = await noRedirectClient.GetAsync($"/s/no-such-studio/book/{Guid.NewGuid()}");

        Assert.NotEqual(HttpStatusCode.NotFound, booking.StatusCode);
    }

    // #9973 — an unknown route answered 302 -> /error/404 -> 200: a soft 404 a crawler indexes as a real page.
    // It now answers 404 where it stands, with the noindex not-found body and no redirect. The positive
    // control is in the same test (the home page, the same client): a pipeline that answered 404 to
    // everything would pass the negatives alone.
    [Theory]
    [InlineData("/classes")]
    [InlineData("/no-such-file.txt")]
    [InlineData("/no/such/route/at/all")]
    public async Task UnknownRoute_Answers404InPlace_WithNoRedirectAndNoindex(string path)
    {
        using var noRedirectClient = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var unknown = await noRedirectClient.GetAsync(path);
        var home = await noRedirectClient.GetAsync("/");

        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Null(unknown.Headers.Location);
        Assert.Contains("noindex", unknown.Headers.GetValues("X-Robots-Tag"));
        Assert.Contains("noindex", await unknown.Content.ReadAsStringAsync());
        Assert.NotEqual(HttpStatusCode.NotFound, home.StatusCode);
    }

    [Fact]
    public async Task UnknownHelpArticle_Answers404WithNoindex_AndARealOneStill200()
    {
        var real = _factory.Services.GetRequiredService<FlowOS.Web.Help.IHelpCatalogue>().All[0].Slug;
        using var noRedirectClient = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var unknown = await noRedirectClient.GetAsync("/help/nope");
        var known = await noRedirectClient.GetAsync($"/help/{real}");

        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Contains("noindex", unknown.Headers.GetValues("X-Robots-Tag"));
        Assert.Equal(HttpStatusCode.OK, known.StatusCode);
    }

    [Fact]
    public async Task Discover_Answers301ToThePractitionersCatalogue_KeepingTheQuery()
    {
        using var noRedirectClient = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var plain = await noRedirectClient.GetAsync("/discover");
        var withQuery = await noRedirectClient.GetAsync("/discover?q=yoga");

        Assert.Equal(HttpStatusCode.MovedPermanently, plain.StatusCode);
        Assert.Equal("/practitioners", plain.Headers.Location?.ToString());
        Assert.Equal("/practitioners?q=yoga", withQuery.Headers.Location?.ToString());
    }

    // #9987 (a DAST finding, #9892) — measured on staging, a page that sets the antiforgery cookie sent it WITHOUT Secure. A deployed environment now
    // states its requests are https, so the attribute follows from what is true. This client talks plain http with no forwarded header — the state the app
    // was measured in — against the same database as every other test here, in the Staging environment. The control in the same test: the cookie is there,
    // and the same page in the "Test" environment (plain http on purpose) sends it without the flag, so the flag is not a side effect of the host.
    [Fact]
    public async Task AStagingHost_SendsTheAntiforgeryCookieSecure_EvenForAPlainHttpRequest_AndATestHostDoesNot()
    {
        static List<string> Antiforgery(HttpResponseMessage response) =>
            response.Headers.TryGetValues("Set-Cookie", out var values)
                ? values.Where(c => c.Contains(".AspNetCore.Antiforgery", StringComparison.Ordinal)).ToList()
                : [];

        await using var staging = new PublicSurfaceWebFactory(world.ConnectionString, "Staging");
        using var stagingClient = staging.CreateClient();
        var onStaging = await stagingClient.GetAsync("/pricing");
        // A fresh client: the class shares one, and a client that already holds the cookie is not sent it again.
        using var testClient = _factory.CreateClient();
        var onTest = await testClient.GetAsync("/pricing");

        Assert.Equal(HttpStatusCode.OK, onStaging.StatusCode);
        Assert.NotEmpty(Antiforgery(onStaging));
        Assert.All(Antiforgery(onStaging), c => Assert.Contains("secure", c, StringComparison.OrdinalIgnoreCase));
        Assert.NotEmpty(Antiforgery(onTest));
        Assert.All(Antiforgery(onTest), c => Assert.DoesNotContain("secure", c, StringComparison.OrdinalIgnoreCase));
    }

    // #9986 (a DAST finding, #9892) — a rendered page carried TWO Content-Security-Policy headers: ours, and Blazor's own `frame-ancestors 'self'`. Two policies
    // intersect, so Blazor's would have beaten the studio origins the booking widget's framed page declares. A response carries one policy, and it is ours.
    [Theory]
    [InlineData("/")]
    [InlineData("/pricing")]
    [InlineData("/practitioners")]
    [InlineData("/s/real-studio")]
    public async Task ARenderedPage_CarriesOneContentSecurityPolicy_TheApplications(string path)
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync(path);
        var policies = response.Headers.TryGetValues("Content-Security-Policy", out var values) ? values.ToList() : [];

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var policy = Assert.Single(policies);
        Assert.StartsWith("default-src 'none'", policy);
        Assert.Contains("frame-ancestors 'none'", policy);
    }

    // #3898 — the reference studio's slug was corrected from `sintez` to `syntez`, and the old address is
    // the one printed in its Instagram/Facebook bios. It must move, not break: the same branch that would
    // have written the 404 answers 301 instead, carrying the rest of the path (deep links keep their
    // destination) and the query string. The control is in the same test: a slug that was never renamed
    // still gets the 404 — a middleware that redirected everything would pass the first assertion alone.
    [Theory]
    [InlineData("/s/sintez", "/s/syntez")]
    [InlineData("/s/sintez/classes", "/s/syntez/classes")]
    [InlineData("/pages/sintez/pro-prostir", "/pages/syntez/pro-prostir")]
    [InlineData("/s/SINTEZ?utm_source=instagram", "/s/syntez?utm_source=instagram")]
    public async Task RenamedStudioSlug_Answers301ToTheNewAddress(string requested, string expected)
    {
        using var noRedirectClient = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var moved = await noRedirectClient.GetAsync(requested);
        var neverRenamed = await noRedirectClient.GetAsync("/s/no-such-studio");

        Assert.Equal(HttpStatusCode.MovedPermanently, moved.StatusCode);
        Assert.Equal(expected, moved.Headers.Location?.ToString());
        Assert.Equal(HttpStatusCode.NotFound, neverRenamed.StatusCode);
    }

    // The redirect above is worth nothing if it lands on a 404 — the tenant it names must be the one that
    // answers. Followed end to end, against the real app, for the storefront the studio's links point at.
    [Fact]
    public async Task RenamedStudioSlug_FollowedThrough_AnswersTheStudioItself()
    {
        var followed = await _client.GetAsync("/s/sintez");

        Assert.Equal(HttpStatusCode.OK, followed.StatusCode);
        Assert.Equal("/s/syntez", followed.RequestMessage?.RequestUri?.AbsolutePath);
    }


    // #9977 — one business is ONE entity on both pages that describe it: the front door and /s/{slug}/classes carry a LocalBusiness with the SAME @id, read out of the prerendered HTML (not a component render),
    // so what a crawler reads is what is asserted. The studio seeded here has no coordinates or picture, so those properties must be absent rather than empty.
    [Fact]
    public async Task TheFrontDoorAndTheClassesPage_CarryOneLocalBusiness_WithTheSameId()
    {
        var home = await BusinessJsonLdAsync("/s/real-studio");
        var classes = await BusinessJsonLdAsync("/s/real-studio/classes");

        Assert.EndsWith("/s/real-studio#business", home.GetProperty("@id").GetString());
        Assert.Equal(home.GetProperty("@id").GetString(), classes.GetProperty("@id").GetString());
        Assert.Equal("Real Studio", home.GetProperty("name").GetString());
        Assert.Equal(home.GetProperty("url").GetString(), classes.GetProperty("url").GetString());
        foreach (var absent in new[] { "geo", "image", "sameAs" })
        {
            Assert.False(home.TryGetProperty(absent, out _), $"{absent} must be omitted when the studio has no data for it");
            Assert.False(classes.TryGetProperty(absent, out _), $"{absent} must be omitted when the studio has no data for it");
        }
    }

    // #9977 — the person's own page names them as a ProfilePage whose mainEntity is a Person with an @id of its own, read out of the PRERENDERED HTML; knowsAbout is in the page's language, not the stored discipline key.
    [Fact]
    public async Task ThePractitionersPage_IsAProfilePage_WithAPersonOfItsOwnId_AndKnowsAboutInTheDisplayLanguage()
    {
        var response = await _client.GetAsync("/p/real-practitioner");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        var page = System.Text.RegularExpressions.Regex.Matches(html, "<script type=\"application/ld(?:\\+|&#x2B;)json\"[^>]*>(.*?)</script>", System.Text.RegularExpressions.RegexOptions.Singleline)
            .Select(m => System.Text.Json.JsonElement.Parse(m.Groups[1].Value))
            .Single(doc => doc.GetProperty("@type").GetString() == "ProfilePage");

        var person = page.GetProperty("mainEntity");
        Assert.Equal("Person", person.GetProperty("@type").GetString());
        Assert.EndsWith("/p/real-practitioner#person", person.GetProperty("@id").GetString());
        Assert.Equal("Real Practitioner", person.GetProperty("name").GetString());
        var knows = person.GetProperty("knowsAbout").EnumerateArray().Select(e => e.GetString()).ToList();
        Assert.NotEmpty(knows);
        Assert.DoesNotContain("Yoga", knows);
        Assert.False(person.TryGetProperty("sameAs", out _), "no accounts were set, so sameAs must be omitted");
    }

    // #10316 — the breadcrumb markup of a teacher's page has the directory between the home page and the teacher: Головна › Викладачі › name, read out of the prerendered HTML.
    [Fact]
    public async Task ThePractitionersBreadcrumb_PassesThroughTheDirectory()
    {
        var docs = await AllJsonLdAsync("/p/real-practitioner");

        var crumbs = docs.Single(d => d.GetProperty("@type").GetString() == "BreadcrumbList").GetProperty("itemListElement").EnumerateArray().ToList();
        Assert.Equal(3, crumbs.Count);
        Assert.EndsWith("/practitioners", crumbs[1].GetProperty("item").GetString());
        Assert.EndsWith("/p/real-practitioner", crumbs[2].GetProperty("item").GetString());
        Assert.Equal("Real Practitioner", crumbs[2].GetProperty("name").GetString());
    }

    // #13859 — the four public pages one level below home name that level in the markup, in the page's own language.
    [Theory]
    [InlineData("/s/real-studio", "/", "/s/real-studio", "Real Studio")]
    [InlineData("/practitioners", "/", "/practitioners", "Викладачі")]
    [InlineData("/partners", "/", "/partners", "Партнерам")]
    [InlineData("/pricing", "/", "/pricing", "Тарифи")]
    [InlineData("/en/pricing", "/en", "/en/pricing", "Pricing")]
    public async Task APageOneLevelBelowHome_HasATwoStepBreadcrumb(string path, string home, string self, string name)
    {
        var docs = await AllJsonLdAsync(path);

        var crumbs = docs.Single(d => d.GetProperty("@type").GetString() == "BreadcrumbList").GetProperty("itemListElement").EnumerateArray().ToList();
        Assert.Equal(2, crumbs.Count);
        Assert.Equal(home, new Uri(crumbs[0].GetProperty("item").GetString()!).AbsolutePath);
        Assert.Equal(self, new Uri(crumbs[1].GetProperty("item").GetString()!).AbsolutePath);
        Assert.Equal(name, crumbs[1].GetProperty("name").GetString());
    }

    // #13866 — the title a search result shows says what FlowOS does and for whom, and the share card repeats it.
    [Theory]
    [InlineData("/", "FlowOS — програма для студій і викладачів: розклад, запис, оплати")]
    [InlineData("/en", "FlowOS — scheduling, booking and payments for studios and teachers")]
    [InlineData("/pricing", "Тарифи для студій і викладачів — FlowOS")]
    [InlineData("/en/pricing", "Pricing for studios and teachers — FlowOS")]
    public async Task TheTitle_SaysWhatFlowOSIs_AndTheShareCardRepeatsIt(string path, string title)
    {
        var response = await _client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(title, Decoded(html, "<title>([^<]*)</title>"));
        Assert.Equal(title, Decoded(html, "<meta property=\"og:title\" content=\"([^\"]*)\""));
        Assert.InRange(title.Length, 1, 70);
    }

    private static string Decoded(string html, string pattern) =>
        WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Match(html, pattern).Groups[1].Value);

    private async Task<List<System.Text.Json.JsonElement>> AllJsonLdAsync(string path)
    {
        var response = await _client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        return System.Text.RegularExpressions.Regex.Matches(html, "<script type=\"application/ld(?:\\+|&#x2B;)json\"[^>]*>(.*?)</script>", System.Text.RegularExpressions.RegexOptions.Singleline)
            .Select(m => System.Text.Json.JsonElement.Parse(m.Groups[1].Value))
            .ToList();
    }

    // #9977 — the landing names the platform (Organization + WebSite, both spellings), read out of the prerendered HTML.
    [Fact]
    public async Task TheLanding_NamesThePlatform_AsAnOrganizationAndAWebSite()
    {
        var docs = await AllJsonLdAsync("/");

        var org = docs.Single(d => d.GetProperty("@type").GetString() == "Organization");
        var site = docs.Single(d => d.GetProperty("@type").GetString() == "WebSite");
        Assert.Equal("Flow OS", org.GetProperty("alternateName").GetString());
        Assert.Equal("Flow OS", site.GetProperty("alternateName").GetString());
        Assert.EndsWith("/apple-touch-icon.png", org.GetProperty("logo").GetString());
        Assert.False(site.TryGetProperty("potentialAction", out _));
    }

    // #9977 — a practitioner's content page is an Article by that practitioner, with the way back up.
    [Fact]
    public async Task ThePractitionersContentPage_IsAnArticle_WithABreadcrumbBackToTheirPage()
    {
        var docs = await AllJsonLdAsync("/p/real-practitioner/pages/about-me");

        var article = docs.Single(d => d.GetProperty("@type").GetString() == "Article");
        Assert.Equal("Person", article.GetProperty("author").GetProperty("@type").GetString());
        Assert.Equal("Real Practitioner", article.GetProperty("author").GetProperty("name").GetString());
        Assert.EndsWith("/p/real-practitioner/pages/about-me", article.GetProperty("url").GetString());
        var crumbs = docs.Single(d => d.GetProperty("@type").GetString() == "BreadcrumbList").GetProperty("itemListElement").EnumerateArray().ToList();
        Assert.Equal(3, crumbs.Count);
        Assert.EndsWith("/p/real-practitioner", crumbs[1].GetProperty("item").GetString());
    }

    // #9977 — a help article has a breadcrumb (home, the help index, itself) and no HowTo/FAQPage (owner 10.11).
    [Fact]
    public async Task AHelpArticle_HasABreadcrumb_AndNoHowTo()
    {
        var docs = await AllJsonLdAsync("/help/book-a-class");

        var crumbs = docs.Single(d => d.GetProperty("@type").GetString() == "BreadcrumbList").GetProperty("itemListElement").EnumerateArray().ToList();
        Assert.Equal(3, crumbs.Count);
        Assert.EndsWith("/help", crumbs[1].GetProperty("item").GetString());
        Assert.EndsWith("/help/book-a-class", crumbs[2].GetProperty("item").GetString());
        Assert.DoesNotContain(docs, d => d.GetProperty("@type").GetString() is "HowTo" or "FAQPage");
    }

    private async Task<System.Text.Json.JsonElement> BusinessJsonLdAsync(string path)
    {
        var response = await _client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();

        var scripts = System.Text.RegularExpressions.Regex.Matches(html, "<script type=\"application/ld(?:\\+|&#x2B;)json\"[^>]*>(.*?)</script>", System.Text.RegularExpressions.RegexOptions.Singleline)
            .Select(m => System.Text.Json.JsonElement.Parse(m.Groups[1].Value))
            .ToList();

        return scripts.Single(doc => doc.GetProperty("@type").GetString() is "LocalBusiness" or "SportsActivityLocation");
    }

    // #9975, DEC-139 — through the whole HTTP pipeline, not a repository call: a person the operator hid from the CATALOGUE is out of /sitemap.xml and out of the directory, while their direct /p link keeps
    // answering 200 (item 4). Every «out» carries its «in» control in the SAME test and the same app: the sitemap and the directory list the person before the hide, and another practitioner stays listed after it.
    // The sitemap is output-cached per Host, so each read uses a Host of its own. The hide is cleared in a finally, because the world is shared by the class.
    [Fact]
    public async Task ACatalogueHiddenPerson_IsOutOfTheSitemapAndTheDirectory_ButTheirDirectLinkStillAnswers()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var profiles = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Practitioner.Application.Queries.IPractitionerProfileRepository>();
        var projection = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Practitioner.Application.Hiding.IHiddenActorProjection>();
        var person = (await profiles.FindBySlugAsync(PractitionerSlug.From("real-practitioner"), CancellationToken.None))!.ActorId;

        async Task<string> GetAsync(string path, string host)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Host = host;
            using var response = await _client.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return await response.Content.ReadAsStringAsync();
        }

        await projection.MarkSeededAsync(CancellationToken.None);
        await projection.ApplyAsync(person, FlowOS.BuildingBlocks.Application.Platform.HidingLevels.None, NextHidingVersion(), CancellationToken.None);

        var sitemapBefore = await GetAsync("/sitemap.xml", "before-hide.test");
        var directoryBefore = await GetAsync("/practitioners", "before-hide.test");
        Assert.Contains("/p/real-practitioner", sitemapBefore);
        Assert.Contains("Real Practitioner", directoryBefore);

        try
        {
            await projection.ApplyAsync(person, FlowOS.BuildingBlocks.Application.Platform.HidingLevels.Catalogue, NextHidingVersion(), CancellationToken.None);

            var sitemapAfter = await GetAsync("/sitemap.xml", "after-hide.test");
            var directoryAfter = await GetAsync("/practitioners", "after-hide.test");
            var direct = await GetAsync("/p/real-practitioner", "after-hide.test");

            Assert.DoesNotContain("/p/real-practitioner", sitemapAfter);
            Assert.DoesNotContain("Real Practitioner", directoryAfter);
            Assert.Contains("Real Practitioner", direct);
            // The control inside the hidden state: the sitemap is still a real sitemap with other entries, not an empty answer.
            Assert.Contains("<url>", sitemapAfter);
        }
        finally
        {
            await projection.ApplyAsync(person, FlowOS.BuildingBlocks.Application.Platform.HidingLevels.None, NextHidingVersion(), CancellationToken.None);
        }

        Assert.Contains("/p/real-practitioner", await GetAsync("/sitemap.xml", "cleared.test"));
    }

    // #9980 — the application does not rate-limit public HTML. A crawler reads a sitemap's worth of pages in one go (32 URLs today, more with the catalogue), and the only application limiter, «anonymous» (60 / minute / address),
    // is attached to the /public API groups and /studios, never to a page. 150 requests in a row, with a search-crawler User-Agent, over three kinds of public page, all answer 200.
    // Limit of this test, stated: it shows pages answer 200 under a burst, not that a limiter is live in this world (the named policies are proven to limit by AccountDoorRateLimitTests, and NoGlobalRateLimiterGuardTests pins that none is global).
    [Fact]
    public async Task APublicPageBurstThatIsCrawlerShaped_IsNeverRateLimitedByTheApplication()
    {
        string[] pages = ["/p/real-practitioner", "/practitioners", "/"];
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 150; i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, pages[i % pages.Length]);
            request.Headers.UserAgent.ParseAdd("Mozilla/5.0 (compatible; Googlebot/2.1; +http://www.google.com/bot.html)");
            request.Headers.Add("CF-Connecting-IP", "203.0.113.77");
            using var response = await _client.SendAsync(request);
            statuses.Add(response.StatusCode);
        }

        Assert.DoesNotContain(HttpStatusCode.TooManyRequests, statuses);
        Assert.All(statuses, status => Assert.Equal(HttpStatusCode.OK, status));
    }

    // The projection ignores a version at or below the one it holds, and the world (and so the person) is shared by the class: every test that moves the hide takes its version from here, whatever order the tests run in.
    private static long _hidingVersion = 1000;

    private static long NextHidingVersion() => Interlocked.Increment(ref _hidingVersion);

    // #10012, DEC-139 item 4 — a person hidden EVERYWHERE (a locked account) has no direct link: /p/{slug} and its content page answer 404 through the whole pipeline, while the same person at Catalogue and at None
    // answers 200 on the same app. Every 404 is read beside its 200 control, and the state is put back in a finally because the world is shared by the class.
    [Fact]
    public async Task APersonHiddenEverywhere_HasNoDirectLink_WhileCatalogueAndNoneStillAnswer()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var profiles = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Practitioner.Application.Queries.IPractitionerProfileRepository>();
        var projection = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Practitioner.Application.Hiding.IHiddenActorProjection>();
        var person = (await profiles.FindBySlugAsync(PractitionerSlug.From("real-practitioner"), CancellationToken.None))!.ActorId;

        async Task<(HttpStatusCode Profile, HttpStatusCode Page)> StatusAsync()
        {
            using var profileResponse = await _client.GetAsync("/p/real-practitioner");
            using var pageResponse = await _client.GetAsync("/p/real-practitioner/pages/about-me");
            return (profileResponse.StatusCode, pageResponse.StatusCode);
        }

        await projection.MarkSeededAsync(CancellationToken.None);
        await projection.ApplyAsync(person, FlowOS.BuildingBlocks.Application.Platform.HidingLevels.None, NextHidingVersion(), CancellationToken.None);
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), await StatusAsync());

        try
        {
            await projection.ApplyAsync(person, FlowOS.BuildingBlocks.Application.Platform.HidingLevels.Catalogue, NextHidingVersion(), CancellationToken.None);
            Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), await StatusAsync());

            await projection.ApplyAsync(person, FlowOS.BuildingBlocks.Application.Platform.HidingLevels.Everywhere, NextHidingVersion(), CancellationToken.None);
            Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), await StatusAsync());
        }
        finally
        {
            await projection.ApplyAsync(person, FlowOS.BuildingBlocks.Application.Platform.HidingLevels.None, NextHidingVersion(), CancellationToken.None);
        }

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), await StatusAsync());
    }
}

public sealed class PublicSurfaceWebFactory : WebApplicationFactory<Program>
{
    private readonly string _connectionString;

    private readonly string _keyRoot =
        Path.Combine(Path.GetTempPath(), "flowos-public404-tests", Guid.NewGuid().ToString("N"));

    private readonly string _environmentName;

    internal PublicSurfaceWebFactory(string connectionString, string environmentName = "Test")
    {
        _connectionString = connectionString;
        _environmentName = environmentName;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_environmentName);
        builder.UseSetting("Testing:SeedOnlyExistingTables", "true");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(ConnectionStrings()));

        builder.ConfigureTestServices(services =>
        {
            services.RemoveBackgroundWork();
            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(_keyRoot, "dp-keys")))
                .SetApplicationName("FlowOS");

            // Config alone does not repoint the contexts — see SitemapEndpointTests's identical comment;
            // every container-backed Web test in this project re-registers for the same reason.
            Repoint<PlatformDbContext>(services);
            Repoint<PractitionerDbContext>(services);
            Repoint<SchedulingDbContext>(services);
            Repoint<ContentHubDbContext>(services);
            Repoint<ContentHubPlatformDbContext>(services);
            // #3740 — the front door's Абонементи region reads MembershipsDbContext through the same
            // request path this factory drives; without this it throws "ConnectionString property has
            // not been initialized" exactly like the five above would without their own Repoint call.
            Repoint<MembershipsDbContext>(services);
            // #4903 — same reason: the trial-offer mark reads PaymentsDbContext from the same request
            // path (front door + class list).
            Repoint<PaymentsDbContext>(services);
            // #5456 — same reason: StudioClassesPage now reads the public feed subscribe URL via
            // IntegrationsDbContext (GetTenantFeedTokenForActorHandler) from the same request path.
            Repoint<IntegrationsDbContext>(services);
            // #6793 — same reason: the front door reads the hall's renting teachers via LeasingDbContext.
            Repoint<LeasingDbContext>(services);
            // #7572 — same reason: the profile head reads the followers count via RelationshipsDbContext.
            Repoint<RelationshipsDbContext>(services);
            // #10243 — same reason: /p/{slug} reads the teacher's confirmed Instagram via MessengerDbContext.
            Repoint<MessengerDbContext>(services);
            // #10318 — same reason: the profile head reads the teacher's held-class count via AttendanceDbContext (GetConductedClassCountQueryHandler).
            Repoint<AttendanceDbContext>(services);
            // #12528 layer 9 — same reason: /p/{slug} and /s/{slug} list the owner's published learning plans via LearningPathsDbContext.
            Repoint<LearningPathsDbContext>(services);
        });
    }

    private void Repoint<TContext>(IServiceCollection services) where TContext : DbContext
    {
        services.RemoveAll<DbContextOptions<TContext>>();
        services.AddDbContext<TContext>(options => options.UseNpgsql(_connectionString));
    }

    private Dictionary<string, string?> ConnectionStrings() => new()
    {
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
