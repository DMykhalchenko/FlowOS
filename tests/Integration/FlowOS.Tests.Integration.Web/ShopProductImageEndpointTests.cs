using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Shop.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// End-to-end coverage for the first real media consumer (#1183): a Shop product image is
/// uploaded (POST /products/{id}/image), stored under a public key of the space, set inline on the
/// product, and served via GET /media/{ref} to anyone, because the shop page is public (#13784). ShopDbContext runs on EF in-memory so the test needs no container.
/// </summary>
public sealed class ShopProductImageEndpointTests(ShopMediaWebFactory factory) : IClassFixture<ShopMediaWebFactory>
{
    private readonly ShopMediaWebFactory _factory = factory;


    [Fact]
    public async Task ProductImage_IsReadByItsOwner_AnotherSpace_AndAGuest()
    {
        var tenant = Guid.NewGuid();
        using var owner = _factory.CreateClient();

        var created = await owner.SendAsync(Json(HttpMethod.Post, "/products", tenant,
            new { name = "Yoga Mat", category = "Equipment", priceKopecks = 50000, stock = 10 }));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var productId = (await created.Content.ReadFromJsonAsync<ProductResponse>())!.Id;

        var upload = await owner.SendAsync(UploadImage($"/products/{productId}/image", tenant, [1, 2, 3, 4]));
        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        var imageRef = (await upload.Content.ReadFromJsonAsync<ProductResponse>())!.ImageRef;
        Assert.False(string.IsNullOrEmpty(imageRef));

        var ownerRead = await owner.SendAsync(Get($"/media/{imageRef}", tenant));
        Assert.Equal(HttpStatusCode.OK, ownerRead.StatusCode);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, await ownerRead.Content.ReadAsByteArrayAsync());

        var foreignRead = await owner.SendAsync(Get($"/media/{imageRef}", Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.OK, foreignRead.StatusCode);

        // #13784 — /s/{slug}/shop is public: a guest reads the photo too.
        using var guest = _factory.CreateClient();
        var guestRead = await guest.GetAsync($"/media/{imageRef}", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, guestRead.StatusCode);
    }

    [Fact]
    public async Task ClearImage_RemovesTheReference()
    {
        var tenant = Guid.NewGuid();
        using var owner = _factory.CreateClient();
        var productId = await CreateProductAsync(owner, tenant);
        await owner.SendAsync(UploadImage($"/products/{productId}/image", tenant, [1, 2, 3, 4]));

        var cleared = await owner.SendAsync(Send(HttpMethod.Delete, $"/products/{productId}/image", tenant));

        Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        Assert.Null((await cleared.Content.ReadFromJsonAsync<ProductResponse>())!.ImageRef);
    }

    [Fact]
    public async Task Upload_RejectsDisallowedContentType()
    {
        var tenant = Guid.NewGuid();
        using var owner = _factory.CreateClient();
        var productId = await CreateProductAsync(owner, tenant);

        var file = new ByteArrayContent([1, 2, 3]);
        file.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        var form = new MultipartFormDataContent { { file, "file", "note.txt" } };
        var request = new HttpRequestMessage(HttpMethod.Post, $"/products/{productId}/image") { Content = form };
        Authenticate(request, tenant);

        var response = await owner.SendAsync(request);

        // The upload-policy rejection (media.content_type_not_allowed) surfaces as a clean client
        // error via DomainProblemDetailsMiddleware, never a 500.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    private static async Task<Guid> CreateProductAsync(HttpClient client, Guid tenant)
    {
        var created = await client.SendAsync(Json(HttpMethod.Post, "/products", tenant,
            new { name = "Yoga Mat", category = "Equipment", priceKopecks = 50000, stock = 10 }));
        return (await created.Content.ReadFromJsonAsync<ProductResponse>())!.Id;
    }

    private sealed record ProductResponse(Guid Id, string? ImageRef);

    private static HttpRequestMessage Json(HttpMethod method, string path, Guid tenant, object body)
    {
        var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        Authenticate(request, tenant);
        return request;
    }

    private static HttpRequestMessage Get(string path, Guid tenant) => Send(HttpMethod.Get, path, tenant);

    private static HttpRequestMessage Send(HttpMethod method, string path, Guid tenant)
    {
        var request = new HttpRequestMessage(method, path);
        Authenticate(request, tenant);
        return request;
    }

    private static HttpRequestMessage UploadImage(string path, Guid tenant, byte[] bytes)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        var form = new MultipartFormDataContent { { file, "file", "image.png" } };

        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = form };
        Authenticate(request, tenant);
        return request;
    }

    private static void Authenticate(HttpRequestMessage request, Guid tenant)
    {
        request.Headers.Add(MediaTestAuthHandler.AuthHeader, "1");
        request.Headers.Add(MediaTestAuthHandler.TenantHeader, tenant.ToString());
    }
}

