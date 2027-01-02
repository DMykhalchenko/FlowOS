// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web;
using System.Net;
using System.Text.Json;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #11867 / ADR-0032 — the three /connect doors on the real host over a real database, from a person signed in on the web to a revoked session.
[Trait("Category", "RequiresContainer")]
public sealed class FirstPartyConnectEndpointTests
{
    private const string Client = "flowos-shell-android";
    private const string Redirect = "https://flowos.in.ua/app-link/callback";
    private const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    private const string Challenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";

    [Fact]
    public async Task ASignedInPerson_GetsACode_TradesItForTokens_RefreshesOnce_AndSignsOut()
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var userId = await SeedUserAsync(factory);

        var code = await CodeAsync(client, userId, state: "xyz");
        var issued = await TokenAsync(client, ("grant_type", "authorization_code"), ("client_id", Client), ("code", code),
            ("redirect_uri", Redirect), ("code_verifier", Verifier), ("device_id", "device-1"), ("device_label", "Pixel"));
        Assert.Equal(HttpStatusCode.OK, issued.Status);
        var refresh = issued.Body.GetProperty("refresh_token").GetString()!;
        Assert.StartsWith("fos_ft_", issued.Body.GetProperty("access_token").GetString());
        Assert.Equal(3600, issued.Body.GetProperty("expires_in").GetInt32());

        Assert.Equal(HttpStatusCode.BadRequest, (await TokenAsync(client, ("grant_type", "authorization_code"), ("client_id", Client),
            ("code", code), ("redirect_uri", Redirect), ("code_verifier", Verifier), ("device_id", "device-1"))).Status);

        var second = await TokenAsync(client, ("grant_type", "refresh_token"), ("client_id", Client), ("refresh_token", refresh));
        Assert.Equal(HttpStatusCode.OK, second.Status);
        var newRefresh = second.Body.GetProperty("refresh_token").GetString()!;

