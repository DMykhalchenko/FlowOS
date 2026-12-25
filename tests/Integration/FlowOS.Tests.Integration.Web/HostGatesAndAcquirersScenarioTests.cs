// SPDX-License-Identifier: Apache-2.0
using FlowOS.Tests.TestKit;
using FlowOS.Web.Seeding;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// FlowOS#11012/#11046/#11183 — the state «host-gates-and-acquirers» on a real host and a real Postgres: one space whose booking gate is closed, one with two online acquirers and a connected bot,
// one student a client of both. Run twice, the second run changes nothing. One fact (the host boot is minutes).
[Trait("Category", "RequiresContainer")]
[Collection(MockupsSeedCollection.Name)]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class HostGatesAndAcquirersScenarioTests : IAsyncLifetime
{
    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_gates_seed_" + Guid.NewGuid().ToString("N");
    private readonly Dictionary<string, string?> _savedEnvironment = [];

    private MockupsWebFactory _factory = default!;
    private string _connectionString = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        _connectionString = _postgres.GetConnectionString(_databaseName);

        SetEnvironment("FLOWOS_APPLY_MIGRATIONS", "true");
        SetEnvironment("Media__Filesystem__RootPath", Path.Combine(Path.GetTempPath(), "flowos-gates-seed-media", Guid.NewGuid().ToString("N")));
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
    public async Task Seed_ClosesOneGate_ConnectsTwoAcquirersAndABot_AndRunningItAgainChangesNothing()
    {
        await SeedAsync();

        Assert.Equal(1, await CountAsync($"platform.tenants where slug = '{DemoHostGatesAndAcquirersScenario.GateTenantSlug}' and booking_opens_at_utc > now()"));
        Assert.Equal(1, await CountAsync($"platform.tenants where slug = '{DemoHostGatesAndAcquirersScenario.AcquirersTenantSlug}' and booking_opens_at_utc is null"));

        // The two acquirers are LiqPay and monobank, both Connected, on the open space and on no other.
        var liqPay = (int)FlowOS.Modules.Payments.Domain.ValueObjects.PaymentProvider.LiqPay;
        var monobank = (int)FlowOS.Modules.Payments.Domain.ValueObjects.PaymentProvider.Monobank;
        var connected = (int)FlowOS.Modules.Payments.Domain.Aggregates.PaymentProviderConnectionStatus.Connected;
        Assert.Equal(2, await CountAsync(
            "payments.payment_provider_connections c join platform.tenants t on t.id = c.owner_id "
            + $"where t.slug = '{DemoHostGatesAndAcquirersScenario.AcquirersTenantSlug}' and c.status = {connected} and c.provider in ({liqPay}, {monobank})"));

        Assert.Equal(1, await CountAsync(
            "telegram.telegram_bot_configs b join platform.tenants t on t.id = b.tenant_id "
            + $"where t.slug = '{DemoHostGatesAndAcquirersScenario.AcquirersTenantSlug}' and b.is_enabled"));

        var before = await SnapshotAsync();
        await SeedAsync();
        Assert.Equal(before, await SnapshotAsync());
    }

    private async Task SeedAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await new DemoHostGatesAndAcquirersScenario().SeedAsync(scope.ServiceProvider, CancellationToken.None);
    }

    private async Task<string> SnapshotAsync()
    {
        string[] tables = ["platform.tenants", "scheduling.schedule_slots", "payments.payment_provider_connections", "telegram.telegram_bot_configs", "crm.clients"];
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
