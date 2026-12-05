using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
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
/// #4619/#6165 — the security contract of <c>GET /privacy/export/{packageId}</c> (landing) and
/// <c>GET /privacy/export/{packageId}/download</c> (the actual handover): the token is the credential,
/// the aggregate is what judges it, every refusal from <c>/download</c> is one flat 404, and the landing
/// page a mail-scanner prefetches never spends a use.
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
    private (DataExportPackageId Id, string Token) Seed(DateTimeOffset issuedAt, PlatformActorId? actor = null)
    {
        var token = DataExportLinkToken.Generate();
        var reference = PrivacyExportArtifact.NewReference();
        var package = DataExportPackage.Begin(actor ?? PlatformActorId.New(), new PrivacyRequestId(Guid.NewGuid()), issuedAt);

        package.Build(reference, DataExportDeliveryLink.Issue(token, issuedAt), issuedAt);
        _packages.Add(package);
        _store.Put(reference, Archive);

        return (package.Id, token);
    }

    private async Task<HttpResponseMessage> GetLandingAsync(DataExportPackageId id, string? token)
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

    private async Task<HttpResponseMessage> GetDownloadAsync(DataExportPackageId id, string? token)
    {
        var path = $"/privacy/export/{id.Value}/download";
        if (token is not null)
            path += $"?token={Uri.EscapeDataString(token)}";

        var response = await _client.GetAsync(path);
        await response.Content.LoadIntoBufferAsync();
        return response;
    }

    // #12191 — the person's own download in the app: signed in as `actor`, or anonymous when null.
    private async Task<HttpResponseMessage> GetOwnAsync(DataExportPackageId id, PlatformActorId? actor)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/me/privacy/export/{id.Value}/download");
        if (actor is { } signedIn)
            request.Headers.Add(DataExportActorAuthHandler.ActorHeader, signedIn.Value.ToString());

        var response = await _client.SendAsync(request);
        await response.Content.LoadIntoBufferAsync();
        return response;
    }

    [Fact]
    public async Task ThePersonWhoAsked_TakesTheArchiveInTheApp_WithNoToken_AndThatDeliversIt()
    {
        var actor = PlatformActorId.New();
        var (id, _) = Seed(TimeProvider.System.GetUtcNow(), actor);

        var response = await GetOwnAsync(id, actor);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Archive, await response.Content.ReadAsByteArrayAsync());
        var package = (await _packages.FindByIdAsync(id, CancellationToken.None))!;
        Assert.Equal(DataExportPackageStatus.Delivered, package.Status);
        Assert.Equal(0, package.DeliveryLink!.Value.UseCount);
    }

    [Fact]
    public async Task AnotherSignedInPerson_Gets404_AndDeliversNothing()
    {
        var (id, _) = Seed(TimeProvider.System.GetUtcNow(), PlatformActorId.New());

        var response = await GetOwnAsync(id, PlatformActorId.New());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(DataExportPackageStatus.Built, (await _packages.FindByIdAsync(id, CancellationToken.None))!.Status);
    }

    [Fact]
    public async Task NobodySignedIn_GetsNoArchive()
    {
        var actor = PlatformActorId.New();
        var (id, _) = Seed(TimeProvider.System.GetUtcNow(), actor);

        var response = await GetOwnAsync(id, actor: null);

        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.NotEqual(Archive, await response.Content.ReadAsByteArrayAsync());
        Assert.Equal(DataExportPackageStatus.Built, (await _packages.FindByIdAsync(id, CancellationToken.None))!.Status);
    }

    [Fact]
    public async Task ThePersonWhoAsked_AfterTheWindow_Gets404()
    {
        var actor = PlatformActorId.New();
        var (id, _) = Seed(TimeProvider.System.GetUtcNow() - DataExportDeliveryLink.Lifetime - TimeSpan.FromMinutes(1), actor);

        Assert.Equal(HttpStatusCode.NotFound, (await GetOwnAsync(id, actor)).StatusCode);
    }

    [Fact]
    public async Task TheHolderOfTheToken_GetsTheArchive_WithoutSigningIn()
    {
        var (id, token) = Seed(DateTimeOffset.UtcNow);

        var response = await GetDownloadAsync(id, token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/zip", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Archive, await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task AnExpiredLink_Gets404()
    {
        // Issued long enough ago that the ruled seven-day window has closed.
        var (id, token) = Seed(DateTimeOffset.UtcNow.AddDays(-30));

        Assert.Equal(HttpStatusCode.NotFound, (await GetDownloadAsync(id, token)).StatusCode);
    }

    [Fact]
    public async Task AnExhaustedLink_Gets404_AfterTheBudgetIsSpent()
    {
        var (id, token) = Seed(DateTimeOffset.UtcNow);

        for (var use = 1; use <= DataExportDeliveryLink.UseBudget; use++)
            Assert.Equal(HttpStatusCode.OK, (await GetDownloadAsync(id, token)).StatusCode);

        // The budget is a budget, not a suggestion: the same token, still inside its window, stops working.
        Assert.Equal(HttpStatusCode.NotFound, (await GetDownloadAsync(id, token)).StatusCode);
    }

    [Fact]
    public async Task AWrongToken_Gets404_AndSpendsNothing()
    {
        var (id, token) = Seed(DateTimeOffset.UtcNow);

        Assert.Equal(HttpStatusCode.NotFound, (await GetDownloadAsync(id, DataExportLinkToken.Generate())).StatusCode);

        // The real holder is unaffected — a guesser must not be able to burn somebody else's budget.
        Assert.Equal(HttpStatusCode.OK, (await GetDownloadAsync(id, token)).StatusCode);
    }

    [Fact]
    public async Task NoTokenAtAll_Gets404() =>
        Assert.Equal(HttpStatusCode.NotFound, (await GetLandingAsync(Seed(DateTimeOffset.UtcNow).Id, token: null)).StatusCode);

    [Fact]
    public async Task AnUnknownPackage_Gets404_TheSameWayAWrongTokenDoes() =>
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await GetDownloadAsync(DataExportPackageId.New(), DataExportLinkToken.Generate())).StatusCode);

    // The store lost the object the link verifies against. A 404 rather than a 500: the person is told the
    // same thing either way, and the operator learns it from the warning the endpoint logs.
    [Fact]
    public async Task AVerifiedLinkOverAMissingArchive_Gets404()
    {
        var (id, token) = Seed(DateTimeOffset.UtcNow);
        _store.Clear();

        Assert.Equal(HttpStatusCode.NotFound, (await GetDownloadAsync(id, token)).StatusCode);
    }

    // #6165 — the bug itself: a mail gateway's link-scanner prefetches the landing URL from the rendered
    // email as a bare GET. The old single-hop endpoint spent a real use on that fetch, so the recipient's
    // own first click could already find the link exhausted. The landing page must never touch the
    // aggregate, so any number of prefetches leave the download route's own budget untouched.
    [Fact]
    public async Task PrefetchingTheLandingPage_SpendsNothing_EvenRepeatedly()
    {
        var (id, token) = Seed(DateTimeOffset.UtcNow);

        for (var prefetch = 0; prefetch < 10; prefetch++)
        {
            var landing = await GetLandingAsync(id, token);
            Assert.Equal(HttpStatusCode.OK, landing.StatusCode);
            Assert.Equal("text/html", landing.Content.Headers.ContentType?.MediaType);
        }

        // The full budget is still there for the person's actual click.
        for (var use = 1; use <= DataExportDeliveryLink.UseBudget; use++)
            Assert.Equal(HttpStatusCode.OK, (await GetDownloadAsync(id, token)).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await GetDownloadAsync(id, token)).StatusCode);
    }

    // The landing page's own job is only to route to /download — it renders even for a token that will
    // turn out wrong, since the aggregate never sees it at this stage. Flatness lives at /download.
    [Fact]
    public async Task TheLandingPage_RendersEvenForAWrongToken_BecauseItNeverAsksTheAggregate()
    {
        var id = Seed(DateTimeOffset.UtcNow).Id;

        var landing = await GetLandingAsync(id, DataExportLinkToken.Generate());

        Assert.Equal(HttpStatusCode.OK, landing.StatusCode);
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

            // #12191 — a request carrying the actor header is signed in as that actor; every other stays anonymous.
            services.AddAuthentication(DataExportActorAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, DataExportActorAuthHandler>(DataExportActorAuthHandler.SchemeName, _ => { });
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultAuthenticateScheme = DataExportActorAuthHandler.SchemeName;
                options.DefaultScheme = DataExportActorAuthHandler.SchemeName;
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

// #12191 — signs a request in as the actor its header names, with the claim the app reads; no header, no sign-in.
internal sealed class DataExportActorAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "DataExportActorTest";
    public const string ActorHeader = "X-Test-Actor";

    public DataExportActorAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(ActorHeader, out var actor))
            return Task.FromResult(AuthenticateResult.NoResult());

        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim("platform_actor_id", actor.ToString())], SchemeName));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
    }
}