        var replay = await TokenAsync(client, ("grant_type", "refresh_token"), ("client_id", Client), ("refresh_token", refresh));
        Assert.Equal(HttpStatusCode.BadRequest, replay.Status);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await TokenAsync(client, ("grant_type", "refresh_token"), ("client_id", Client), ("refresh_token", newRefresh))).Status);
    }

    [Fact]
    public async Task Authorize_RefusesAnUnregisteredAddress_WithoutRedirectingToIt_AndAnAnonymousCallerIsSentToSignIn()
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var userId = await SeedUserAsync(factory);

        var bad = await AuthorizeAsync(client, userId, "https://evil.example/cb");
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Null(bad.Headers.Location);

        var anonymous = await client.GetAsync(AuthorizeUrl(Redirect, state: null));
        Assert.NotEqual(HttpStatusCode.OK, anonymous.StatusCode);
        Assert.DoesNotContain("code=", anonymous.Headers.Location?.OriginalString ?? string.Empty);
        Assert.NotEqual(HttpStatusCode.BadRequest, anonymous.StatusCode);
    }

    [Fact]
    public async Task Authorize_WithPromptLogin_EndsTheBrowsersSession_AndAsksOnce_OnlyForARegisteredAddress()
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var userId = await SeedUserAsync(factory);

        foreach (var signedIn in new[] { true, false })
        {
            var asked = await PromptAsync(Redirect, signedIn);
            Assert.Equal(HttpStatusCode.Redirect, asked.StatusCode);
            Assert.Contains(asked.Headers.GetValues("Set-Cookie"), c => c.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase));
            var location = new Uri(new Uri("https://localhost"), asked.Headers.Location!);
            Assert.Equal("/account/sign-in", location.AbsolutePath);
            var back = System.Web.HttpUtility.ParseQueryString(location.Query)["returnUrl"]!;
            Assert.StartsWith("/connect/authorize?", back);
            var carried = System.Web.HttpUtility.ParseQueryString(back[back.IndexOf('?', StringComparison.Ordinal)..]);
            Assert.Equal((Redirect, Challenge, "xyz", null), (carried["redirect_uri"], carried["code_challenge"], carried["state"], carried["prompt"]));
        }

        var refused = await PromptAsync("https://evil.example/cb", signedIn: true);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.False(refused.Headers.Contains("Set-Cookie"));

        Task<HttpResponseMessage> PromptAsync(string redirect, bool signedIn)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, AuthorizeUrl(redirect, "xyz") + "&prompt=login");
            if (signedIn)
                request.Headers.Add(FirstPartyTestAuth.Header, userId.ToString());
            return client.SendAsync(request);
        }
    }

    [Fact]
    public async Task SignOut_RevokesTheSession_AndAnUnknownTokenStillAnswers200()
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var userId = await SeedUserAsync(factory);
        var code = await CodeAsync(client, userId, state: null);
        var issued = await TokenAsync(client, ("grant_type", "authorization_code"), ("client_id", Client), ("code", code),
            ("redirect_uri", Redirect), ("code_verifier", Verifier), ("device_id", "device-1"));
        var refresh = issued.Body.GetProperty("refresh_token").GetString()!;

        Assert.Equal(HttpStatusCode.OK, (await PostAsync(client, "/connect/revoke", ("client_id", Client), ("token", refresh))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(client, "/connect/revoke", ("client_id", Client), ("token", "fos_ft_unknown"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostAsync(client, "/connect/revoke", ("client_id", "other"), ("token", refresh))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await TokenAsync(client, ("grant_type", "refresh_token"), ("client_id", Client), ("refresh_token", refresh))).Status);
    }

    [Fact]
    public async Task AnUnknownClient_IsRefusedAtTheTokenDoor_AndAnUnknownGrantTypeIsNamed()
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await TokenAsync(client, ("grant_type", "refresh_token"), ("client_id", "nope"), ("refresh_token", "fos_fr_x"))).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await TokenAsync(client, ("grant_type", "password"), ("client_id", Client))).Status);
    }

    private static string AuthorizeUrl(string redirect, string? state)
        => $"/connect/authorize?response_type=code&client_id={Client}&redirect_uri={Uri.EscapeDataString(redirect)}"
           + $"&code_challenge={Challenge}&code_challenge_method=S256" + (state is null ? "" : $"&state={state}");

    private static Task<HttpResponseMessage> AuthorizeAsync(HttpClient client, Guid userId, string redirect)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, AuthorizeUrl(redirect, state: null));
        request.Headers.Add(FirstPartyTestAuth.Header, userId.ToString());
        return client.SendAsync(request);
    }

    private static async Task<string> CodeAsync(HttpClient client, Guid userId, string? state)
    {
        var response = await AuthorizeAsync(client, userId, Redirect);
        if (state is not null)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, AuthorizeUrl(Redirect, state));
            request.Headers.Add(FirstPartyTestAuth.Header, userId.ToString());
            response = await client.SendAsync(request);
            Assert.Contains($"state={state}", response.Headers.Location!.OriginalString);
        }

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!;
        Assert.StartsWith(Redirect, location.OriginalString);
        var query = System.Web.HttpUtility.ParseQueryString(location.Query);
        return query["code"]!;
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> TokenAsync(HttpClient client, params (string, string)[] form)
    {
        var response = await PostAsync(client, "/connect/token", form);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return (response.StatusCode, document.RootElement.Clone());
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string path, params (string Key, string Value)[] form)
        => client.PostAsync(path, new FormUrlEncodedContent(form.Select(f => new KeyValuePair<string, string>(f.Key, f.Value))));

    private static async Task<Guid> SeedUserAsync(FirstPartyHost factory)
    {
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var email = $"shell-{Guid.NewGuid():N}@flowos.local";
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For(email), email);
        var created = await users.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));
        return user.Id;
    }
}

internal static class FirstPartyTestAuth
{
    public const string Header = SeededUserAuthHandler.UserIdHeader;
}

internal sealed class FirstPartyHost : WebApplicationFactory<Program>
{
    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _mediaRoot = Path.Combine(Path.GetTempPath(), "flowos-first-party-media", Guid.NewGuid().ToString("N"));
    private string _connectionString = string.Empty;
    private bool _appliesMigrations;

    private (string Key, string Value)[] _settings = [];

    public static async Task<FirstPartyHost> StartAsync(params (string Key, string Value)[] settings)
    {
        var host = new FirstPartyHost { _settings = settings };
        await host._postgres.InitializeAsync();
        var database = "flowos_first_party_" + Guid.NewGuid().ToString("N");
        await host._postgres.EnsureDatabaseFromTemplateAsync(database, "first_party_core", MigrateCoreModulesAsync);
        host._connectionString = host._postgres.GetConnectionString(database);
        return host;
    }

