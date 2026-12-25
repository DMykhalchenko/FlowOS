// SPDX-License-Identifier: Apache-2.0
using FlowOS.Tests.TestKit;
using FlowOS.Web.Seeding;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// FlowOS#11048, layer 4 (D4a) — the state «host-evening-with-a-full-room» seeds, on a real host and a real Postgres, a class of three seats with three confirmed bookings and two people waiting behind it,
// still ahead of the clock. Run twice, the second run changes nothing. One fact (the host boot is minutes).
[Trait("Category", "RequiresContainer")]
[Collection(MockupsSeedCollection.Name)]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class HostFullRoomScenarioTests : IAsyncLifetime
{
    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_fullroom_seed_" + Guid.NewGuid().ToString("N");
    private readonly Dictionary<string, string?> _savedEnvironment = [];

    private MockupsWebFactory _factory = default!;
    private string _connectionString = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        _connectionString = _postgres.GetConnectionString(_databaseName);

        SetEnvironment("FLOWOS_APPLY_MIGRATIONS", "true");
        SetEnvironment("Media__Filesystem__RootPath", Path.Combine(Path.GetTempPath(), "flowos-fullroom-seed-media", Guid.NewGuid().ToString("N")));
        SetEnvironment("ConnectionStrings__Platform", _connectionString);
        SetEnvironment("ConnectionStrings__Integrations", _connectionString);

        _factory = new MockupsWebFactory(_connectionString);
        _ = _factory.Services;
    }

    public async ValueTask DisposeAsync()
    {
        _factory.Dispose();
        foreach (var (name, value) in _savedEnvironment)
            Environment.SetEnvironmentVariable(name, value);
        await _postgres.DisposeAsync();
    }

    [Fact]
    public async Task Seed_MakesAClassBookedToCapacityWithAWaitlist_AheadOfTheClock_AndRunningItAgainChangesNothing()
    {
        await SeedAsync();

        // The class is ahead of the clock, with the seats the state says.
        Assert.Equal(1, await CountAsync($"scheduling.schedule_slots s join platform.tenants t on t.id = s.tenant_id where t.slug = '{DemoHostFullRoomScenario.TenantSlug}' and s.capacity = {DemoHostFullRoomScenario.Capacity} and s.start_utc > now()"));

        // Three seats, three people in them; nobody else can book it.
        Assert.Equal(DemoHostFullRoomScenario.Capacity, await CountAsync(
            "booking.bookings b join platform.tenants t on t.id = b.tenant_id "
            + $"where t.slug = '{DemoHostFullRoomScenario.TenantSlug}'"));
        // WaitlistStatus: Queued = 0 — two people behind the full class.
        Assert.Equal(DemoHostFullRoomScenario.Waiting, await CountAsync(
            "booking.waitlist_entries w join platform.tenants t on t.id = w.tenant_id "
            + $"where t.slug = '{DemoHostFullRoomScenario.TenantSlug}' and w.status = 0"));

        var before = await SnapshotAsync();
        await SeedAsync();
        Assert.Equal(before, await SnapshotAsync());
    }

    private async Task SeedAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await new DemoHostFullRoomScenario().SeedAsync(scope.ServiceProvider, CancellationToken.None);
    }

    private async Task<string> SnapshotAsync()
    {
        string[] tables = ["platform.tenants", "scheduling.schedule_slots", "booking.bookings", "booking.waitlist_entries", "crm.clients"];
        var counts = new List<string>();
        foreach (var table in tables)
            counts.Add($"{table}={await CountAsync(table)}");
        return string.Join(';', counts);
    }

    private async Task<long> CountAsync(string fromClause)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"select count(*) from {fromClause}", connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private void SetEnvironment(string name, string value)
    {
        _savedEnvironment[name] = Environment.GetEnvironmentVariable(name);
        Environment.SetEnvironmentVariable(name, value);
    }
}
