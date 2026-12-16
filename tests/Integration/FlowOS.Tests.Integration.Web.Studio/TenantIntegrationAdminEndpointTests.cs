using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #3026 — the /admin/integrations endpoints had NO tests at all. Nothing anywhere referenced the string
/// "admin/integrations" outside the endpoint file itself, so routing, authorization and the revoke path
/// were entirely unasserted.
///
/// <para>
/// That cost something concrete before it was fixed: a peer filed a P2/S2 security bug (#3025, closed as
/// invalid) claiming revoke did not actually revoke — because nothing in the repository said otherwise,
/// and an audit report was easier to believe than the handler body. Revoke DOES work. A test answers that
/// in seconds, and — the point of this file — stops a future refactor from silently dropping the
/// <c>account.Revoke(now)</c> call while the endpoint keeps redirecting as if it had succeeded.
/// </para>
/// <para>
/// The revoke test therefore asserts the PERSISTED STATE, not the HTTP status. A 302 is exactly what the
/// broken version would also return; the credentials being gone is the only thing that distinguishes
/// them.
/// </para>
/// </summary>
public sealed class TenantIntegrationAdminEndpointTests(IntegrationsAdminWebFactory factory) : IClassFixture<IntegrationsAdminWebFactory>
{
    private static readonly TenantId Tenant = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly Guid HostUserId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private readonly IntegrationsAdminWebFactory _factory = Fresh(factory);

    // Both stores this host swaps to in-memory, not just Platform: the connection row lives in
    // Integrations, and a class-shared host (#5256) would otherwise hand the next [Fact] the row a
    // revoke test already revoked — which reads as "the seed did not connect it".
    private static IntegrationsAdminWebFactory Fresh(IntegrationsAdminWebFactory factory)
        => factory.ResetPlatformStore().ResetStore<IntegrationsAdminWebFactory, IntegrationsDbContext>();


    [Fact]
    public async Task Revoke_ClearsTheCredentials_AndStampsRevokedAt()
    {
        await SeedConnectedIntegrationAsync();

        var response = await PostRevokeAsync("Google", "CalendarSync", asHost: true);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        // The assertion that matters. A revoke that flipped a flag and left the tokens alive would return
        // this same 302 — which is precisely the shape #3025 believed it had found.
        var account = await ReadAccountAsync();
        Assert.NotNull(account);
        Assert.False(account!.IsConnected);
        Assert.Equal(string.Empty, account.AccessTokenRef);
        Assert.Null(account.RefreshTokenRef);
        Assert.NotNull(account.RevokedAt);
    }

    [Fact]
    public async Task Revoke_ByANonHost_IsRefused_AndLeavesTheCredentialsIntact()
    {
        await SeedConnectedIntegrationAsync();

        var response = await PostRevokeAsync("Google", "CalendarSync", asHost: false);

        Assert.True(
            response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized or HttpStatusCode.Redirect,
            $"a non-Host must not be allowed through; got {(int)response.StatusCode}");

        // Refusing with the right status but revoking anyway would be the worst of both.
        var account = await ReadAccountAsync();
        Assert.NotNull(account);
        Assert.True(account!.IsConnected);
        Assert.Null(account.RevokedAt);
    }

