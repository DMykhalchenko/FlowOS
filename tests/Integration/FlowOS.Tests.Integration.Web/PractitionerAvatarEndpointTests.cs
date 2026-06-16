using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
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
/// End-to-end coverage for #1223 (Media epic #1166): the platform-scoped media consumer. An
/// authenticated practitioner uploads an avatar; it is stored under a platform-scoped key
/// (MediaScope.ForPlatform), set as a MediaRef on the profile, and served via GET /media/{ref}
/// to the owner. PractitionerDbContext runs on EF in-memory with a filesystem media store, so
/// the test needs no container.
/// </summary>
public sealed class PractitionerAvatarEndpointTests : IDisposable
{
    private readonly PractitionerAvatarWebFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task UploadAvatar_SetsPlatformScopedRef_AndServesToOwner_ThenClears()
    {
        var actorId = Guid.NewGuid();
        await SeedPractitionerProfileAsync(actorId);

        using var client = _factory.CreateClient();

        var upload = await client.SendAsync(UploadAvatar(actorId, [9, 8, 7, 6]));
        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        var avatarRef = (await upload.Content.ReadFromJsonAsync<AvatarResponse>())!.AvatarRef;
        Assert.False(string.IsNullOrEmpty(avatarRef));

        // Platform-scoped key: "p.{actorId:N}.{random:N}" — proves it is NOT tenant-scoped.
        Assert.StartsWith($"p.{actorId:N}.", avatarRef);

        var read = await client.SendAsync(Get($"/media/{avatarRef}", actorId));
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(new byte[] { 9, 8, 7, 6 }, await read.Content.ReadAsByteArrayAsync());

        var cleared = await client.SendAsync(Send(HttpMethod.Delete, "/api/practitioner/profile/avatar", actorId));
        Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        Assert.Null((await cleared.Content.ReadFromJsonAsync<AvatarResponse>())!.AvatarRef);
    }

    private async Task SeedPractitionerProfileAsync(Guid actorId)
    {
        using var scope = _factory.Services.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IPractitionerProfileRepository>();
        var profile = PractitionerProfile.Create(new PlatformActorId(actorId), "Yoga Teacher");
        await repository.AddAsync(profile, default);
        await repository.SaveChangesAsync(default);
    }

    private sealed record AvatarResponse(string? AvatarRef);

    private static HttpRequestMessage UploadAvatar(Guid actorId, byte[] bytes)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        var form = new MultipartFormDataContent { { file, "file", "avatar.png" } };

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/practitioner/profile/avatar") { Content = form };
        Authenticate(request, actorId);
        return request;
    }

    private static HttpRequestMessage Get(string path, Guid actorId) => Send(HttpMethod.Get, path, actorId);

    private static HttpRequestMessage Send(HttpMethod method, string path, Guid actorId)
    {
        var request = new HttpRequestMessage(method, path);
        Authenticate(request, actorId);
        return request;
    }

    private static void Authenticate(HttpRequestMessage request, Guid actorId) =>
        request.Headers.Add(ActorTestAuthHandler.ActorHeader, actorId.ToString());
}

internal sealed class PractitionerAvatarWebFactory : WebApplicationFactory<Program>
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "flowos-practitioner-avatar-tests", Guid.NewGuid().ToString("N"));

    private readonly string _platformDbName = "practitioner-" + Guid.NewGuid().ToString("N");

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
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(
            new Dictionary<string, string?>(FakeConnectionStrings)
            {
                ["Media:Filesystem:RootPath"] = _root,
            }));

        builder.ConfigureTestServices(services =>
        {
            // See MediaServingEndpointTests: error renders need a writable DataProtection key path.
            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(_root, "dp-keys")))
                .SetApplicationName("FlowOS");

            // Run PractitionerDbContext (platform-scoped) on EF in-memory with its own internal
            // service provider so it does not clash with the app's still-registered Npgsql provider
            // ("single database provider" rule) — mirrors ShopProductImageEndpointTests.
            var descriptors = services
                .Where(d => d.ServiceType == typeof(PractitionerDbContext)
                            || d.ServiceType == typeof(DbContextOptions<PractitionerDbContext>))
                .ToList();
            foreach (var descriptor in descriptors)
                services.Remove(descriptor);

            var inMemoryProvider = new ServiceCollection()
                .AddEntityFrameworkInMemoryDatabase()
                .BuildServiceProvider();
            services.AddDbContext<PractitionerDbContext>(options => options
                .UseInMemoryDatabase(_platformDbName)
                .UseInternalServiceProvider(inMemoryProvider));

            // Authenticate as the platform actor named in a request header (emits the
            // platform_actor_id claim the practitioner endpoints read).
            services.AddAuthentication(ActorTestAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, ActorTestAuthHandler>(ActorTestAuthHandler.SchemeName, _ => { });
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultAuthenticateScheme = ActorTestAuthHandler.SchemeName;
                options.DefaultChallengeScheme = ActorTestAuthHandler.SchemeName;
                options.DefaultScheme = ActorTestAuthHandler.SchemeName;
            });
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}

internal sealed class ActorTestAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "ActorTest";
    public const string ActorHeader = "X-Test-Actor";

    public ActorTestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(ActorHeader, out var actor))
            return Task.FromResult(AuthenticateResult.NoResult());

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, actor.ToString()),
            new Claim("platform_actor_id", actor.ToString()),
        };
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
    }
}
