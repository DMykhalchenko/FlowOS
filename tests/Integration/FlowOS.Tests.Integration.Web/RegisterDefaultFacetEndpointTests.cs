using System.Net;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// End-to-end coverage for #1205: registration is the Student-first onboarding entry point.
/// A new account is granted only the Student role (no Host, no Studio tenant) and lands on
/// /activate. PlatformDbContext runs on EF in-memory so the test needs no container.
/// </summary>
public sealed class RegisterDefaultFacetEndpointTests : IDisposable
{
    private const string Email = "newcomer@flowos.local";

    private readonly RegisterFacetWebFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Register_GrantsStudentOnly_NoStudio_RedirectsToActivate()
    {
        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.PostAsync("/account/register", new FormUrlEncodedContent(
        [
            new("FullName", "New Comer"),
            new("Email", Email),
            new("Password", "Str0ng!Passw0rd"),
            new("ConfirmPassword", "Str0ng!Passw0rd"),
        ]));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/activate", response.Headers.Location?.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await userManager.FindByEmailAsync(Email);
        Assert.NotNull(user);
        Assert.Null(user!.TenantId);
        Assert.True(await userManager.IsInRoleAsync(user, FlowOSRoles.Student));
        Assert.False(await userManager.IsInRoleAsync(user, FlowOSRoles.Host));

        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        Assert.Equal(0, await db.Tenants.CountAsync());
    }
}

internal sealed class RegisterFacetWebFactory : WebApplicationFactory<Program>
{
    private readonly string _keyRoot =
        Path.Combine(Path.GetTempPath(), "flowos-register-facet-tests", Guid.NewGuid().ToString("N"));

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

            // Run PlatformDbContext (Identity + Tenants) on EF in-memory so registration needs no
            // Postgres container. A dedicated internal service provider avoids the "single database
            // provider" clash with the still-registered Npgsql provider; the OpenIddict-registered
            // IDbContextOptionsConfiguration<PlatformDbContext> is dropped because its
            // options.UseOpenIddict() ReplaceService is incompatible with the isolated provider
            // (OpenIddict entities still map via PlatformDbContext.OnModelCreating). See
            // ActivateHostEndpointTests for the same harness.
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
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_keyRoot))
            Directory.Delete(_keyRoot, recursive: true);
    }
}
