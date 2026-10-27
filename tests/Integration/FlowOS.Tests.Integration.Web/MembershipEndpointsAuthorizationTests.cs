// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Authentication;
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
/// #8678 (AUD-MEMB-007) — /memberships is authorized by the StudioStaff policy, not by the mere presence of a
/// tenant_id claim. Hardening, not an exploit: no production path gives a non-Host principal that claim today,
/// but the group named no role, so the only thing between a tenant-bound principal and the studio's memberships
/// was how the claim happens to be issued.
/// </summary>
/// <remarks>
/// The Telegram case carries the claims <c>TelegramJwtService.IssueMiniAppToken</c> mints (sub, tenant_id,
/// telegram_user_id, platform_actor_id) and no role, through the test scheme. A real bearer token cannot be
/// presented to this host: the Mini App JWT is an additional scheme that only an endpoint naming it accepts, so
/// a request carrying one is unauthenticated here regardless of this policy — a green that would not move with
/// the policy. The claims-only principal is the case the policy decides.
/// </remarks>
public sealed class MembershipEndpointsAuthorizationTests(MembershipsAuthWebFactory factory)
    : IClassFixture<MembershipsAuthWebFactory>
{
    private static readonly Guid UserId = Guid.Parse("86780000-0000-4000-8000-000000000001");
    private static readonly Guid TenantId = Guid.Parse("86780000-0000-4000-8000-0000000000aa");
    private static readonly Guid ClientId = Guid.Parse("86780000-0000-4000-8000-0000000000bb");

    private readonly MembershipsAuthWebFactory _factory = factory.ResetPlatformStore()
        .ResetStore<MembershipsAuthWebFactory, MembershipsDbContext>();

    [Fact]
    public async Task List_AsHostWithATenant_IsAdmitted()
    {
        using var client = Client(role: FlowOSRoles.Host, tenant: true);

        var response = await client.GetAsync($"/memberships?clientId={ClientId}&page=1&pageSize=10");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task List_AsATenantBoundTeacher_IsRefused()
    {
        using var client = Client(role: FlowOSRoles.Teacher, tenant: true);

        var response = await client.GetAsync($"/memberships?clientId={ClientId}&page=1&pageSize=10");

        AssertRefused(response);
    }

    [Fact]
    public async Task List_AsATelegramMiniAppPrincipal_IsRefused()
    {
        using var client = Client(role: null, tenant: true, telegram: true);

        var response = await client.GetAsync($"/memberships?clientId={ClientId}&page=1&pageSize=10");

        AssertRefused(response);
    }

    [Fact]
    public async Task Create_AsATenantBoundTeacher_IsRefused()
    {
        using var client = Client(role: FlowOSRoles.Teacher, tenant: true);

        var response = await client.PostAsJsonAsync("/memberships", NewMembership());

        AssertRefused(response);
    }

    [Fact]
    public async Task Create_AsATelegramMiniAppPrincipal_IsRefused()
    {
        using var client = Client(role: null, tenant: true, telegram: true);

        var response = await client.PostAsJsonAsync("/memberships", NewMembership());

        AssertRefused(response);
    }

    [Fact]
    public async Task Suspend_AsATenantBoundTeacher_IsRefused()
    {
        using var client = Client(role: FlowOSRoles.Teacher, tenant: true);

        var response = await client.PostAsJsonAsync($"/memberships/{Guid.NewGuid()}/suspend", new { reasonCode = "x" });

        AssertRefused(response);
    }

    [Fact]
    public async Task Suspend_AsATelegramMiniAppPrincipal_IsRefused()
    {
        using var client = Client(role: null, tenant: true, telegram: true);

        var response = await client.PostAsJsonAsync($"/memberships/{Guid.NewGuid()}/suspend", new { reasonCode = "x" });

        AssertRefused(response);
    }

    // No redirect following: an unauthorised request is answered by a redirect to sign-in, which a following
    // client would turn into the login page's 200 — a refusal reading as a success. And 400 is NOT a refusal:
    // it is the endpoint body's own tenant.context_required, i.e. the request got past authorization.
    private static void AssertRefused(HttpResponseMessage response) =>
        Assert.True(
            response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized or HttpStatusCode.Redirect,
            $"a principal without the StudioStaff role must be refused before the endpoint runs; got {(int)response.StatusCode}");

    private static object NewMembership() => new
    {
        clientId = ClientId,
        planName = "10 classes",
        visits = 10,
        validFrom = new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero),
        validUntil = new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero),
    };

    private HttpClient Client(string? role, bool tenant, bool telegram = false)
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add(MembershipsAuthHandler.UserIdHeader, UserId.ToString());
        if (role is not null)
            client.DefaultRequestHeaders.Add(MembershipsAuthHandler.RoleHeader, role);
        if (tenant)
            client.DefaultRequestHeaders.Add(MembershipsAuthHandler.TenantHeader, TenantId.ToString());
        if (telegram)
            client.DefaultRequestHeaders.Add(MembershipsAuthHandler.TelegramHeader, "1");
        return client;
    }
}

public sealed class MembershipsAuthWebFactory : IntegrationsAdminWebFactory
{
    private readonly string _membershipsDb = "memberships-" + Guid.NewGuid().ToString("N");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            var inMemoryProvider = new ServiceCollection()
                .AddEntityFrameworkInMemoryDatabase()
                .BuildServiceProvider();
            foreach (var d in services.Where(d => d.ServiceType == typeof(MembershipsDbContext)
                         || d.ServiceType == typeof(DbContextOptions<MembershipsDbContext>)
                         || d.ServiceType == typeof(DbContextOptions)).ToList())
                services.Remove(d);
            services.AddDbContext<MembershipsDbContext>(o => o
                .UseInMemoryDatabase(_membershipsDb)
                .UseInternalServiceProvider(inMemoryProvider));

            services.AddAuthentication(MembershipsAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, MembershipsAuthHandler>(MembershipsAuthHandler.SchemeName, _ => { });
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultAuthenticateScheme = MembershipsAuthHandler.SchemeName;
                options.DefaultChallengeScheme = MembershipsAuthHandler.SchemeName;
                options.DefaultScheme = MembershipsAuthHandler.SchemeName;
            });
        });
    }
}

// The claims a Telegram Mini App token carries (TelegramJwtService.IssueMiniAppToken): the tenant and the
// Telegram user, never a role. Role, tenant and Telegram-ness come from headers so one host serves every case.
internal sealed class MembershipsAuthHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "MembershipsTestUser";
    public const string UserIdHeader = "X-Test-User-Id";
    public const string RoleHeader = "X-Test-Role";
    public const string TenantHeader = "X-Test-Tenant-Id";
    public const string TelegramHeader = "X-Test-Telegram";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(UserIdHeader, out var userId))
            return Task.FromResult(AuthenticateResult.NoResult());

        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId.ToString()) };
        if (Request.Headers.TryGetValue(RoleHeader, out var role))
            claims.Add(new Claim(ClaimTypes.Role, role.ToString()));
        if (Request.Headers.TryGetValue(TenantHeader, out var tenant))
            claims.Add(new Claim("tenant_id", tenant.ToString()));
        if (Request.Headers.ContainsKey(TelegramHeader))
        {
            claims.Add(new Claim("telegram_user_id", "868000001"));
            claims.Add(new Claim("platform_actor_id", userId.ToString()));
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
    }
}
