// SPDX-License-Identifier: Apache-2.0
using FlowOS.Tests.TestKit;
using FlowOS.Web.Seeding;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// FlowOS#11048, layer 4 (D4a) — the state «student-debt» seeds, on a real host and a real Postgres, a booking of a priced class in a studio that takes payment before the class. The order is the
// product's own: the outbox delivers the confirmed booking to OrderOnBookingConfirmedHandler, so the test drains the outbox like the worker does and then reads the obligation — an order for the price
// with a «pay by» moment and no payment on it. Run twice, the second run changes nothing. One fact (the host boot is minutes); the scenario is run by the test, because SeedRunner swallows a failure.
[Trait("Category", "RequiresContainer")]
[Collection(MockupsSeedCollection.Name)]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class StudentDebtScenarioTests : IAsyncLifetime
{
    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_debt_seed_" + Guid.NewGuid().ToString("N");
    private readonly Dictionary<string, string?> _savedEnvironment = [];

    private MockupsWebFactory _factory = default!;
    private string _connectionString = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        _connectionString = _postgres.GetConnectionString(_databaseName);

        SetEnvironment("FLOWOS_APPLY_MIGRATIONS", "true");
        SetEnvironment("Media__Filesystem__RootPath", Path.Combine(Path.GetTempPath(), "flowos-debt-seed-media", Guid.NewGuid().ToString("N")));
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
    public async Task Seed_LeavesAnUnpaidOrderWithAPayByMoment_AndRunningItAgainChangesNothing()
    {
        await SeedAsync();
        await DrainTheOutboxAsync();

        const string slug = DemoStudentDebtScenario.TenantSlug;
        Assert.Equal(1, await CountAsync(
            "booking.bookings b join platform.tenants t on t.id = b.tenant_id "
            + $"where t.slug = '{slug}'"));

        // The obligation: one order for the price of the class, with a deadline, and nothing paid on it.
        Assert.Equal(1, await CountAsync(
            "payments.orders o join platform.tenants t on t.id = o.tenant_id "
            + $"where t.slug = '{slug}' and o.amount_due_kopecks = {DemoStudentDebtScenario.PriceKopecks} and o.pay_by_utc is not null and o.pay_by_utc > now()"));
        Assert.Equal(0, await CountAsync(
            "payments.payments p join platform.tenants t on t.id = p.tenant_id "
            + $"where t.slug = '{slug}' and p.status = 5"));

        var before = await SnapshotAsync();
        await SeedAsync();
        await DrainTheOutboxAsync();
        Assert.Equal(before, await SnapshotAsync());
    }

    // The host runs the real OutboxDrainWorker, which claims rows FOR UPDATE SKIP LOCKED: a drain made here can find the batch held by the worker and take nothing. So the test drains and then WAITS for the
    // delivery to show — the order the handler makes — instead of reading the table at the instant of its own drain.
    private async Task DrainTheOutboxAsync()
    {
        for (var i = 0; i < 60; i++)
        {
            await using (var scope = _factory.Services.CreateAsyncScope())
                await scope.ServiceProvider.GetRequiredService<FlowOS.BuildingBlocks.Infrastructure.Outbox.OutboxDrainer>().DrainAsync(100, CancellationToken.None);

            if (await CountAsync("flowos.outbox_messages where handled_at_utc is null and attempts < 5") == 0)
                return;
            await Task.Delay(500);
        }
    }

    private async Task SeedAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await new DemoStudentDebtScenario().SeedAsync(scope.ServiceProvider, CancellationToken.None);
    }

    private async Task<string> SnapshotAsync()
    {
        string[] tables = ["platform.tenants", "booking.bookings", "payments.orders", "payments.payments", "crm.clients"];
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