    private static async Task MigrateCoreModulesAsync(string connectionString)
    {
        await using var platform = new PlatformDbContext(
            new DbContextOptionsBuilder<PlatformDbContext>().UseNpgsql(connectionString).Options);
        await platform.Database.MigrateAsync();
        await using var crm = new FlowOS.Modules.CRM.Infrastructure.Persistence.CrmDbContext(
            new DbContextOptionsBuilder<FlowOS.Modules.CRM.Infrastructure.Persistence.CrmDbContext>().UseNpgsql(connectionString).Options);
        await crm.Database.MigrateAsync();
        await using var scheduling = new FlowOS.Modules.Scheduling.Infrastructure.Persistence.SchedulingDbContext(
            new DbContextOptionsBuilder<FlowOS.Modules.Scheduling.Infrastructure.Persistence.SchedulingDbContext>().UseNpgsql(connectionString).Options);
        await scheduling.Database.MigrateAsync();
        await using var booking = new FlowOS.Modules.Booking.Infrastructure.Persistence.BookingDbContext(
            new DbContextOptionsBuilder<FlowOS.Modules.Booking.Infrastructure.Persistence.BookingDbContext>().UseNpgsql(connectionString).Options);
        await booking.Database.MigrateAsync();
        await using var notifications = new NotificationsDbContext(
            new DbContextOptionsBuilder<NotificationsDbContext>()
                .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "notifications")).Options);
        await notifications.Database.MigrateAsync();
    }

    // A host with EVERY module's schema (the application's own startup applies them, as on a deployed stand) and the bookable stand seeded: a studio that is open for booking, a published class
    // and a student who can book it.
    public static async Task<FirstPartyHost> StartWithBookableStandAsync(params (string Key, string Value)[] settings)
    {
        var host = new FirstPartyHost { _settings = settings };
        await host._postgres.InitializeAsync();
        var database = "flowos_first_party_" + Guid.NewGuid().ToString("N");
        await host._postgres.EnsureDatabaseFromTemplateAsync(database, "first_party_all", MigrateAllModulesAsync);
        host._connectionString = host._postgres.GetConnectionString(database);

        host._appliesMigrations = true;
        _ = host.Services;

        await using var scope = host.Services.CreateAsyncScope();
        await new DemoBookableStandScenario().SeedAsync(scope.ServiceProvider, CancellationToken.None);
        return host;
    }

    // #14049 — applied by the application's own startup, once per test process; every host gets a copy of the result and finds nothing left to apply. The template
    // host is disposed before the first copy is taken, and it never initialises the container of its own.
    private static async Task MigrateAllModulesAsync(string connectionString)
    {
        await using var host = new FirstPartyHost { _connectionString = connectionString, _appliesMigrations = true };
        _ = host.Services;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // The application applies every module's schema at start only in the «Container» environment (Program.cs). Not a process variable: other test classes of this
        // assembly build hosts on an in-memory database at the same time, and a migration on those throws (main was red on it, #13330).
        builder.UseEnvironment(_appliesMigrations ? "Container" : "Test");
        foreach (var name in new[] { "Attendance", "Booking", "CRM", "ContentHub", "Gamification", "Integrations", "LearningPaths",
            "Memberships", "Notifications", "Payments", "Scheduling", "Shop", "Telegram", "Platform" })
            builder.UseSetting("ConnectionStrings:" + name, _connectionString);
        foreach (var (key, value) in _settings)
            builder.UseSetting(key, value);
        // The seeded studio's payment credential is encrypted; without a writable key ring the data-protection default is a system path.
        builder.UseSetting("DataProtection:KeyPath", Path.Combine(Path.GetTempPath(), "flowos-first-party-dp-keys", Guid.NewGuid().ToString("N")));
        // A photo is a real file, under a temporary root: the default is a system path too.
        builder.UseSetting("Media:Filesystem:RootPath", _mediaRoot);
        builder.UseSetting("FirstPartyAuth:Clients:0:ClientId", "flowos-shell-android");
        builder.UseSetting("FirstPartyAuth:Clients:0:RedirectUris:0", "https://flowos.in.ua/app-link/callback");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveBackgroundWork();
            services.AddAuthentication(SeededUserAuthHandler.SchemeName)
                .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, SeededUserAuthHandler>(SeededUserAuthHandler.SchemeName, _ => { });
            services.PostConfigure<Microsoft.AspNetCore.Authentication.AuthenticationOptions>(options =>
            {
                options.DefaultAuthenticateScheme = SeededUserAuthHandler.SchemeName;
                options.DefaultChallengeScheme = SeededUserAuthHandler.SchemeName;
                options.DefaultScheme = SeededUserAuthHandler.SchemeName;
            });
        });
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
        if (Directory.Exists(_mediaRoot))
            Directory.Delete(_mediaRoot, recursive: true);
    }
}
