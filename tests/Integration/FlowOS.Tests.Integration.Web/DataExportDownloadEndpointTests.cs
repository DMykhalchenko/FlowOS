using System.Net;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Platform;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #4619 — the security contract of <c>GET /privacy/export/{packageId}</c>: the token is the credential,
/// the aggregate is what judges it, and every refusal is one flat 404.
/// </summary>
/// <remarks>
/// <para>Driven through the real HTTP pipeline rather than against the handler, because half of what is
/// asserted here is the ENDPOINT's own behaviour: that it is reachable without signing in, that a domain
/// refusal does not escape as a 500, and that three distinguishable refusals are rendered as one
/// indistinguishable answer. None of that is visible from the handler.</para>
///
/// <para>The package repository and the store are in-memory doubles: what is under test is the endpoint
/// over the REAL aggregate, and the aggregate is what makes every one of these decisions.</para>
/// </remarks>
public sealed class DataExportDownloadEndpointTests : IDisposable
{
    private static readonly byte[] Archive = [0x50, 0x4B, 0x03, 0x04, 1, 2, 3];

    private readonly FakeDataExportPackages _packages = new();
    private readonly FakePrivacyExportStore _store = new();
    private readonly DataExportDownloadWebFactory _factory;

    private readonly HttpClient _client;

