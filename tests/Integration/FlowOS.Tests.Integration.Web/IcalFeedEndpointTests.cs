// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Feeds;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.Feeds;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// TRC-ICAL-FEED-001 (#4405) — covers the DoD bullet verbatim: practitioner token, studio token, 404,
// 503, and truncation. The token-not-found paths below never reach Scheduling, so they run on plain EF
// InMemory (Platform/Integrations/Practitioner); the paths that render a session (IcalFeedContainerTests)
// need real Postgres for Scheduling — see that class's own remarks.
public sealed class IcalFeedEndpointTests(IcalFeedWebFactory factory) : IClassFixture<IcalFeedWebFactory>
{
    private readonly IcalFeedWebFactory _factory = factory;


    [Fact]
    public async Task UnknownToken_Returns404()
    {
        using var client = _factory.CreateClient();
        var response = await client.GetAsync($"/feeds/ical/{FeedTokenGenerator.Generate().Value}.ics");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task DisabledToken_Returns404()
    {
        var tenantId = TenantId.New();
        var tokenValue = FeedTokenGenerator.Generate();

        using (var scope = _factory.Services.CreateScope())
        {
            var tenantRepository = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
            await tenantRepository.AddAsync(
                Tenant.Create(tenantId, "Studio Disabled", "disabled-" + Guid.NewGuid().ToString("N")[..8]),
                CancellationToken.None);

            var integrationsDb = scope.ServiceProvider.GetRequiredService<IntegrationsDbContext>();
            var token = TenantFeedToken.Issue(tenantId, FeedKind.PublicCalendar, tokenValue, DateTimeOffset.UtcNow);
            token.Disable(DateTimeOffset.UtcNow);
            integrationsDb.TenantFeedTokens.Add(token);
            await integrationsDb.SaveChangesAsync();
        }

        using var client = _factory.CreateClient();
        var response = await client.GetAsync($"/feeds/ical/{tokenValue.Value}.ics");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task MalformedToken_Returns404()
    {
        using var client = _factory.CreateClient();
        var response = await client.GetAsync("/feeds/ical/not-a-valid-token.ics");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}

// A separate factory: Scheduling is deliberately left on the unreachable fake Postgres connection
// string (not swapped to in-memory) so GetPublishedSessionsForFeedHandler's query fails at runtime —
// the only realistic way to exercise the "session store unavailable" path without a real outage.
public sealed class IcalFeedEndpoint503Tests : IDisposable
{
    private readonly IcalFeedWebFactory _factory = new(swapScheduling: false);

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task SessionStoreUnavailable_Returns503()
    {
        var tenantId = TenantId.New();
        var tokenValue = FeedTokenGenerator.Generate();

        using (var scope = _factory.Services.CreateScope())
        {
            var tenantRepository = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
            await tenantRepository.AddAsync(
                Tenant.Create(tenantId, "Unreachable Studio", "unreachable-" + Guid.NewGuid().ToString("N")[..8]),
                CancellationToken.None);

            var integrationsDb = scope.ServiceProvider.GetRequiredService<IntegrationsDbContext>();
            integrationsDb.TenantFeedTokens.Add(TenantFeedToken.Issue(tenantId, FeedKind.PublicCalendar, tokenValue, DateTimeOffset.UtcNow));
            await integrationsDb.SaveChangesAsync();
        }

        using var client = _factory.CreateClient();
        var response = await client.GetAsync($"/feeds/ical/{tokenValue.Value}.ics");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }
}

// TRC-ICAL-FEED-001 (#4405) — container-backed (real Postgres, not InMemory): ScheduleSlot.TimeRange is
// an EF ComplexProperty, and GetPublishedSessionsForFeedHandler's window filter queries its members
// (`s.TimeRange.StartUtc >= from`) — the InMemory provider cannot translate that member access
// ("Translation of member 'TimeRange' ... failed", verified live against this exact query), so a path
// that actually renders a session can only be exercised against a relational provider. Same shape as
// ScheduleCreateEndpointTests' own remarks on the same aggregate.
[Trait("Category", "RequiresContainer")]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class IcalFeedContainerTests : IAsyncLifetime
{
    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_ical_feed_test_" + Guid.NewGuid().ToString("N");

    private IcalFeedWebFactory _factory = default!;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        var connectionString = _postgres.GetConnectionString(_databaseName);

        var options = new DbContextOptionsBuilder<SchedulingDbContext>().UseNpgsql(connectionString).Options;
        await using (var ctx = new SchedulingDbContext(options))
            await ctx.Database.MigrateAsync();

        // Always AFTER the module's own migrations (#2995) — see OutboxSchema's own remarks.
        await OutboxSchema.EnsureCreatedAsync(connectionString);

        _factory = new IcalFeedWebFactory(schedulingConnectionString: connectionString);
    }

    public async ValueTask DisposeAsync()
    {
        _factory.Dispose();
        await _postgres.DisposeAsync();
    }

    [Fact]
    public async Task StudioToken_ReturnsIcs_WithPublishedSessionOnly()
    {
        var tenantId = TenantId.New();
        var tokenValue = FeedTokenGenerator.Generate();
        var hallId = HallId.New();

        using (var scope = _factory.Services.CreateScope())
        {
            var tenantRepository = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
            await tenantRepository.AddAsync(
                Tenant.Create(tenantId, "Studio Syntez", "syntez-" + Guid.NewGuid().ToString("N")[..8]),
                CancellationToken.None);

            var integrationsDb = scope.ServiceProvider.GetRequiredService<IntegrationsDbContext>();
            integrationsDb.TenantFeedTokens.Add(TenantFeedToken.Issue(tenantId, FeedKind.PublicCalendar, tokenValue, DateTimeOffset.UtcNow));
            await integrationsDb.SaveChangesAsync();

            var schedulingDb = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
            schedulingDb.Halls.Add(Hall.Create(tenantId, "Main Hall", 20));

            var included = ScheduleSlot.Create(
                tenantId, "Morning Vinyasa",
                new TimeRange(DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1)),
                10, "Yoga", hallId, description: "A gentle morning flow");
            included.OpenBooking();

            var excluded = ScheduleSlot.Create(
                tenantId, "Private Workshop",
                new TimeRange(DateTimeOffset.UtcNow.AddDays(2), DateTimeOffset.UtcNow.AddDays(2).AddHours(1)),
                10, "Yoga", hallId);
            excluded.OpenBooking();
            excluded.SetIncludeInPublicFeed(false);

            schedulingDb.ScheduleSlots.AddRange(included, excluded);
            await schedulingDb.SaveChangesAsync();
        }

        using var client = _factory.CreateClient();
        var response = await client.GetAsync($"/feeds/ical/{tokenValue.Value}.ics");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/calendar", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("utf-8", response.Content.Headers.ContentType?.CharSet?.Trim('"'));

        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("BEGIN:VCALENDAR", body);
        Assert.Contains("X-WR-CALNAME:Studio Syntez", body);
        Assert.Contains("Morning Vinyasa", body);
        Assert.Contains("A gentle morning flow", body);
        Assert.Contains("STATUS:CONFIRMED", body);
        Assert.DoesNotContain("Private Workshop", body);
    }

    [Fact]
    public async Task PractitionerToken_ReturnsIcs_AcrossActiveCollaborations()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var tokenValue = FeedTokenGenerator.Generate();
        var hallId = HallId.New();

        using (var scope = _factory.Services.CreateScope())
        {
            var practitionerDb = scope.ServiceProvider.GetRequiredService<PractitionerDbContext>();
            var profile = PractitionerProfile.Create(actorId, "Olena Koval");
            practitionerDb.PractitionerProfiles.Add(profile);

            var collaboration = StudioCollaboration.Invite(tenantId, actorId, profile.Id, CollaborationParty.Studio(tenantId));
            collaboration.Accept(CollaborationParty.Practitioner(actorId));
            practitionerDb.StudioCollaborations.Add(collaboration);

            practitionerDb.PractitionerFeedTokens.Add(
                PractitionerFeedToken.Issue(actorId, FeedKind.PublicCalendar, tokenValue, DateTimeOffset.UtcNow));
            await practitionerDb.SaveChangesAsync();

            var schedulingDb = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
            schedulingDb.Halls.Add(Hall.Create(tenantId, "Studio A", 15));

            var slot = ScheduleSlot.Create(
                tenantId, "Evening Practice",
                new TimeRange(DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1)),
                10, "Yoga", hallId);
            slot.OpenBooking();
            schedulingDb.ScheduleSlots.Add(slot);
            await schedulingDb.SaveChangesAsync();
        }

