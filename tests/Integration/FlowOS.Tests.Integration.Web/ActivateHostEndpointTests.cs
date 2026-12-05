using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Tenants;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Web.Leasing;
using FlowOS.Web.Seeding;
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
using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// End-to-end coverage for #1249: POST /account/activate-host now defers studio provisioning
/// to the wizard. Any user without a tenant is redirected to /onboarding/host and no tenant is
/// created there — role plays no part in it (#2562). A user who already has a TenantId is
/// short-circuited home, to «Актуальне» (/me/feed since #6368; /me/workspace under #6318). PlatformDbContext runs on
/// EF in-memory; no container required.
/// </summary>
public sealed class ActivateHostEndpointTests(ActivateHostWebFactory factory) : IClassFixture<ActivateHostWebFactory>
{
    private readonly ActivateHostWebFactory _factory = factory.ResetPlatformStore();


    [Fact]
    public async Task ActivateHost_WithTeacherRole_RedirectsToWizard_NoTenantCreated()
    {
        var userId = await SeedTeacherUserAsync();

        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await PostActivateHostAsync(client, userId);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/onboarding/host", response.Headers.Location?.OriginalString);

        // No tenant should have been created — provisioning is deferred to wizard completion.
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        Assert.Equal(0, await db.Tenants.CountAsync());
    }

    [Fact]
    public async Task ActivateHost_WithExistingTenant_RedirectsToStudioHome_Idempotent()
    {
        var userId = await SeedTeacherUserWithTenantAsync();

        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await PostActivateHostAsync(client, userId);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/me/feed", response.Headers.Location?.OriginalString);
    }

    // #6318/#6368 — the wizard's own completion door lands a Host home too («Актуальне»), not /admin/crm. The
    // already-provisioned branch reads the same AuthenticatedHome the provisioning branch returns.
    [Fact]
    public async Task CompleteHostOnboarding_WithExistingTenant_RedirectsHome()
    {
        var userId = await SeedTeacherUserWithTenantAsync();

        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        // Every field the wizard posts: the form mapper treats each declared property of
        // CompleteHostOnboardingRequest as mandatory, so an empty post is a 400 before the handler runs.
        var request = new HttpRequestMessage(HttpMethod.Post, "/account/complete-host-onboarding")
        {
            Content = new FormUrlEncodedContent(
            [
                new("PlaceName", "Test Studio"),
                new("StreetAddress", "Khreshchatyk 1"),
                new("AddressLocality", "Kyiv"),
                new("Disciplines", "yoga"),
                new("SpaceName", "Hall"),
                new("SpaceCapacity", "10"),
            ]),
        };
        request.Headers.Add(SeededUserAuthHandler.UserIdHeader, userId.ToString());
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/me/feed", response.Headers.Location?.OriginalString);
    }

    // #2562 — this test used to assert the defect. It pinned the silent bounce as correct behaviour,
    // and it pinned it to `/settings`, a route that had already stopped existing — so it was green
    // for a redirect no user could have followed anywhere. A test that describes a bug precisely will
    // defend that bug precisely, and it will look like coverage while it does.
    //
    // There is no Teacher precondition any more: hosting is responsibility for a PLACE, teaching is a
    // different responsibility, and the rule was enforced on two doors and on none of the act.
    [Fact]
    public async Task ActivateHost_WithoutTeacherRole_ReachesTheWizard()
    {
        var userId = await SeedStudentOnlyUserAsync();

        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await PostActivateHostAsync(client, userId);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/onboarding/host", response.Headers.Location?.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        Assert.Equal(0, await db.Tenants.CountAsync());
    }

    // #12190 — a Telegram-keyed account with no name and no address, leaving «Studio name» empty: the studio gets the fallback name and the
    // «studio» address, never «tg-…». Before #12190 both were built from `Email ?? UserName`.
    [Fact]
    public async Task CompleteHostOnboarding_TelegramKeyedAccountWithNoName_NamesTheStudioByTheFallback_NeverTheKey()
    {
        Guid userId;
        string key;
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var user = FlowOSUser.CreateTelegramKeyedUser(770_012_190);
            var created = await userManager.CreateAsync(user);
            Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));
            (userId, key) = (user.Id, user.UserName!);
        }

        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var request = new HttpRequestMessage(HttpMethod.Post, "/account/complete-host-onboarding")
        {
            Content = new FormUrlEncodedContent(
            [
                new("PlaceName", ""),
                new("StreetAddress", "Khreshchatyk 1"),
                new("AddressLocality", "Kyiv"),
                new("Disciplines", "yoga"),
                new("SpaceName", "Hall"),
                new("SpaceCapacity", "10"),
            ]),
        };
        request.Headers.Add(SeededUserAuthHandler.UserIdHeader, userId.ToString());
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        using var read = _factory.Services.CreateScope();
        var tenant = Assert.Single(await read.ServiceProvider.GetRequiredService<PlatformDbContext>().Tenants
            .Select(t => new { t.Slug, t.Name, t.BillingContactEmail }).ToListAsync());
        Assert.Equal("studio", tenant.Slug);
        Assert.DoesNotContain("tg", tenant.Name, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(key, tenant.Name, StringComparison.Ordinal);
        Assert.Null(tenant.BillingContactEmail);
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

    private async Task<Guid> SeedTeacherUserAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<FlowOSRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        foreach (var role in new[] { FlowOSRoles.Student, FlowOSRoles.Teacher })
        {
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new FlowOSRole(role));
        }

        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("teacher@flowos.local"), "teacher@flowos.local");
        user.EmailConfirmed = true;
        var created = await userManager.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));
        await userManager.AddToRoleAsync(user, FlowOSRoles.Student);
        await userManager.AddToRoleAsync(user, FlowOSRoles.Teacher);

        return user.Id;
    }

    private async Task<Guid> SeedTeacherUserWithTenantAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<FlowOSRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();

        foreach (var role in new[] { FlowOSRoles.Student, FlowOSRoles.Teacher, FlowOSRoles.Host })
        {
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new FlowOSRole(role));
        }

        var tenantId = TenantId.New();
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("provisioned-teacher@flowos.local"), "provisioned-teacher@flowos.local");
        user.EmailConfirmed = true;
        user.AssignTenant(tenantId);
        var created = await userManager.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));
        await userManager.AddToRoleAsync(user, FlowOSRoles.Teacher);
        await userManager.AddToRoleAsync(user, FlowOSRoles.Host);

        db.Tenants.Add(Tenant.Create(tenantId, "Test Studio", "test-studio"));
        await db.SaveChangesAsync();

        return user.Id;
    }

    private async Task<Guid> SeedStudentOnlyUserAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<FlowOSRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Student))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Student));

        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("student-only@flowos.local"), "student-only@flowos.local");
        user.EmailConfirmed = true;
        var created = await userManager.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));
        await userManager.AddToRoleAsync(user, FlowOSRoles.Student);

        return user.Id;
    }
}

