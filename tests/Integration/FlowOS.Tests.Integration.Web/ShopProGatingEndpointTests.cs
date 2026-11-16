using System.Net;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Shop.Infrastructure.Persistence;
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
/// #3181 — Shop is a Pro capability, gated FIRST by <c>ProEntitlementEndpointFilter</c> on every product and
/// order endpoint group. A non-Pro studio must be refused at the DOOR (403 platform.pro_required) before any
/// handler runs; a Pro studio passes through exactly as before. This proves the FILTER is wired onto both
/// groups and maps the entitlement answer to the right status — the entitlement→subscription decision itself
/// is unit-tested in the Platform.Application suite (#3179), so this substitutes a toggleable fake for it.
///
/// <para>The refusal is red-proofed here: the same request that returns 200 for a Pro subject returns 403 for
/// a non-Pro one, differing only in the entitlement answer — not a test that can pass while the gate is open.</para>
/// </summary>
public sealed class ShopProGatingEndpointTests(ShopGatingWebFactory factory) : IClassFixture<ShopGatingWebFactory>
{
    private readonly ShopGatingWebFactory _factory = Fresh(factory);

    // The gate knobs are singletons in the host, and the host is now one per class (#5256) — so a test
    // that sets only IsPro would otherwise inherit whatever the previous [Fact] left in CanGrant. Back
    // to the declared defaults before each test, which is what a fresh host used to give for free.
    private static ShopGatingWebFactory Fresh(ShopGatingWebFactory factory)
    {
        factory.Entitlement.IsPro = MutableProEntitlementQuery.Default;
        factory.TrialGrant.CanGrant = MutableProTrialGrantService.Default;
        return factory;
    }


    private static readonly Guid Tenant = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    public static TheoryData<string, string> GatedRoutes => new()
    {
        { "GET", "/products" },
        { "POST", "/products" },
        { "GET", "/orders" },
        { "POST", "/orders" },
    };

