// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.DeveloperPlatform.Domain.Access;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Modules.DeveloperPlatform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #12887 — the token endpoint and a token's first use, on the real host.
[Trait("Category", "RequiresContainer")]
public sealed class PublicApiTokenTests
{
    private const string Redirect = "https://app.example.com/callback";
    private const string Verifier = "a-verifier-that-is-long-enough-for-the-test-0123456789";

    [Fact]
    public async Task ACode_BecomesTokens_WhichRefreshOnce_AndAReusedOneEndsTheFamily()
    {
        await using var factory = await PublicApiHost.StartAsync();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var app = await ConsentAsync(factory);

        var issued = await TokenAsync(client, app, ("grant_type", "authorization_code"), ("code", app.Code),
            ("redirect_uri", Redirect), ("code_verifier", Verifier));
        Assert.Equal("Booking.Read", issued.GetProperty("scope").GetString());
        var access = issued.GetProperty("access_token").GetString()!;
        var refresh = issued.GetProperty("refresh_token").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await ReadAsync(client, access)).StatusCode);

        var again = await PostAsync(client, app, ("grant_type", "authorization_code"), ("code", app.Code),
            ("redirect_uri", Redirect), ("code_verifier", Verifier));
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);

        var second = await TokenAsync(client, app, ("grant_type", "refresh_token"), ("refresh_token", refresh));
        var newAccess = second.GetProperty("access_token").GetString()!;

        var reused = await PostAsync(client, app, ("grant_type", "refresh_token"), ("refresh_token", refresh));
        Assert.Equal(HttpStatusCode.BadRequest, reused.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ReadAsync(client, newAccess)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ReadAsync(client, access)).StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var platform = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        Assert.Equal(1, await platform.Database
            .SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM flowos.outbox_messages WHERE event_type LIKE '%ApiRefreshTokenReused'")
            .SingleAsync());
    }

    [Fact]
    public async Task AStudioAndApp_AreLimitedTogether()
    {
        await using var factory = await PublicApiHost.StartAsync(
            ("DeveloperPlatform:RateLimit:Burst", "1"), ("DeveloperPlatform:RateLimit:RequestsPerMinute", "1"));
        var client = factory.CreateClient();
        var app = await ConsentAsync(factory);
        var access = (await TokenAsync(client, app, ("grant_type", "authorization_code"), ("code", app.Code),
            ("redirect_uri", Redirect), ("code_verifier", Verifier))).GetProperty("access_token").GetString()!;

        Assert.Equal(HttpStatusCode.OK, (await ReadAsync(client, access)).StatusCode);
        var refused = await ReadAsync(client, access);
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.NotNull(refused.Headers.RetryAfter);
    }

    [Fact]
    public async Task AWrongSecret_IsRefused_AndARevokeTakesEffectOnTheNextRequest()
    {
        await using var factory = await PublicApiHost.StartAsync();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var app = await ConsentAsync(factory);
        var exchange = new[] { ("grant_type", "authorization_code"), ("code", app.Code), ("redirect_uri", Redirect), ("code_verifier", Verifier) };

        Assert.Equal(HttpStatusCode.Unauthorized, (await PostAsync(client, app with { Secret = "wrong" }, exchange)).StatusCode);
        var access = (await TokenAsync(client, app, exchange)).GetProperty("access_token").GetString()!;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DeveloperPlatformDbContext>();
            var installation = await db.TenantAppInstallations.SingleAsync(i => i.AppId == app.Id);
            installation.ForceRevoke(TimeProvider.System.GetUtcNow());
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await ReadAsync(client, access)).StatusCode);
    }

    [Fact]
    public async Task GuessedTokens_AreThrottledByAddress()
    {
        await using var factory = await PublicApiHost.StartAsync(("DeveloperPlatform:RateLimit:PerAddressPerMinute", "3"));
        var client = factory.CreateClient();

        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await ReadAsync(client, "fos_at_guess" + i)).StatusCode);

        var refused = await ReadAsync(client, "fos_at_guess");
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.NotNull(refused.Headers.RetryAfter);
    }

    private sealed record Consented(AppRegistrationId Id, string Secret, string Code);

    private static async Task<Consented> ConsentAsync(PublicApiHost factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DeveloperPlatformDbContext>();
        var now = TimeProvider.System.GetUtcNow();
        var developer = DeveloperAccount.Register(new PlatformActorId(Guid.NewGuid()), "Dev", now);
        var app = AppRegistration.Register(developer, "App", now);
        app.PublishSelfService(developer, [AppScope.BookingRead], now);
        app.SetRedirectUri(developer, Redirect, now);
        var (_, secret) = app.IssueSecret(developer, now);
        var installation = TenantAppInstallation.Install(
            new TenantId(Guid.NewGuid()), app, developer, true, 1, [AppScope.BookingRead], developer.ActorId, now);
        var (code, value) = AuthorizationCode.Issue(installation, app, Redirect, OpaqueSecret.ChallengeOf(Verifier), now);
        db.AddRange(developer, app, installation, code);
        await db.SaveChangesAsync();
        return new Consented(app.Id, secret, value);
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, Consented app, params (string Key, string Value)[] fields)
    {
        var form = fields.ToDictionary(f => f.Key, f => f.Value);
        form["client_id"] = app.Id.Value.ToString();
        form["client_secret"] = app.Secret;
        return client.PostAsync("/api/oauth/token", new FormUrlEncodedContent(form));
    }

    private static async Task<JsonElement> TokenAsync(HttpClient client, Consented app, params (string Key, string Value)[] fields)
    {
        var response = await PostAsync(client, app, fields);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {body}");
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private static Task<HttpResponseMessage> ReadAsync(HttpClient client, string accessToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/installation");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client.SendAsync(request);
    }
}

