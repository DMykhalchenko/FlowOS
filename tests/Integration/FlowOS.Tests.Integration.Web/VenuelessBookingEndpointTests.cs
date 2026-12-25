// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #5200 review: VenuelessBookingEndpoints' 422 tenant-guard (`slot.TenantId is not null` →
// UnprocessableEntity("booking.not_a_venueless_slot")) had zero test coverage — it is the ONE thing
// standing between a tenant-scoped slot and CreateForVenuelessEvent, which knows nothing about tenant
// suspension, the booking-acceptance gate, trial eligibility or memberships (see the endpoint's own
// comment). A regression here would silently skip every one of them for a real studio's class.
//
// Container-backed for the same reason ScheduleCreateEndpointTests is: seeding a real, bookable
// tenant-scoped ScheduleSlot needs the real Scheduling schema. Booking is never reached on this path —
// the guard returns before either the instructor check or the booking handler run — so it gets the
// same fake connection string every OTHER module does in ScheduleCreateWebFactory's pattern.
[Trait("Category", "RequiresContainer")]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class VenuelessBookingEndpointTests : IAsyncLifetime
{
    private static readonly TenantId Tenant = new(Guid.Parse("44444444-4444-4444-4444-444444444444"));

    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_venueless_booking_test_" + Guid.NewGuid().ToString("N");

    private VenuelessBookingWebFactory _factory = default!;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        var connectionString = _postgres.GetConnectionString(_databaseName);

        var options = new DbContextOptionsBuilder<SchedulingDbContext>()
            .UseNpgsql(connectionString).Options;
        await using (var ctx = new SchedulingDbContext(options))
            await ctx.Database.MigrateAsync();

        await OutboxSchema.EnsureCreatedAsync(connectionString);

        _factory = new VenuelessBookingWebFactory(connectionString);
    }

    public async ValueTask DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    [Fact]
    public async Task ATenantScopedSlot_IsRefusedByTheVenuelessDoor_WithoutReachingTheBookingHandler()
    {
        var slotId = await ATenantScopedBookableSlotAsync();
        using var client = Client();

        var response = await client.PostAsJsonAsync($"/venueless-events/{slotId}/book", new { });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ErrorBody>();
        Assert.Equal("booking.not_a_venueless_slot", body!.Error);
    }

    // The control: the same door does not reject a genuinely venue-less (TenantId-null) slot with the
    // TENANT guard's own error. Without this, a guard that rejected EVERY slot — tenant-scoped or not
    // — would still pass the test above. Not asserting overall success: past the guard, the real
    // booking handler needs a live Booking database, which this fixture deliberately does not give it
    // (every other module gets the same fake connection string — see VenuelessBookingWebFactory's own
    // comment; the full booking flow against a real Postgres is ParticipantBooksAVenuelessEventScenario's
    // job). Whatever comes back downstream of the guard is out of scope for what this test proves.
    [Fact]
    public async Task AVenuelessSlot_IsNotRefusedByTheTenantGuard()
    {
        var slotId = await AVenuelessBookableSlotAsync();
        using var client = Client();

        var response = await client.PostAsJsonAsync($"/venueless-events/{slotId}/book", new { });

        if (response.StatusCode == HttpStatusCode.UnprocessableEntity)
        {
            var body = await response.Content.ReadFromJsonAsync<ErrorBody>();
            Assert.NotEqual("booking.not_a_venueless_slot", body!.Error);
        }
    }

    private async Task<Guid> ATenantScopedBookableSlotAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();

        var hall = Hall.Create(Tenant, "Studio Space", 100);
        db.Halls.Add(hall);
        await db.SaveChangesAsync();

        var start = DateTimeOffset.UtcNow.AddDays(1);
        var slot = ScheduleSlot.Create(
            Tenant, "Tenant Yoga Class", new TimeRange(start, start.AddHours(1)),
            capacity: 5, discipline: "hatha-yoga", hall.Id);
        slot.OpenBooking();

        var slots = new ScheduleSlotRepository(db);
        await slots.AddAsync(slot, CancellationToken.None);
        await slots.SaveChangesAsync(CancellationToken.None);

        return slot.Id.Value;
    }

    private async Task<Guid> AVenuelessBookableSlotAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();

        var start = DateTimeOffset.UtcNow.AddDays(1);
        var slot = ScheduleSlot.Create(
            tenantId: null, "Venueless Yoga", new TimeRange(start, start.AddHours(1)),
            capacity: 5, discipline: "hatha-yoga", hallId: null, location: "Park",
            ownedBy: FlowOS.Modules.Scheduling.Domain.ValueObjects.SlotOwner.Practitioner(
                new FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId(Guid.NewGuid())));
        slot.OpenBooking();

        var slots = new ScheduleSlotRepository(db);
        await slots.AddAsync(slot, CancellationToken.None);
        await slots.SaveChangesAsync(CancellationToken.None);

        return slot.Id.Value;
    }

    private HttpClient Client() =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private sealed record ErrorBody(string Error);
}

