// SPDX-License-Identifier: Apache-2.0
using FlowOS.Tests.TestKit;
using FlowOS.Web.Seeding;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// FlowOS#11048, layer 4 (D4a) — the state «student-membership-ending» seeds, on a real host and a real Postgres, two memberships each one step from the end: one visit left, and days left with every
// visit unused. Run twice, the second run changes nothing (the second boot of a stand). The host boot is minutes, so this is one fact; the scenario is run by the test, because SeedRunner swallows a
// failing scenario and a swallowed failure would read as «no rows».
[Trait("Category", "RequiresContainer")]
[Collection(MockupsSeedCollection.Name)]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class StudentMembershipEndingScenarioTests : IAsyncLifetime
{
    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_ending_seed_" + Guid.NewGuid().ToString("N");
    private readonly Dictionary<string, string?> _savedEnvironment = [];

    private MockupsWebFactory _factory = default!;
    private string _connectionString = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        _connectionString = _postgres.GetConnectionString(_databaseName);

        SetEnvironment("FLOWOS_APPLY_MIGRATIONS", "true");
        SetEnvironment("Media__Filesystem__RootPath", Path.Combine(Path.GetTempPath(), "flowos-ending-seed-media", Guid.NewGuid().ToString("N")));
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
    public async Task Seed_MakesTwoMembershipsOneStepFromTheEnd_AndRunningItAgainChangesNothing()
    {
        await SeedAsync();

        Assert.Equal(2, await CountAsync(
            "memberships.memberships m join platform.tenants t on t.id = m.tenant_id "
            + $"where t.slug = '{DemoStudentMembershipEndingScenario.TenantSlug}'"));

        // One visit left of a plan of one, long before the date.
        Assert.Equal(1, await CountAsync(
            "memberships.memberships m join platform.tenants t on t.id = m.tenant_id "
            + $"where t.slug = '{DemoStudentMembershipEndingScenario.TenantSlug}' and m.remaining_visits = 1 and m.valid_until > now() + interval '30 days'"));

        // Days left of a plan of eight, every visit still unused. Window: the seed ran moments ago, so «3 days» is between 2 and 3 days from now.
        Assert.Equal(1, await CountAsync(
            "memberships.memberships m join platform.tenants t on t.id = m.tenant_id "
            + $"where t.slug = '{DemoStudentMembershipEndingScenario.TenantSlug}' and m.remaining_visits = 8 "
            + "and m.valid_until > now() + interval '2 days' and m.valid_until <= now() + interval '3 days'"));

        // Each membership belongs to a CRM client that is linked to an account: the student can sign in and see it.
        Assert.Equal(2, await CountAsync(
            "memberships.memberships m join platform.tenants t on t.id = m.tenant_id join crm.clients c on c.id = m.client_id "
            + $"where t.slug = '{DemoStudentMembershipEndingScenario.TenantSlug}' and c.linked_actor_id is not null"));

        // Without a confirmed number the app sends every page to /account/security, so the state cannot be walked.
        Assert.Equal(3, await CountAsync(
            "public.\"AspNetUsers\" u where u.\"Email\" like 'ending.%@demo.flowos.ua' and u.\"PhoneNumberConfirmed\""));

        var before = await SnapshotAsync();
        await SeedAsync();
        Assert.Equal(before, await SnapshotAsync());
    }

    private async Task SeedAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await new DemoStudentMembershipEndingScenario().SeedAsync(scope.ServiceProvider, CancellationToken.None);
    }

    private async Task<string> SnapshotAsync()
    {
        string[] tables = ["platform.tenants", "memberships.memberships", "crm.clients"];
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