    public DataExportDownloadEndpointTests()
    {
        _factory = new DataExportDownloadWebFactory(_packages, _store);
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    // A package as the build handler leaves one: bytes in the store, a link minted at `issuedAt`.
    private (DataExportPackageId Id, string Token) Seed(DateTimeOffset issuedAt)
    {
        var token = DataExportLinkToken.Generate();
        var reference = PrivacyExportArtifact.NewReference();
        var package = DataExportPackage.Begin(PlatformActorId.New(), new PrivacyRequestId(Guid.NewGuid()), issuedAt);

        package.Build(reference, DataExportDeliveryLink.Issue(token, issuedAt), issuedAt);
        _packages.Add(package);
        _store.Put(reference, Archive);

        return (package.Id, token);
    }

    private async Task<HttpResponseMessage> GetAsync(DataExportPackageId id, string? token)
    {
        var path = $"/privacy/export/{id.Value}";
        if (token is not null)
            path += $"?token={Uri.EscapeDataString(token)}";

        var response = await _client.GetAsync(path);

        // Buffered here, not by the caller: the test server aborts the request the moment the handler
        // returns, so a body read after that answers "the application aborted the request" — which looks
        // exactly like a failure of the endpoint under test.
        await response.Content.LoadIntoBufferAsync();
        return response;
    }

    [Fact]
    public async Task TheHolderOfTheToken_GetsTheArchive_WithoutSigningIn()
    {
        var (id, token) = Seed(DateTimeOffset.UtcNow);

        var response = await GetAsync(id, token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/zip", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Archive, await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task AnExpiredLink_Gets404()
    {
        // Issued long enough ago that the ruled seven-day window has closed.
        var (id, token) = Seed(DateTimeOffset.UtcNow.AddDays(-30));

        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(id, token)).StatusCode);
    }

    [Fact]
    public async Task AnExhaustedLink_Gets404_AfterTheBudgetIsSpent()
    {
        var (id, token) = Seed(DateTimeOffset.UtcNow);

        for (var use = 1; use <= DataExportDeliveryLink.UseBudget; use++)
            Assert.Equal(HttpStatusCode.OK, (await GetAsync(id, token)).StatusCode);

        // The budget is a budget, not a suggestion: the same token, still inside its window, stops working.
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(id, token)).StatusCode);
    }

    [Fact]
    public async Task AWrongToken_Gets404_AndSpendsNothing()
    {
        var (id, token) = Seed(DateTimeOffset.UtcNow);

        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(id, DataExportLinkToken.Generate())).StatusCode);

        // The real holder is unaffected — a guesser must not be able to burn somebody else's budget.
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(id, token)).StatusCode);
    }

    [Fact]
    public async Task NoTokenAtAll_Gets404() =>
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(Seed(DateTimeOffset.UtcNow).Id, token: null)).StatusCode);

    [Fact]
    public async Task AnUnknownPackage_Gets404_TheSameWayAWrongTokenDoes() =>
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await GetAsync(DataExportPackageId.New(), DataExportLinkToken.Generate())).StatusCode);

    // The store lost the object the link verifies against. A 404 rather than a 500: the person is told the
    // same thing either way, and the operator learns it from the warning the endpoint logs.
    [Fact]
    public async Task AVerifiedLinkOverAMissingArchive_Gets404()
    {
        var (id, token) = Seed(DateTimeOffset.UtcNow);
        _store.Clear();

        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(id, token)).StatusCode);
    }

    private sealed class FakeDataExportPackages : IDataExportPackageRepository
    {
        private readonly Dictionary<Guid, DataExportPackage> _packages = [];

        public void Add(DataExportPackage package) => _packages[package.Id.Value] = package;

        public Task<DataExportPackage?> FindByIdAsync(DataExportPackageId id, CancellationToken cancellationToken) =>
            Task.FromResult(_packages.GetValueOrDefault(id.Value));

        public Task<DataExportPackage?> FindByRequestAsync(PrivacyRequestId requestId, CancellationToken cancellationToken) =>
            Task.FromResult(_packages.Values.FirstOrDefault(p => p.PrivacyRequestId == requestId));

        public Task AddAsync(DataExportPackage package, CancellationToken cancellationToken)
        {
            Add(package);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<DataExportPackage>> GetExpiredWithArtifactAsync(
            DateTimeOffset now, int batchSize, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DataExportPackage>>(
                _packages.Values
                    .Where(p => p.ArtifactRef is not null && p.DeliveryLink is { } link && link.IsExpired(now))
                    .Take(batchSize)
                    .ToList());

        public Task<IReadOnlyList<DataExportPackage>> GetWithArtifactByActorAsync(
            PlatformActorId actorId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DataExportPackage>>(
                _packages.Values.Where(p => p.ActorId == actorId && p.ArtifactRef is not null).ToList());

        public Task<IReadOnlyList<DataExportPackage>> GetStalledBuiltAsync(
            DateTimeOffset builtBefore, int batchSize, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DataExportPackage>>(
                _packages.Values
                    .Where(p => p.Status == DataExportPackageStatus.Built && p.BuiltAtUtc < builtBefore)
                    .Take(batchSize)
                    .ToList());

        public Task<DataExportPackage?> ReReadAsync(DataExportPackage package, CancellationToken cancellationToken) =>
            Task.FromResult(_packages.GetValueOrDefault(package.Id.Value));

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken) => Task.FromResult(true);
    }

    private sealed class FakePrivacyExportStore : IPrivacyExportStore
    {
        private readonly Dictionary<string, byte[]> _objects = new(StringComparer.Ordinal);

        public void Put(string reference, byte[] content) => _objects[reference] = content;

        public void Clear() => _objects.Clear();

        public Task PutAsync(string reference, byte[] content, CancellationToken cancellationToken = default)
        {
            _objects[reference] = content;
            return Task.CompletedTask;
        }

        public Task<byte[]?> GetAsync(string reference, CancellationToken cancellationToken = default) =>
            Task.FromResult(_objects.GetValueOrDefault(reference));

        public Task DeleteAsync(string reference, CancellationToken cancellationToken = default)
        {
            _objects.Remove(reference);
            return Task.CompletedTask;
        }
    }
}

internal sealed class DataExportDownloadWebFactory : WebApplicationFactory<Program>
{
    private readonly string _keyRoot =
        Path.Combine(Path.GetTempPath(), "flowos-data-export-tests", Guid.NewGuid().ToString("N"));

    private readonly IDataExportPackageRepository _packages;
    private readonly IPrivacyExportStore _store;

    internal DataExportDownloadWebFactory(IDataExportPackageRepository packages, IPrivacyExportStore store)
    {
        _packages = packages;
        _store = store;
    }

    // No database is reached: the endpoint is anonymous, so the tenant-suspension middleware (the one
    // thing on this path that queries) never runs, and the two services the handler needs are replaced.
    private static readonly string[] Modules =
    [
        "Platform", "Attendance", "Booking", "CRM", "ContentHub", "Gamification", "Integrations",
        "LearningPaths", "Memberships", "Notifications", "Payments", "Scheduling", "Shop", "Telegram",
    ];

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(
            Modules.ToDictionary(
                module => $"ConnectionStrings:{module}",
                _ => (string?)"Host=localhost;Database=test;Username=flowos;Password=flowos_dev")));

        builder.ConfigureTestServices(services =>
        {
            // A 404 re-executes into the Blazor error page, which needs data protection keys the app
            // otherwise reads from an unwritable production path — without this the status code under
            // test is lost to a 500.
            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(_keyRoot, "dp-keys")))
                .SetApplicationName("FlowOS");

            services.AddScoped(_ => _packages);
            services.AddScoped(_ => _store);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_keyRoot))
            Directory.Delete(_keyRoot, recursive: true);
    }
}