// The host over a real database: the token door reads and writes through the module's own context.
internal sealed class PublicApiHost : WebApplicationFactory<Program>
{
    private readonly SharedPostgresContainer _postgres = new();
    private string _connectionString = string.Empty;
    private (string Key, string Value)[] _settings = [];

    public static async Task<PublicApiHost> StartAsync(params (string Key, string Value)[] settings)
    {
        var host = new PublicApiHost { _settings = settings };
        await host._postgres.InitializeAsync();
        var database = "flowos_public_api_" + Guid.NewGuid().ToString("N");
        await host._postgres.EnsureDatabaseAsync(database);
        host._connectionString = host._postgres.GetConnectionString(database);
        // The outbox table is Platform's migration; the module's context only maps it.
        await using (var platform = new PlatformDbContext(
            new DbContextOptionsBuilder<PlatformDbContext>().UseNpgsql(host._connectionString).Options))
            await platform.Database.MigrateAsync();
        await using (var db = new DeveloperPlatformDbContext(
            new DbContextOptionsBuilder<DeveloperPlatformDbContext>().UseNpgsql(host._connectionString).Options))
            await db.Database.MigrateAsync();
        await using (var scheduling = new SchedulingDbContext(
            new DbContextOptionsBuilder<SchedulingDbContext>().UseNpgsql(host._connectionString).Options))
            await scheduling.Database.MigrateAsync();
        await using (var booking = new BookingDbContext(
            new DbContextOptionsBuilder<BookingDbContext>().UseNpgsql(host._connectionString).Options))
            await booking.Database.MigrateAsync();
        return host;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        foreach (var name in new[] { "Attendance", "Booking", "CRM", "ContentHub", "Gamification", "Integrations", "LearningPaths",
            "Memberships", "Notifications", "Payments", "Scheduling", "Shop", "Telegram" })
            builder.UseSetting("ConnectionStrings:" + name, _connectionString);
        builder.UseSetting("ConnectionStrings:Platform", _connectionString);
        foreach (var (key, value) in _settings)
            builder.UseSetting(key, value);
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
    }
}