        using var client = _factory.CreateClient();
        var response = await client.GetAsync($"/feeds/ical/{tokenValue.Value}.ics");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("X-WR-CALNAME:Olena Koval", body);
        Assert.Contains("Evening Practice", body);
    }

    // ical-feed-blueprint.md "Error and degraded-state handling": truncate to 500, newest-first, within
    // the [now-7d, now+90d] window — GetPublishedSessionsForFeedHandler owns the cap (#4403); this
    // asserts the endpoint carries it through end to end rather than re-deriving the number.
    [Fact]
    public async Task Truncates_To500Sessions_NewestFirst()
    {
        var tenantId = TenantId.New();
        var tokenValue = FeedTokenGenerator.Generate();
        var hallId = HallId.New();

        using (var scope = _factory.Services.CreateScope())
        {
            var tenantRepository = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
            await tenantRepository.AddAsync(
                Tenant.Create(tenantId, "Big Studio", "big-" + Guid.NewGuid().ToString("N")[..8]),
                CancellationToken.None);

            var integrationsDb = scope.ServiceProvider.GetRequiredService<IntegrationsDbContext>();
            integrationsDb.TenantFeedTokens.Add(TenantFeedToken.Issue(tenantId, FeedKind.PublicCalendar, tokenValue, DateTimeOffset.UtcNow));
            await integrationsDb.SaveChangesAsync();

            var schedulingDb = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
            schedulingDb.Halls.Add(Hall.Create(tenantId, "Hall", 20));

            for (var i = 0; i < 501; i++)
            {
                var start = DateTimeOffset.UtcNow.AddHours(i + 1);
                var slot = ScheduleSlot.Create(
                    tenantId, $"Class {i}", new TimeRange(start, start.AddHours(1)),
                    10, "Yoga", hallId);
                slot.OpenBooking();
                schedulingDb.ScheduleSlots.Add(slot);
            }

            await schedulingDb.SaveChangesAsync();
        }

        using var client = _factory.CreateClient();
        var response = await client.GetAsync($"/feeds/ical/{tokenValue.Value}.ics");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        var eventCount = body.Split("BEGIN:VEVENT").Length - 1;
        Assert.Equal(500, eventCount);
        // Newest-first truncation keeps the LAST 500 of the 501 seeded (Class 1..Class 500), dropping
        // the earliest (Class 0).
        Assert.DoesNotContain("Class 0\r\n", body);
        Assert.Contains("Class 500\r\n", body);
    }
}