public sealed class ShopMediaWebFactory : WebApplicationFactory<Program>
{
    private readonly string _mediaRoot =
        Path.Combine(Path.GetTempPath(), "flowos-shop-media-tests", Guid.NewGuid().ToString("N"));

    private readonly string _shopDbName = "shop-" + Guid.NewGuid().ToString("N");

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
            // See MediaServingEndpointTests: error renders need a writable DataProtection key path.
            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(_mediaRoot, "dp-keys")))
                .SetApplicationName("FlowOS");

            // Run ShopDbContext on EF in-memory so the product flow needs no Postgres container.
            // The in-memory provider gets its own internal service provider so it does not clash
            // with the app's still-registered Npgsql provider ("single database provider" rule).
            var descriptors = services
                .Where(d => d.ServiceType == typeof(DbContextOptions<ShopDbContext>) || d.ServiceType == typeof(ShopDbContext))
                .ToList();
            foreach (var descriptor in descriptors)
                services.Remove(descriptor);

            var inMemoryProvider = new ServiceCollection()
                .AddEntityFrameworkInMemoryDatabase()
                .BuildServiceProvider();
            services.AddDbContext<ShopDbContext>(options => options
                .UseInMemoryDatabase(_shopDbName)
                .UseInternalServiceProvider(inMemoryProvider));

            services.AddAuthentication(MediaTestAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, MediaTestAuthHandler>(MediaTestAuthHandler.SchemeName, _ => { });
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultAuthenticateScheme = MediaTestAuthHandler.SchemeName;
                options.DefaultChallengeScheme = MediaTestAuthHandler.SchemeName;
                options.DefaultScheme = MediaTestAuthHandler.SchemeName;
            });

            // TenantSuspensionMiddleware runs after UseAuthentication() and queries ITenantStatusQuery
            // for authenticated requests. These tests exercise shop media, not tenant status.
            services.AddScoped<ITenantStatusQuery, ShopAlwaysActiveTenantStatusQuery>();

            // #3181 — Shop endpoints are now Pro-gated (ProEntitlementEndpointFilter). These tests exercise
            // the product/media flow, not entitlement, so treat the tenant as Pro; the real query reads the
            // Platform subscription DB, which this factory does not register. The gate itself is covered by
            // ShopProGatingEndpointTests.
            services.AddScoped<IProEntitlementQuery, ShopAlwaysProEntitlementQuery>();
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_mediaRoot))
            Directory.Delete(_mediaRoot, recursive: true);
    }
}

internal sealed class ShopAlwaysActiveTenantStatusQuery : ITenantStatusQuery
{
    public Task<TenantStatus?> GetStatusAsync(TenantId tenantId, CancellationToken cancellationToken)
        => Task.FromResult<TenantStatus?>(TenantStatus.Active);

    public Task<bool> IsBookingOpenAsync(TenantId tenantId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
        => Task.FromResult(true);

    public Task<int> GetCancellationWindowHoursAsync(TenantId tenantId, CancellationToken cancellationToken)
        => Task.FromResult(4);
}

internal sealed class ShopAlwaysProEntitlementQuery : IProEntitlementQuery
{
    public Task<bool> IsProAsync(TenantId tenant, CancellationToken cancellationToken) => Task.FromResult(true);
    public Task<bool> IsProAsync(PlatformActorId actor, CancellationToken cancellationToken) => Task.FromResult(true);
    public Task<bool> IsAtLeastAsync(TenantId tenant, ProTier minimumTier, CancellationToken cancellationToken) => Task.FromResult(false);
    public Task<bool> IsAtLeastAsync(PlatformActorId actor, ProTier minimumTier, CancellationToken cancellationToken) => Task.FromResult(false);
}