    [Theory]
    [MemberData(nameof(GatedRoutes))]
    public async Task NonProStudio_IsRefusedAtEveryShopDoor(string method, string path)
    {
        _factory.Entitlement.IsPro = false;
        using var client = Client();

        var response = await client.SendAsync(Request(new HttpMethod(method), path));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("platform.pro_required", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    // DEC-279 D27-A2 (#7482) — a single tenant_id claim is not enough: an account with the claim and NO role is refused at the orders door, Pro studio or not.
    [Theory]
    [InlineData("GET", "/orders")]
    [InlineData("POST", "/orders")]
    public async Task AnAccountWithTheTenantClaimAndNoRole_IsRefusedAtTheOrdersDoor(string method, string path)
    {
        _factory.Entitlement.IsPro = true;
        using var client = Client();
        var request = Request(new HttpMethod(method), path);
        request.Headers.Remove(MediaTestAuthHandler.RoleHeader);

        var response = await client.SendAsync(request);

        Assert.True(response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Redirect or HttpStatusCode.Found, $"was {response.StatusCode}");
    }

    // #4901 — the first act at a Shop door is one of the trial's triggers: a non-Pro studio that has never
    // had a subscription gets one on this very request and passes, rather than being refused outright.
    [Fact]
    public async Task NonProStudio_WithNoPriorSubscription_GrantsATrialAndPassesTheDoor()
    {
        _factory.Entitlement.IsPro = false;
        _factory.TrialGrant.CanGrant = true;
        using var client = Client();

        var response = await client.SendAsync(Request(HttpMethod.Get, "/products?page=1&pageSize=20"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ProStudio_PassesTheSameDoorThatRefusesANonProOne()
    {
        _factory.Entitlement.IsPro = true;
        using var client = Client();

        // page/pageSize are required query params on this endpoint (no defaults), so a real caller always
        // supplies them; the gate is what this asserts, not the paging contract.
        var response = await client.SendAsync(Request(HttpMethod.Get, "/products?page=1&pageSize=20"));

        // The control: same route, same auth, only the entitlement answer differs — and now it is let through
        // to the (empty) catalogue read, not a 403.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task WithoutATenantClaim_TheGateSaysTenantContextRequired_NotProRequired()
    {
        _factory.Entitlement.IsPro = true;
        using var client = Client();

        var request = new HttpRequestMessage(HttpMethod.Get, "/products");
        request.Headers.Add(MediaTestAuthHandler.AuthHeader, "1"); // authenticated, but no tenant header

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("tenant.context_required", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    // The feed cell + nav door (DoD): «Замовлення» reaches its data through a loader delegate bound by
    // DefaultActiveFeedStore, NOT through the HTTP endpoint above — so if the store's `&& isProSubject`
    // guard were ever dropped, a non-Pro studio would see the «Замовлення» cell (and thus its nav tab)
    // and its data, with the endpoint filter none the wiser. These two tests resolve the REAL store and
    // assert the cell's presence tracks entitlement. GetGroupsAsync only BINDS loaders, so no DB is queried.
    //
    // #6956 — «Товари» is NO LONGER a feed cell at all: the shop catalogue moved to the `shop` settings
    // category (page-canon §6 rule C), so no entitlement makes it appear in the ring. The Pro-gate that
    // used to live here for «Товари» moved to the settings tree's visibility; the `/products` endpoint
    // above stays Pro-gated (the real security). «Замовлення» stays the one Pro-gated shop feed cell.
    [Fact]
    public async Task NonProStudio_HasNeitherShopCellInTheRing_SoNoShopNavTab()
    {
        _factory.Entitlement.IsPro = false;
        using var scope = _factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IActiveFeedStore>();

        var groups = await store.GetGroupsAsync(
            new PlatformActorId(Guid.NewGuid()), new TenantId(Tenant), [FlowOSRoles.Host]);

        Assert.DoesNotContain(groups, g => g.Id == FeedGroupPolicy.ProductsId);
        Assert.DoesNotContain(groups, g => g.Id == FeedGroupPolicy.OrdersId);
    }

    [Fact]
    public async Task ProStudio_HasTheOrdersCell_ButNotTheRetiredProductsCell()
    {
        _factory.Entitlement.IsPro = true;
        using var scope = _factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IActiveFeedStore>();

        var groups = await store.GetGroupsAsync(
            new PlatformActorId(Guid.NewGuid()), new TenantId(Tenant), [FlowOSRoles.Host]);

        // «Товари» retired as a feed cell (#6956) — absent even for a Pro studio; «Замовлення» stays.
        Assert.DoesNotContain(groups, g => g.Id == FeedGroupPolicy.ProductsId);
        Assert.Contains(groups, g => g.Id == FeedGroupPolicy.OrdersId);
    }

    private HttpClient Client() =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static HttpRequestMessage Request(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, path);
        if (method == HttpMethod.Post)
            request.Content = JsonContent.Create(new { });
        request.Headers.Add(MediaTestAuthHandler.AuthHeader, "1");
        request.Headers.Add(MediaTestAuthHandler.TenantHeader, Tenant.ToString());
        request.Headers.Add(MediaTestAuthHandler.RoleHeader, FlowOSRoles.Host);
        return request;
    }
}

public sealed class MutableProEntitlementQuery : IProEntitlementQuery
{
    public const bool Default = true;

    public bool IsPro { get; set; } = Default;
    public int TenantReads { get; private set; }
    public Task<bool> IsProAsync(TenantId tenant, CancellationToken cancellationToken)
    {
        TenantReads++;
        return Task.FromResult(IsPro);
    }
    public Task<bool> IsProAsync(PlatformActorId actor, CancellationToken cancellationToken) => Task.FromResult(IsPro);
    public Task<bool> IsAtLeastAsync(TenantId tenant, ProTier minimumTier, CancellationToken cancellationToken) => Task.FromResult(false);
    public Task<bool> IsAtLeastAsync(PlatformActorId actor, ProTier minimumTier, CancellationToken cancellationToken) => Task.FromResult(false);
}

// #4901 — the endpoint filter consults this before refusing a non-Pro subject. A toggleable fake, mirroring
// MutableProEntitlementQuery, so a gating test can exercise both "no trial available" (the existing
// refusal) and "first act grants a trial" (the gate now passes) without a real Platform DB.
public sealed class MutableProTrialGrantService : IProTrialGrantService
{
    public const bool Default = false;

    public bool CanGrant { get; set; } = Default;
    public Task<bool> EnsureTrialAsync(TenantId tenant, CancellationToken cancellationToken) => Task.FromResult(CanGrant);
    public Task<bool> EnsureTrialAsync(PlatformActorId actor, CancellationToken cancellationToken) => Task.FromResult(CanGrant);
}

public sealed class ShopGatingWebFactory : WebApplicationFactory<Program>
{
    private readonly string _keyRoot =
        Path.Combine(Path.GetTempPath(), "flowos-shop-pro-gating-tests", Guid.NewGuid().ToString("N"));

    private readonly string _shopDbName = "shop-pro-" + Guid.NewGuid().ToString("N");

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
                .Where(d => d.ServiceType == typeof(DbContextOptions<ShopDbContext>) || d.ServiceType == typeof(ShopDbContext))
                .ToList();
            foreach (var descriptor in descriptors)
                services.Remove(descriptor);

            var inMemoryProvider = new ServiceCollection()
                .AddEntityFrameworkInMemoryDatabase()
                .BuildServiceProvider();
            services.AddDbContext<ShopDbContext>(options => options
                .UseInMemoryDatabase(_shopDbName)
                .UseInternalServiceProvider(inMemoryProvider));

            // The gate under test — a toggleable fake stands in for the real subscription read (#3179), so a
            // single host exercises both the refused and the admitted paths without a Platform DB.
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

            // TenantSuspensionMiddleware queries ITenantStatusQuery for authenticated requests.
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
