using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Media;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// Integration coverage for the ADR-0011 §3 isolation contract on <c>GET /media/{ref}</c>:
/// owner-scoped reads succeed; cross-tenant and tenant↔platform mismatches return 404 (never
/// bytes); unauthenticated callers are challenged.
/// </summary>
public sealed class MediaServingEndpointTests(MediaServingWebFactory factory) : IClassFixture<MediaServingWebFactory>
{
    private readonly MediaServingWebFactory _factory = factory;


    private async Task<MediaRef> SeedAsync(MediaScope scope)
    {
        var store = _factory.Services.GetRequiredService<IMediaStore>();
        var reference = MediaRef.From(scope.ToKey(Guid.NewGuid()));
        await store.PutAsync(reference, MediaVariant.Original, new MediaContent([7, 7, 7], "image/png"));
        return reference;
    }

    [Fact]
    public async Task OwningTenant_ReadsItsMedia()
    {
        var tenant = TenantId.New();
        var reference = await SeedAsync(MediaScope.ForTenant(tenant));

        using var client = _factory.CreateClient();
        var response = await client.SendAsync(Request(reference, tenant));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(new byte[] { 7, 7, 7 }, await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task ForeignTenant_Gets404()
    {
        var reference = await SeedAsync(MediaScope.ForTenant(TenantId.New()));

        using var client = _factory.CreateClient();
        var response = await client.SendAsync(Request(reference, TenantId.New()));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task PlatformRequestReachingTenantMedia_Gets404()
    {
        // tenant↔platform mismatch: an authenticated caller with no tenant context.
        var reference = await SeedAsync(MediaScope.ForTenant(TenantId.New()));

        using var client = _factory.CreateClient();
        var response = await client.SendAsync(Request(reference, tenant: null));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task PlatformMedia_ReadableByAuthenticatedCaller()
    {
        var reference = await SeedAsync(MediaScope.ForPlatform(new PlatformActorId(Guid.NewGuid())));

        using var client = _factory.CreateClient();
        var response = await client.SendAsync(Request(reference, tenant: null));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task PlatformMedia_ReadableByTenantScopedCaller()
    {
        // Platform-owned media is platform-global: a studio (tenant-scoped) caller sees it too.
        var reference = await SeedAsync(MediaScope.ForPlatform(new PlatformActorId(Guid.NewGuid())));

        using var client = _factory.CreateClient();
        var response = await client.SendAsync(Request(reference, TenantId.New()));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ThumbnailVariant_RoundTripsToTheThumbnailRendition()
    {
        var tenant = TenantId.New();
        var reference = MediaRef.From(MediaScope.ForTenant(tenant).ToKey(Guid.NewGuid()));
        var store = _factory.Services.GetRequiredService<IMediaStore>();
        await store.PutAsync(reference, MediaVariant.Original, new MediaContent([1], "image/png"));
        await store.PutAsync(reference, MediaVariant.Thumbnail, new MediaContent([2, 2], "image/webp"));

        using var client = _factory.CreateClient();
        var thumb = await client.SendAsync(Request(reference, tenant, variant: "thumbnail"));

        Assert.Equal(HttpStatusCode.OK, thumb.StatusCode);
        Assert.Equal("image/webp", thumb.Content.Headers.ContentType?.MediaType);
        Assert.Equal(new byte[] { 2, 2 }, await thumb.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task UnknownVariant_Gets404()
    {
        var tenant = TenantId.New();
        var reference = await SeedAsync(MediaScope.ForTenant(tenant));

        using var client = _factory.CreateClient();
        var response = await client.SendAsync(Request(reference, tenant, variant: "bogus"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Unauthenticated_GetsNotFound()
    {
        // The media endpoint is AllowAnonymous (platform avatars must be publicly readable per
        // ADR-0011). Unauthenticated callers reaching tenant-scoped media fail the MediaAccessPolicy
        // ownership check (no tenant claim) and receive 404, not 401.
        var reference = await SeedAsync(MediaScope.ForTenant(TenantId.New()));

        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var response = await client.GetAsync($"/media/{reference.Key}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task UnknownKey_Gets404()
    {
        using var client = _factory.CreateClient();
        var response = await client.SendAsync(Request(MediaRef.From("not-a-scoped-key"), TenantId.New()));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task PlatformMedia_IsServedImmutableAndShareable()
    {
        var reference = await SeedAsync(MediaScope.ForPlatform(new PlatformActorId(Guid.NewGuid())));

        using var client = _factory.CreateClient();
        var response = await client.SendAsync(Request(reference, tenant: null));

        Assert.Equal("public, max-age=31536000, immutable", response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task PublicTenantMedia_IsServedImmutableAndShareable()
    {
        var tenant = TenantId.New();
        var reference = await SeedAsync(MediaScope.ForPublicTenant(tenant));

        using var client = _factory.CreateClient();
        var response = await client.SendAsync(Request(reference, tenant: null));

        Assert.Equal("public, max-age=31536000, immutable", response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task TenantMedia_IsNeverCacheableBySharedCaches()
    {
        var tenant = TenantId.New();
        var reference = await SeedAsync(MediaScope.ForTenant(tenant));

        using var client = _factory.CreateClient();
        var response = await client.SendAsync(Request(reference, tenant));

        Assert.True(response.Headers.CacheControl?.Private);
        Assert.False(response.Headers.CacheControl?.Public);
        Assert.Equal(TimeSpan.FromDays(1), response.Headers.CacheControl?.MaxAge);
    }

    [Fact]
    public async Task ResizedVariantOfAnOldUpload_IsRenderedFromTheOriginalAndServedAsWebp()
    {
        var scope = MediaScope.ForPlatform(new PlatformActorId(Guid.NewGuid()));
        var reference = MediaRef.From(scope.ToKey(Guid.NewGuid()));
        using var bitmap = new SkiaSharp.SKBitmap(2400, 1600);
        bitmap.Erase(SkiaSharp.SKColors.SteelBlue);
        using var image = SkiaSharp.SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 90);
        var original = new MediaContent(encoded.ToArray(), "image/jpeg");
        await _factory.Services.GetRequiredService<IMediaStore>().PutAsync(reference, MediaVariant.Original, original);

        using var client = _factory.CreateClient();
        var response = await client.SendAsync(Request(reference, tenant: null, variant: "medium"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/webp", response.Content.Headers.ContentType?.MediaType);
        Assert.True((await response.Content.ReadAsByteArrayAsync()).Length < original.Length);
    }

    private static HttpRequestMessage Request(MediaRef reference, TenantId? tenant, string? variant = null)
    {
        var path = $"/media/{reference.Key}";
        if (variant is not null)
            path += $"?variant={variant}";

        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add(MediaTestAuthHandler.AuthHeader, "1");
        if (tenant is { } t)
            request.Headers.Add(MediaTestAuthHandler.TenantHeader, t.Value.ToString());
        return request;
    }
}

public sealed class MediaServingWebFactory : WebApplicationFactory<Program>
{
    private readonly string _mediaRoot =
        Path.Combine(Path.GetTempPath(), "flowos-media-serving-tests", Guid.NewGuid().ToString("N"));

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
                ["Media:Filesystem:RootPath"] = _mediaRoot,
            }));

        builder.ConfigureTestServices(services =>
        {
            // Error responses (404/401) re-execute into a Blazor error page that protects
            // component state. The app wires DataProtection keys to a fixed prod path read
            // eagerly at registration (unwritable here), so repoint it to a temp dir — the last
            // registration wins — so the error render succeeds and the status code is preserved.
            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(_mediaRoot, "dp-keys")))
                .SetApplicationName("FlowOS");

            services.AddAuthentication(MediaTestAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, MediaTestAuthHandler>(MediaTestAuthHandler.SchemeName, _ => { });
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultAuthenticateScheme = MediaTestAuthHandler.SchemeName;
                options.DefaultChallengeScheme = MediaTestAuthHandler.SchemeName;
                options.DefaultScheme = MediaTestAuthHandler.SchemeName;
            });

            // TenantSuspensionMiddleware runs after UseAuthentication() and queries ITenantStatusQuery
            // for authenticated requests. These tests exercise media isolation, not tenant status,
            // so always return Active to avoid opening a real PostgreSQL connection.
            services.AddScoped<ITenantStatusQuery, AlwaysActiveTenantStatusQuery>();
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_mediaRoot))
            Directory.Delete(_mediaRoot, recursive: true);
    }
}

internal sealed class MediaTestAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "MediaTest";
    public const string AuthHeader = "X-Test-Auth";
    public const string TenantHeader = "X-Test-Tenant";
    public const string RoleHeader = "X-Test-Role";

    public MediaTestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.ContainsKey(AuthHeader))
            return Task.FromResult(AuthenticateResult.NoResult());

        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, "test-user") };
        if (Request.Headers.TryGetValue(TenantHeader, out var tenant))
            claims.Add(new Claim("tenant_id", tenant.ToString()));
        if (Request.Headers.TryGetValue(RoleHeader, out var role))
            claims.Add(new Claim(ClaimTypes.Role, role.ToString()));

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
    }
}

internal sealed class AlwaysActiveTenantStatusQuery : ITenantStatusQuery
{
    public Task<TenantStatus?> GetStatusAsync(TenantId tenantId, CancellationToken cancellationToken)
        => Task.FromResult<TenantStatus?>(TenantStatus.Active);

    public Task<bool> IsBookingOpenAsync(TenantId tenantId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
        => Task.FromResult(true);

    public Task<int> GetCancellationWindowHoursAsync(TenantId tenantId, CancellationToken cancellationToken)
        => Task.FromResult(4);
}