// Every module but Scheduling gets a parseable (never-connected) connection string so Program can
// construct their DbContexts at startup — this door's tenant-guard never reaches Booking, and every
// other module is untouched entirely. Same shape as ScheduleCreateWebFactory.
internal sealed class VenuelessBookingWebFactory : WebApplicationFactory<Program>
{
    private readonly string _schedulingConnectionString;
    private readonly string _dataProtectionKeyDir =
        Path.Combine(Path.GetTempPath(), "flowos-venueless-booking-tests", Guid.NewGuid().ToString("N"));

    public VenuelessBookingWebFactory(string schedulingConnectionString)
    {
        _schedulingConnectionString = schedulingConnectionString;
    }

    private const string FakeConn = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Platform"] = FakeConn,
            ["ConnectionStrings:Attendance"] = FakeConn,
            ["ConnectionStrings:Booking"] = FakeConn,
            ["ConnectionStrings:CRM"] = FakeConn,
            ["ConnectionStrings:ContentHub"] = FakeConn,
            ["ConnectionStrings:Gamification"] = FakeConn,
            ["ConnectionStrings:Integrations"] = FakeConn,
            ["ConnectionStrings:LearningPaths"] = FakeConn,
            ["ConnectionStrings:Memberships"] = FakeConn,
            ["ConnectionStrings:Notifications"] = FakeConn,
            ["ConnectionStrings:Payments"] = FakeConn,
            ["ConnectionStrings:Scheduling"] = _schedulingConnectionString,
            ["ConnectionStrings:Shop"] = FakeConn,
            ["ConnectionStrings:Telegram"] = FakeConn,
        }));

        builder.ConfigureTestServices(services =>
        {
            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(_dataProtectionKeyDir))
                .SetApplicationName("FlowOS");

            services.RemoveAll<DbContextOptions<SchedulingDbContext>>();
            services.AddDbContext<SchedulingDbContext>(o => o.UseNpgsql(_schedulingConnectionString));

            services.AddAuthentication(VenuelessBookerTestAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, VenuelessBookerTestAuthHandler>(
                    VenuelessBookerTestAuthHandler.SchemeName, _ => { });
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultAuthenticateScheme = VenuelessBookerTestAuthHandler.SchemeName;
                options.DefaultChallengeScheme = VenuelessBookerTestAuthHandler.SchemeName;
                options.DefaultScheme = VenuelessBookerTestAuthHandler.SchemeName;
            });
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_dataProtectionKeyDir))
            Directory.Delete(_dataProtectionKeyDir, recursive: true);
    }
}

// Authenticates as a plain participant carrying their own platform_actor_id — this suite tests the
// tenant-guard, not the [RequireAuthorization()] gate itself (an unauthenticated request is refused
// before reaching the handler at all, which is not this door's own logic to verify).
internal sealed class VenuelessBookerTestAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "VenuelessBookerTest";

    public VenuelessBookerTestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, "test-participant"),
            new("platform_actor_id", Guid.NewGuid().ToString()),
        };

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
    }
}
