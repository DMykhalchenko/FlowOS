using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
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
using System.Net;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #2085: POST /account/unlink-google and /account/unlink-facebook were rejected with an
/// antiforgery 400 because these two endpoints (unlike every sibling native-form endpoint in
/// AccountEndpoints.cs) never called .DisableAntiforgery(). The native forms in
/// SecuritySettingsBody.razor never carried an antiforgery token, so every click was a no-op.
/// Link-google/link-facebook have the identical fix but need the Google/Facebook auth schemes
/// registered to reach Results.Challenge — covered here only for the deterministic unlink path,
/// which needs no external provider config.
/// </summary>
public sealed class SocialAccountLinkAntiforgeryTests(SocialLinkWebFactory factory) : IClassFixture<SocialLinkWebFactory>
{
    private readonly SocialLinkWebFactory _factory = factory.ResetPlatformStore();


    [Theory]
    [InlineData("/account/unlink-google", "info=not_linked")]
    [InlineData("/account/unlink-facebook", "info=facebook_not_linked")]
    public async Task Unlink_WithoutAntiforgeryToken_IsNotRejectedWith400(string path, string expectedQuery)
    {
        var userId = await SeedUserWithNoSocialLoginsAsync();

        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new FormUrlEncodedContent([]),
        };
        request.Headers.Add(SeededUserAuthHandler.UserIdHeader, userId.ToString());

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains(expectedQuery, response.Headers.Location?.OriginalString);
    }

    // #3235 — the exact same defect as #2085 above, one endpoint over: /account/logout was the ONLY account
    // POST that never called .DisableAntiforgery(), so the token-less logout form (FlowAccountMenu /
    // the sign-out form) was rejected with a 400 and sign-out silently never ran ("выход не работает"). This guards
    // the token-less logout POST reaching HandleLogout → the sign-in redirect, not an antiforgery 400.
    [Fact]
    public async Task Logout_WithoutAntiforgeryToken_IsNotRejectedWith400()
    {
        var userId = await SeedUserWithNoSocialLoginsAsync();

        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var request = new HttpRequestMessage(HttpMethod.Post, "/account/logout")
        {
            Content = new FormUrlEncodedContent([]),
        };
        request.Headers.Add(SeededUserAuthHandler.UserIdHeader, userId.ToString());

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/account/sign-in?signedOut=1", response.Headers.Location?.OriginalString);
    }

    private async Task<Guid> SeedUserWithNoSocialLoginsAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("social-link-test@flowos.local"), "social-link-test@flowos.local");
        user.EmailConfirmed = true;
        var created = await userManager.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));

        return user.Id;
    }
}

// public, not internal: it is the base of the factories xUnit builds as class fixtures (#5256), and a
// public fixture type cannot derive from an internal base.
public class SocialLinkWebFactory : WebApplicationFactory<Program>
{
    private readonly string _keyRoot =
        Path.Combine(Path.GetTempPath(), "flowos-social-link-tests", Guid.NewGuid().ToString("N"));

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