public sealed class ActivateHostWebFactory : WebApplicationFactory<Program>
{
    private readonly string _keyRoot =
        Path.Combine(Path.GetTempPath(), "flowos-activate-host-tests", Guid.NewGuid().ToString("N"));

    private readonly string _platformDbName = "platform-" + Guid.NewGuid().ToString("N");
    // The address HostProvisioningTests treats as already taken; null leaves every address free.
    public string? TakenSlug { get; set; }

    // The terms of a hall are a Leasing write and the Leasing store is not reachable here; a test that needs the call answers it.
    public IRentalTermsClient? TermsClient { get; set; }

    private readonly string _schedulingDbName = "scheduling-" + Guid.NewGuid().ToString("N");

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

            // The host wizard lays a studio's first space with its tenant (StudioProvisioning), which is a
            // Scheduling write — so the provisioning tests need that store reachable too, in memory like Platform.
            var schedulingDescriptors = services
                .Where(d => d.ServiceType == typeof(SchedulingDbContext)
                            || (d.ServiceType.IsGenericType
                                && d.ServiceType.GetGenericArguments() is [var schedulingArg]
                                && schedulingArg == typeof(SchedulingDbContext)))
                .ToList();
            foreach (var descriptor in schedulingDescriptors)
                services.Remove(descriptor);

            services.AddDbContext<SchedulingDbContext>(options => options
                .UseInMemoryDatabase(_schedulingDbName)
                .UseInternalServiceProvider(inMemoryProvider));

            // The in-memory provider cannot compile `Tenants.FirstOrDefault(slug)` (the tenant's owned Coordinates),
            // so the slug lookup is answered here; every other repository call is the real one.
            services.AddScoped<ITenantRepository>(sp => new SlugLookupTenantRepository(
                ActivatorUtilities.CreateInstance<TenantRepository>(sp), sp.GetRequiredService<PlatformDbContext>(), () => TakenSlug));

            services.AddScoped<IRentalTermsClient>(sp => TermsClient ?? ActivatorUtilities.CreateInstance<RentalTermsClient>(sp));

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

internal sealed class SlugLookupTenantRepository(ITenantRepository inner, PlatformDbContext db, Func<string?> takenSlug) : ITenantRepository
{
    // A tenant provisioned in this very scope is already tracked, and that is the only one a provisioning step
    // reads back by id; the query that would load it from the store is the one the provider cannot compile.
    public Task<Tenant?> FindAsync(TenantId id, CancellationToken cancellationToken) =>
        Task.FromResult(db.Tenants.Local.FirstOrDefault(t => t.Id == id)) is { Result: not null } tracked
            ? tracked
            : inner.FindAsync(id, cancellationToken);

    public Task<Tenant?> FindBySlugAsync(string slug, CancellationToken cancellationToken) =>
        Task.FromResult(string.Equals(slug, takenSlug(), StringComparison.Ordinal)
            ? Tenant.Create(TenantId.New(), "Taken", slug)
            : null);

    public Task<(IReadOnlyList<Tenant> Items, int TotalCount)> ListActiveAsync(
        int skip, int take, CancellationToken cancellationToken, string? addressLocality = null) =>
        inner.ListActiveAsync(skip, take, cancellationToken, addressLocality);

    public Task<IReadOnlyList<Tenant>> ListActiveWithCoordinatesAsync(CancellationToken cancellationToken) =>
        inner.ListActiveWithCoordinatesAsync(cancellationToken);

    public Task AddAsync(Tenant tenant, CancellationToken cancellationToken) => inner.AddAsync(tenant, cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => inner.SaveChangesAsync(cancellationToken);
}
