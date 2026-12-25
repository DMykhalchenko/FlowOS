using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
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

/// <summary>
/// #3787 — POST /schedule's <c>CreateSlotRequest</c> had no <c>OpenForBooking</c> field, so the flag was
/// never threaded into <c>CreateScheduleSlotCommand</c>, and the command's own default (<c>true</c>,
/// #3659) was all this HTTP surface could ever produce — the capability to create a Draft through it,
/// present before #3784, was silently gone. Zero test coverage of this endpoint's created-slot status
/// existed either before or after #3784 (per the bug report), which is why nothing caught it.
///
/// <para>Container-backed (real Postgres, not InMemory): <c>ScheduleSlot.TimeRange</c> is an EF
/// <c>ComplexProperty</c>, and <c>SlotAvailabilityGuard</c>'s overlap query filters on its members —
/// the InMemory provider cannot translate that member access, so this endpoint's real create path can
/// only be exercised against a relational provider.</para>
///
/// <para>Asserts the PERSISTED status, not just the HTTP response shape — a regression that dropped the
/// flag again would still return 201 with a plausible-looking body.</para>
/// </summary>
[Trait("Category", "RequiresContainer")]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class ScheduleCreateEndpointTests : IAsyncLifetime
{
    private static readonly TenantId Tenant = new(Guid.Parse("33333333-3333-3333-3333-333333333333"));

    // #4236 — was its own dedicated PostgreSqlContainer ("flowos_schedule_create_test"), held as a
    // private field so xUnit re-created it for EACH of this class's [Fact]s. SharedPostgresContainer's
    // .WithReuse(true) collapses this to the SAME physical container every other integration-test
    // project asks for; a fresh GUID-suffixed database on it keeps every fact exactly as isolated as its
    // own dedicated container was.
    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_schedule_create_test_" + Guid.NewGuid().ToString("N");

    private ScheduleCreateWebFactory _factory = default!;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        var connectionString = _postgres.GetConnectionString(_databaseName);

        var options = new DbContextOptionsBuilder<SchedulingDbContext>()
            .UseNpgsql(connectionString).Options;
        await using (var ctx = new SchedulingDbContext(options))
            await ctx.Database.MigrateAsync();

        // Always AFTER the module's own migrations (#2995) — see OutboxSchema's own remarks.
        await OutboxSchema.EnsureCreatedAsync(connectionString);

        _factory = new ScheduleCreateWebFactory(connectionString);
        await SeedDefaultHallAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    [Fact]
    public async Task PostSchedule_WithoutOpenForBooking_DefaultsToOpen()
    {
        using var client = Client();

        var response = await client.PostAsJsonAsync("/schedule", NewSlotBody());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var status = await ReadPersistedStatusAsync(response);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, status);
    }

    [Fact]
    public async Task PostSchedule_WithOpenForBookingFalse_StaysDraft()
    {
        using var client = Client();

        var response = await client.PostAsJsonAsync("/schedule", NewSlotBody(openForBooking: false));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var status = await ReadPersistedStatusAsync(response);
        Assert.Equal(ScheduleSlotStatus.Draft, status);
    }

    private static object NewSlotBody(bool? openForBooking = null)
    {
        var start = DateTimeOffset.UtcNow.AddDays(1);
        return openForBooking is { } flag
            ? new
            {
                Title = "Morning Flow",
                StartUtc = start,
                EndUtc = start.AddHours(1),
                Capacity = 10,
                Discipline = "Hatha",
                OpenForBooking = flag,
            }
            : new
            {
                Title = "Morning Flow",
                StartUtc = start,
                EndUtc = start.AddHours(1),
                Capacity = 10,
                Discipline = "Hatha",
            };
    }

    private async Task<ScheduleSlotStatus> ReadPersistedStatusAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var id = body.GetProperty("id").GetGuid();

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        var slot = await db.ScheduleSlots.SingleAsync(s => s.Id == new ScheduleSlotId(id));
        return slot.Status;
    }

    private async Task SeedDefaultHallAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        db.Halls.Add(Hall.Create(Tenant, "Default Studio Space", 100));
        await db.SaveChangesAsync();
    }

    private HttpClient Client() =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
}

// Every module but Scheduling gets a parseable (never-connected) connection string so Program can
// construct their DbContexts at startup — POST /schedule touches none of them.
internal class ScheduleCreateWebFactory : WebApplicationFactory<Program>
{
    private readonly string _schedulingConnectionString;
    private readonly string _dataProtectionKeyDir =
        Path.Combine(Path.GetTempPath(), "flowos-schedule-create-tests", Guid.NewGuid().ToString("N"));

    public ScheduleCreateWebFactory(string schedulingConnectionString)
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

            // TenantSuspensionMiddleware queries ITenantStatusQuery for authenticated requests — a real
            // implementation reads the Platform DbContext, which points at the fake connection string
            // above and would fail before reaching the endpoint under test.
            services.AddScoped<ITenantStatusQuery, ScheduleAlwaysActiveTenantStatusQuery>();

            ConfigureAuthentication(services);
        });
    }

    // Always staff of one fixed tenant here; a suite that needs two studios on one host overrides it (ScheduleCrossTenantEndpointTests).
    protected virtual void ConfigureAuthentication(IServiceCollection services)
    {
        services.AddAuthentication(ScheduleStaffTestAuthHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, ScheduleStaffTestAuthHandler>(ScheduleStaffTestAuthHandler.SchemeName, _ => { });
        services.PostConfigure<AuthenticationOptions>(options =>
        {
            options.DefaultAuthenticateScheme = ScheduleStaffTestAuthHandler.SchemeName;
            options.DefaultChallengeScheme = ScheduleStaffTestAuthHandler.SchemeName;
            options.DefaultScheme = ScheduleStaffTestAuthHandler.SchemeName;
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_dataProtectionKeyDir))
            Directory.Delete(_dataProtectionKeyDir, recursive: true);
    }
}

// Always authenticates as staff (Host role) for a fixed tenant — this suite tests the create-slot
// mapping, not the authorization gate (already covered elsewhere), so every request just needs to reach
// the handler.
internal sealed class ScheduleStaffTestAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "ScheduleStaffTest";

    public ScheduleStaffTestAuthHandler(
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
            new(ClaimTypes.NameIdentifier, "test-staff"),
            new(ClaimTypes.Role, FlowOS.Modules.Platform.Domain.Identity.FlowOSRoles.Host),
            new("tenant_id", "33333333-3333-3333-3333-333333333333"),
        };

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
    }
}

internal sealed class ScheduleAlwaysActiveTenantStatusQuery : ITenantStatusQuery
{
    public Task<TenantStatus?> GetStatusAsync(TenantId tenantId, CancellationToken cancellationToken)
        => Task.FromResult<TenantStatus?>(TenantStatus.Active);

    public Task<bool> IsBookingOpenAsync(TenantId tenantId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
        => Task.FromResult(true);

    public Task<int> GetCancellationWindowHoursAsync(TenantId tenantId, CancellationToken cancellationToken)
        => Task.FromResult(4);
}
