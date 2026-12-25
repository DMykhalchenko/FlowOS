// SPDX-License-Identifier: Apache-2.0
using FlowOS.Tests.TestKit;
using FlowOS.Web.Seeding;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// FlowOS#11048, layer 4 (D4a) — the state «host-debts-and-refunds» seeds, on a real host and a real Postgres, what a studio is owed and owes back, through the real shop and payments path: four shop orders,
// two of them paid in cash, one of those refunded and one cancelled so its payment is RefundOwed. The outbox is delivered by the seed itself (the Payments order is made from the event). Run twice, the second
// run changes nothing. One fact (the host boot is minutes).
[Trait("Category", "RequiresContainer")]
[Collection(MockupsSeedCollection.Name)]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class HostDebtsAndRefundsScenarioTests : IAsyncLifetime
{
    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_debts_seed_" + Guid.NewGuid().ToString("N");
    private readonly Dictionary<string, string?> _savedEnvironment = [];

    private MockupsWebFactory _factory = default!;
    private string _connectionString = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        _connectionString = _postgres.GetConnectionString(_databaseName);

        SetEnvironment("FLOWOS_APPLY_MIGRATIONS", "true");
        SetEnvironment("Media__Filesystem__RootPath", Path.Combine(Path.GetTempPath(), "flowos-debts-seed-media", Guid.NewGuid().ToString("N")));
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
    public async Task Seed_LeavesTwoUnpaidOrders_OneRefunded_AndOneRefundOwed_AndRunningItAgainChangesNothing()
    {
        await SeedAsync();

        const string slug = DemoHostDebtsAndRefundsScenario.TenantSlug;
        Assert.Equal(4, await CountAsync($"shop.orders o join platform.tenants t on t.id = o.tenant_id where t.slug = '{slug}'"));

        // PaymentStatus is persisted by ordinal; read the names the enum gives instead of repeating numbers here.
        var refundOwed = (int)FlowOS.Modules.Payments.Domain.Aggregates.PaymentStatus.RefundOwed;
        var refunded = (int)FlowOS.Modules.Payments.Domain.Aggregates.PaymentStatus.Refunded;
        Assert.Equal(1, await CountAsync($"payments.payments p join platform.tenants t on t.id = p.tenant_id where t.slug = '{slug}' and p.status = {refundOwed}"));
        Assert.True(await CountAsync($"payments.payments p join platform.tenants t on t.id = p.tenant_id where t.slug = '{slug}' and p.status = {refunded}") >= 1);

        // The two orders nobody paid: an obligation with no payment on it.
        Assert.Equal(2, await CountAsync(
            "payments.orders o join platform.tenants t on t.id = o.tenant_id "
            + $"where t.slug = '{slug}' and not exists (select 1 from payments.payments p where p.order_id = o.id)"));

        var before = await SnapshotAsync();
        await SeedAsync();
        Assert.Equal(before, await SnapshotAsync());
    }

    private async Task SeedAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await new DemoHostDebtsAndRefundsScenario().SeedAsync(scope.ServiceProvider, CancellationToken.None);
    }

    private async Task<string> SnapshotAsync()
    {
        string[] tables = ["platform.tenants", "shop.orders", "shop.products", "payments.orders", "payments.payments", "crm.clients"];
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
