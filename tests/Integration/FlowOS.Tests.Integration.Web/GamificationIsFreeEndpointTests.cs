using System.Net;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Feed;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #6960 — Gamification (achievements + points/leaderboard/rewards) is NOT a Pro capability: the owner lifted
/// the gate that #3182 put on it. A studio with no Pro subscription reaches every one of its doors exactly as
/// a Pro one does; the entitlement answer must not change the response. (Shop keeps its gate —
/// <see cref="ShopProGatingEndpointTests"/>.)
///
/// <para>Red-proofed against the old behaviour: with the filter back on the group, the non-Pro request below
/// is answered 403 platform.pro_required.</para>
/// </summary>
public sealed class GamificationIsFreeEndpointTests(GamificationGatingWebFactory factory) : IClassFixture<GamificationGatingWebFactory>
{
    private readonly GamificationGatingWebFactory _factory = Fresh(factory);

    // The gate knobs are singletons in the host, and the host is now one per class (#5256) — so a test
    // that sets only IsPro would otherwise inherit whatever the previous [Fact] left in CanGrant. Back
    // to the declared defaults before each test, which is what a fresh host used to give for free.
    private static GamificationGatingWebFactory Fresh(GamificationGatingWebFactory factory)
    {
        factory.Entitlement.IsPro = MutableProEntitlementQuery.Default;
        factory.TrialGrant.CanGrant = MutableProTrialGrantService.Default;
        return factory;
    }


    private static readonly Guid Tenant = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    // A door from EACH endpoint file — /achievements (AchievementEndpoints) and /gamification/*
    // (GamificationPointsEndpoints). The POST mutations carry an admin policy that a simple test principal
    // is challenged at, which would not exercise entitlement either way, so they are not listed.
    public static TheoryData<string, string> Routes => new()
    {
        { "GET", "/achievements?clientId=00000000-0000-0000-0000-000000000001&page=1&pageSize=20" },
        { "GET", "/gamification/points?clientId=00000000-0000-0000-0000-000000000001" },
        { "GET", "/gamification/rewards" },
    };

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task NonProStudio_IsNotRefusedAtAnyGamificationDoor(string method, string path)
    {
        _factory.Entitlement.IsPro = false;
        using var client = Client();

        var response = await client.SendAsync(Request(new HttpMethod(method), path));

        Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.DoesNotContain("platform.pro_required", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    // #7399 / DEC-247 — the leaderboard is withdrawn: nothing answers the route any more.
    [Fact]
    public async Task TheLeaderboardRoute_IsGone()
    {
        _factory.Entitlement.IsPro = true;
        using var client = Client();

        var response = await client.SendAsync(Request(HttpMethod.Get, "/gamification/leaderboard?topN=5"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ProStudio_StillPassesTheSameDoor()
    {
        _factory.Entitlement.IsPro = true;
        using var client = Client();

        // GET /gamification/rewards has no required query params and reads the (empty) reward catalogue.
        var response = await client.SendAsync(Request(HttpMethod.Get, "/gamification/rewards"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // The «Досягнення» ring cell is hidden for EVERY studio until the gamification model of #6274 lands
    // (#6945), whatever its entitlement — so lifting the Pro gate must not make it appear early.
    [Fact]
    public async Task NonProStudio_HasNoAchievementsCellInTheRing_UntilTheModelOf6274()
    {
        _factory.Entitlement.IsPro = false;
        using var scope = _factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IActiveFeedStore>();

        var groups = await store.GetGroupsAsync(
            new PlatformActorId(Guid.NewGuid()), new TenantId(Tenant), [FlowOSRoles.Host]);

        Assert.DoesNotContain(groups, g => g.Id == FeedGroupPolicy.AchievementsId);
    }

    [Fact]
    public async Task ProStudio_HasNoAchievementsCell_HiddenUntilTheGamificationModelOf6274()
    {
        _factory.Entitlement.IsPro = true;
        using var scope = _factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IActiveFeedStore>();

        var groups = await store.GetGroupsAsync(
            new PlatformActorId(Guid.NewGuid()), new TenantId(Tenant), [FlowOSRoles.Host]);

        Assert.DoesNotContain(groups, g => g.Id == FeedGroupPolicy.AchievementsId);
    }

    private HttpClient Client() =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static HttpRequestMessage Request(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, path);
        if (method == HttpMethod.Post)
            request.Content = JsonContent.Create(new { Name = "x", PointCost = 1 });
        request.Headers.Add(MediaTestAuthHandler.AuthHeader, "1");
        request.Headers.Add(MediaTestAuthHandler.TenantHeader, Tenant.ToString());
        return request;
    }
}

public sealed class GamificationGatingWebFactory : WebApplicationFactory<Program>
{
    private readonly string _keyRoot =
        Path.Combine(Path.GetTempPath(), "flowos-gami-pro-gating-tests", Guid.NewGuid().ToString("N"));

    private readonly string _dbName = "gami-pro-" + Guid.NewGuid().ToString("N");

    public MutableProEntitlementQuery Entitlement { get; } = new();
    public MutableProTrialGrantService TrialGrant { get; } = new();

    private static readonly Dictionary<string, string?> FakeConnectionStrings = new()
    {
        ["ConnectionStrings:Platform"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Attendance"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Booking"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:CRM"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:ContentHub"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Gamification"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Integrations"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:LearningPaths"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Memberships"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Notifications"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Payments"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Scheduling"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Shop"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Telegram"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(FakeConnectionStrings));

        builder.ConfigureTestServices(services =>
        {
            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(_keyRoot, "dp-keys")))
                .SetApplicationName("FlowOS");

            var descriptors = services
                .Where(d => d.ServiceType == typeof(DbContextOptions<GamificationDbContext>) || d.ServiceType == typeof(GamificationDbContext))
                .ToList();
            foreach (var descriptor in descriptors)
                services.Remove(descriptor);

            var inMemoryProvider = new ServiceCollection()
                .AddEntityFrameworkInMemoryDatabase()
                .BuildServiceProvider();
            services.AddDbContext<GamificationDbContext>(options => options
                .UseInMemoryDatabase(_dbName)
                .UseInternalServiceProvider(inMemoryProvider));

            // The gate under test — a toggleable fake stands in for the real subscription read (#3179).
            services.AddSingleton<IProEntitlementQuery>(Entitlement);
            // #4901 — the trial-grant fallback the gate consults before refusing; defaults to CanGrant=false
            // so existing refusal tests are unaffected without opting in.
            services.AddSingleton<IProTrialGrantService>(TrialGrant);

            services.AddAuthentication(MediaTestAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, MediaTestAuthHandler>(MediaTestAuthHandler.SchemeName, _ => { });
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultAuthenticateScheme = MediaTestAuthHandler.SchemeName;
                options.DefaultChallengeScheme = MediaTestAuthHandler.SchemeName;
                options.DefaultScheme = MediaTestAuthHandler.SchemeName;
            });

            // TenantSuspensionMiddleware queries ITenantStatusQuery for authenticated requests. Reuse the
            // always-active fake defined alongside the Shop gating tests (same test assembly).
            services.AddScoped<ITenantStatusQuery, ShopAlwaysActiveTenantStatusQuery>();
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_keyRoot))
            Directory.Delete(_keyRoot, recursive: true);
    }
}
