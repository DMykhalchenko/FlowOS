using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// End-to-end coverage for #1207: Studio provisioning happens on explicit Host activation
/// (POST /account/activate-host), not at registration. A signed-in Student-only user that
/// activates the Host facet is granted a tenant + Host role and lands on /admin/crm; a second
/// activation is an idempotent no-op (no duplicate tenant). PlatformDbContext runs on EF
/// in-memory and authentication is stubbed to the seeded user, so the test needs no container.
/// </summary>
public sealed class ActivateHostEndpointTests : IDisposable
{
    private const string Email = "student@flowos.local";

    private readonly ActivateHostWebFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task ActivateHost_ProvisionsStudioForStudentUser_AndIsIdempotent()
    {
        var userId = await SeedStudentUserAsync();

        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var activate = await PostActivateHostAsync(client, userId);
        Assert.Equal(HttpStatusCode.Redirect, activate.StatusCode);
        Assert.Equal("/admin/crm", activate.Headers.Location?.OriginalString);

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var user = await userManager.FindByIdAsync(userId.ToString());
            Assert.NotNull(user);
            Assert.NotNull(user!.TenantId);
            Assert.True(await userManager.IsInRoleAsync(user, FlowOSRoles.Host));

            var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            Assert.Equal(1, await db.Tenants.CountAsync());
        }

        // Second activation: the guard short-circuits — same destination, no second tenant.
        var again = await PostActivateHostAsync(client, userId);
        Assert.Equal(HttpStatusCode.Redirect, again.StatusCode);
        Assert.Equal("/admin/crm", again.Headers.Location?.OriginalString);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            Assert.Equal(1, await db.Tenants.CountAsync());
        }
    }

    private static Task<HttpResponseMessage> PostActivateHostAsync(HttpClient client, Guid userId)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/account/activate-host")
        {
            Content = new FormUrlEncodedContent([]),
        };
        request.Headers.Add(SeededUserAuthHandler.UserIdHeader, userId.ToString());
        return client.SendAsync(request);
    }

    private async Task<Guid> SeedStudentUserAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<FlowOSRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Student))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Student));

        var user = FlowOSUser.CreatePlatformUser(Email);
        user.EmailConfirmed = true;
        var created = await userManager.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));
        await userManager.AddToRoleAsync(user, FlowOSRoles.Student);

        return user.Id;
    }
}

internal sealed class ActivateHostWebFactory : WebApplicationFactory<Program>
{
    private readonly string _keyRoot =
        Path.Combine(Path.GetTempPath(), "flowos-activate-host-tests", Guid.NewGuid().ToString("N"));

    private readonly string _platformDbName = "platform-" + Guid.NewGuid().ToString("N");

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
            // See MediaServingEndpointTests: error renders need a writable DataProtection key path.
            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(_keyRoot, "dp-keys")))
                .SetApplicationName("FlowOS");

            // Run PlatformDbContext (Identity + Tenants) on EF in-memory so the provisioning flow
            // needs no Postgres container. A dedicated internal service provider keeps the
            // in-memory provider from clashing with the app's still-registered Npgsql provider
            // ("single database provider" rule) — mirrors ShopProductImageEndpointTests.
            // Also drop the OpenIddict-registered IDbContextOptionsConfiguration<PlatformDbContext>:
            // it calls options.UseOpenIddict(), whose ReplaceService is incompatible with the
            // isolated provider. The OpenIddict entities still land in the model because
            // PlatformDbContext.OnModelCreating calls builder.UseOpenIddict() directly, and this
            // test never exercises the OpenIddict stores.
            var descriptors = services
                .Where(d => d.ServiceType == typeof(PlatformDbContext)
                            || (d.ServiceType.IsGenericType
                                && d.ServiceType.GetGenericArguments() is [var arg]
                                && arg == typeof(PlatformDbContext)))
                .ToList();
            foreach (var descriptor in descriptors)
                services.Remove(descriptor);

            var inMemoryProvider = new ServiceCollection()
                .AddEntityFrameworkInMemoryDatabase()
                .BuildServiceProvider();
            services.AddDbContext<PlatformDbContext>(options => options
                .UseInMemoryDatabase(_platformDbName)
                .UseInternalServiceProvider(inMemoryProvider));

            // Authenticate as the seeded user via a request header (no login form needed). The
            // Identity application cookie scheme stays registered, so RefreshSignInAsync after
            // provisioning still works.
            services.AddAuthentication(SeededUserAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, SeededUserAuthHandler>(SeededUserAuthHandler.SchemeName, _ => { });
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultAuthenticateScheme = SeededUserAuthHandler.SchemeName;
                options.DefaultChallengeScheme = SeededUserAuthHandler.SchemeName;
                options.DefaultScheme = SeededUserAuthHandler.SchemeName;
            });
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_keyRoot))
            Directory.Delete(_keyRoot, recursive: true);
    }
}

internal sealed class SeededUserAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "SeededUser";
    public const string UserIdHeader = "X-Test-User-Id";

    public SeededUserAuthHandler(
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

        var claims = new[] { new Claim(ClaimTypes.NameIdentifier, userId.ToString()) };
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
    }
}