    [Fact]
    public async Task Revoke_WithoutATenantClaim_SaysTenantContextRequired()
    {
        await SeedConnectedIntegrationAsync();

        var response = await PostRevokeAsync("Google", "CalendarSync", asHost: true, withTenant: false);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("tenant.context_required", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    // An unparseable route segment must be a 400 naming the problem, not a 500. The difference is whether
    // an operator sees "you asked for a provider that does not exist" or "the server broke".
    [Theory]
    [InlineData("NotAProvider", "CalendarSync")]
    [InlineData("Google", "NotACapability")]
    public async Task Revoke_WithAnUnknownRouteSegment_SaysRouteInvalid_NotFiveHundred(string provider, string capability)
    {
        await SeedConnectedIntegrationAsync();

        var response = await PostRevokeAsync(provider, capability, asHost: true);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("integration.route_invalid", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Status_WithoutATenantClaim_SaysTenantContextRequired()
    {
        using var client = Client();
        AuthenticateAs(client, asHost: true, withTenant: false);

        var response = await client.GetAsync("/admin/integrations/status");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("tenant.context_required", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    private HttpClient Client() =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static void AuthenticateAs(HttpClient client, bool asHost, bool withTenant = true)
    {
        client.DefaultRequestHeaders.Add(IntegrationsAdminAuthHandler.UserIdHeader, HostUserId.ToString());
        client.DefaultRequestHeaders.Add(IntegrationsAdminAuthHandler.RoleHeader, asHost ? FlowOSRoles.Host : FlowOSRoles.Student);
        if (withTenant)
            client.DefaultRequestHeaders.Add(IntegrationsAdminAuthHandler.TenantHeader, Tenant.Value.ToString());
    }

    private async Task<HttpResponseMessage> PostRevokeAsync(
        string provider, string capability, bool asHost, bool withTenant = true)
    {
        using var client = Client();
        AuthenticateAs(client, asHost, withTenant);

        return await client.PostAsync($"/admin/integrations/{provider}/{capability}/revoke", content: null);
    }

    private async Task SeedConnectedIntegrationAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IntegrationsDbContext>();

        var now = DateTimeOffset.UtcNow;
        db.Add(TenantIntegration.Create(
            Tenant, ExternalProvider.Google, ExternalCapability.CalendarSync, HostUserId, now));
        db.Add(ExternalAccount.Connect(
            Tenant, ExternalProvider.Google, ExternalCapability.CalendarSync,
            externalAccountReference: "acct-3026",
            accessTokenRef: "access-token-ref",
            refreshTokenRef: "refresh-token-ref",
            accessTokenExpiresAt: now.AddHours(1),
            connectedByUserId: HostUserId,
            now: now));

        await db.SaveChangesAsync();
    }

    private async Task<ExternalAccount?> ReadAccountAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IntegrationsDbContext>();
        return await db.Set<ExternalAccount>().AsNoTracking()
            .FirstOrDefaultAsync(a => a.TenantId == Tenant);
    }
}

// Not sealed: MessengerPageConnectDoorTests derives from it to add Meta:AppId, so that the configured and
// unconfigured cases differ in that value and in nothing else.
public class IntegrationsAdminWebFactory : WebApplicationFactory<Program>
{
    private readonly string _keyRoot =
        Path.Combine(Path.GetTempPath(), "flowos-integrations-admin-tests", Guid.NewGuid().ToString("N"));

    private readonly string _dbName = "integrations-" + Guid.NewGuid().ToString("N");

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

        // Pinned, not merely absent (#3970). WebApplicationFactory inherits the host's environment, so on a
        // machine that exports Meta__AppId — a dev box mirroring staging, a build node carrying staging env
        // — MessengerPageConnectDoorTests' unconfigured cases would fail against correct code. The
        // configured control overrides these, so the two differ in this key and nothing else.
        ["Meta:AppId"] = string.Empty,
        ["Meta:AppSecret"] = string.Empty,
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

            // BOTH contexts: the request pipeline resolves Platform (identity/tenant) even when the route
            // itself only touches Integrations, and a real Npgsql registration there fails with
            // "ConnectionString property has not been initialized" long before the endpoint is reached.
            RemoveDbContext<IntegrationsDbContext>(services);
            RemoveDbContext<PlatformDbContext>(services);

            var inMemoryProvider = new ServiceCollection()
                .AddEntityFrameworkInMemoryDatabase()
                .BuildServiceProvider();
            services.AddDbContext<IntegrationsDbContext>(options => options
                .UseInMemoryDatabase(_dbName)
                .UseInternalServiceProvider(inMemoryProvider));
            services.AddDbContext<PlatformDbContext>(options => options
                .UseInMemoryDatabase("platform-" + _dbName)
                .UseInternalServiceProvider(inMemoryProvider));

            services.AddAuthentication(IntegrationsAdminAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, IntegrationsAdminAuthHandler>(
                    IntegrationsAdminAuthHandler.SchemeName, _ => { });
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultAuthenticateScheme = IntegrationsAdminAuthHandler.SchemeName;
                options.DefaultChallengeScheme = IntegrationsAdminAuthHandler.SchemeName;
                options.DefaultScheme = IntegrationsAdminAuthHandler.SchemeName;
            });
        });
    }


    private static void RemoveDbContext<TContext>(IServiceCollection services)
    {
        var descriptors = services
            .Where(d => d.ServiceType == typeof(TContext)
                        || (d.ServiceType.IsGenericType
                            && d.ServiceType.GetGenericArguments() is [var arg]
                            && arg == typeof(TContext)))
            .ToList();

        foreach (var descriptor in descriptors)
            services.Remove(descriptor);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_keyRoot))
            Directory.Delete(_keyRoot, recursive: true);
    }
}

// Role and tenant come from headers so a single factory can exercise Host / non-Host and
// with-tenant / without-tenant without rebuilding the host per case.
internal sealed class IntegrationsAdminAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "IntegrationsAdminTestUser";
    public const string UserIdHeader = "X-Test-User-Id";
    public const string RoleHeader = "X-Test-Role";
    public const string TenantHeader = "X-Test-Tenant-Id";
    public const string ActorHeader = "X-Test-Actor-Id";

    public IntegrationsAdminAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(UserIdHeader, out var userId))
            return Task.FromResult(AuthenticateResult.NoResult());

        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId.ToString()) };

        if (Request.Headers.TryGetValue(RoleHeader, out var role))
            claims.Add(new Claim(ClaimTypes.Role, role.ToString()));

        if (Request.Headers.TryGetValue(TenantHeader, out var tenant))
            claims.Add(new Claim("tenant_id", tenant.ToString()));

        // #10243 — the person-level doors (/connect/instagram) read the platform actor, not a tenant.
        if (Request.Headers.TryGetValue(ActorHeader, out var actor))
            claims.Add(new Claim(FlowOS.Web.Components.FlowClaimTypes.PlatformActorId, actor.ToString()));

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
    }
}