// EF Core's InMemory provider cannot materialise Tenant.Coordinates (a nullable ComplexProperty,
// GeoCoordinates?) at all — populated or not, a query through it throws inside the InMemory shaper
// ("Property: Tenant.Coordinates#GeoCoordinates.Latitude ... Required"), a provider limitation unrelated
// to the endpoint under test (Postgres has no trouble with the same mapping). Swapped in for
// ITenantRepository so these tests never route a Tenant read through EF InMemory at all.
internal sealed class FakeTenantRepository : ITenantRepository
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, Tenant> _tenants = new();

    public Task<Tenant?> FindAsync(TenantId id, CancellationToken cancellationToken)
        => Task.FromResult(_tenants.GetValueOrDefault(id.Value));

    public Task<Tenant?> FindBySlugAsync(string slug, CancellationToken cancellationToken)
        => Task.FromResult(_tenants.Values.FirstOrDefault(t => t.Slug == slug));

    public Task<(IReadOnlyList<Tenant> Items, int TotalCount)> ListActiveAsync(
        int skip, int take, CancellationToken cancellationToken, string? addressLocality = null)
        => Task.FromResult(((IReadOnlyList<Tenant>)[], 0));

    public Task<IReadOnlyList<Tenant>> ListActiveWithCoordinatesAsync(CancellationToken cancellationToken)
        => Task.FromResult((IReadOnlyList<Tenant>)[]);

    public Task AddAsync(Tenant tenant, CancellationToken cancellationToken)
    {
        _tenants[tenant.Id.Value] = tenant;
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

public sealed class IcalFeedWebFactory : WebApplicationFactory<Program>
{
    private readonly string _keyRoot =
        Path.Combine(Path.GetTempPath(), "flowos-ical-feed-tests", Guid.NewGuid().ToString("N"));

    private readonly string _dbSuffix = Guid.NewGuid().ToString("N");
    private readonly bool _swapScheduling;
    private readonly string? _schedulingConnectionString;

    // swapScheduling: true (default) swaps Scheduling to in-memory too — fine for tests that never
    // render a session (404/malformed-token paths). false leaves it on the unreachable fake connection
    // string, for the 503 path. schedulingConnectionString: a real Postgres database — for tests that
    // DO render a session (see IcalFeedContainerTests' remarks on why InMemory cannot do this).
    // xUnit builds a class fixture through a PUBLIC parameterless constructor and refuses a type that
    // has any other public one — hence the default case is public and the switches stay internal (#5256).
    public IcalFeedWebFactory() : this(swapScheduling: true, schedulingConnectionString: null) { }

    internal IcalFeedWebFactory(bool swapScheduling = true, string? schedulingConnectionString = null)
    {
        _swapScheduling = swapScheduling;
        _schedulingConnectionString = schedulingConnectionString;
    }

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

        if (_schedulingConnectionString is not null)
        {
            var overrides = new Dictionary<string, string?>(FakeConnectionStrings)
            {
                ["ConnectionStrings:Scheduling"] = _schedulingConnectionString,
            };
            builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(overrides));
        }
        else
        {
            builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(FakeConnectionStrings));
        }

        builder.ConfigureTestServices(services =>
        {
            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(_keyRoot, "dp-keys")))
                .SetApplicationName("FlowOS");

            var inMemoryProvider = new ServiceCollection()
                .AddEntityFrameworkInMemoryDatabase()
                .BuildServiceProvider();

            SwapToInMemory<PlatformDbContext>(services, inMemoryProvider, "platform-" + _dbSuffix);
            SwapToInMemory<IntegrationsDbContext>(services, inMemoryProvider, "integrations-" + _dbSuffix);
            SwapToInMemory<PractitionerDbContext>(services, inMemoryProvider, "practitioner-" + _dbSuffix);
            services.AddSingleton<ITenantRepository, FakeTenantRepository>();

            if (_schedulingConnectionString is not null)
            {
                services.RemoveAll<DbContextOptions<SchedulingDbContext>>();
                services.AddDbContext<SchedulingDbContext>(o => o.UseNpgsql(_schedulingConnectionString));
            }
            else if (_swapScheduling)
            {
                SwapToInMemory<SchedulingDbContext>(services, inMemoryProvider, "scheduling-" + _dbSuffix);
            }
        });
    }

    private static void SwapToInMemory<TContext>(
        IServiceCollection services, IServiceProvider inMemoryProvider, string dbName)
        where TContext : DbContext
    {
        var descriptors = services
            .Where(d => d.ServiceType == typeof(TContext)
                        || (d.ServiceType.IsGenericType
                            && d.ServiceType.GetGenericArguments() is [var arg]
                            && arg == typeof(TContext)))
            .ToList();
        foreach (var descriptor in descriptors)
            services.Remove(descriptor);

        services.AddDbContext<TContext>(options => options
            .UseInMemoryDatabase(dbName)
            .UseInternalServiceProvider(inMemoryProvider));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_keyRoot))
            Directory.Delete(_keyRoot, recursive: true);
    }
}
