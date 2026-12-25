// SPDX-License-Identifier: Apache-2.0
using FlowOS.Tests.TestKit;
using FlowOS.Web.Seeding;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// FlowOS#11048, layer 4 (D4a) — the state «student-google-sign-in-without-a-phone» seeds, on a real host and a real Postgres, an account with a Google login and no phone, linked to a CRM client of a studio.
// The claim lives in Identity's tables (the login row, the phone columns), which the in-memory provider does not model. Run twice, the second run changes nothing. One fact (the host boot is minutes).
[Trait("Category", "RequiresContainer")]
[Collection(MockupsSeedCollection.Name)]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class StudentGoogleNoPhoneScenarioTests : IAsyncLifetime
{
    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_google_seed_" + Guid.NewGuid().ToString("N");
    private readonly Dictionary<string, string?> _savedEnvironment = [];

    private MockupsWebFactory _factory = default!;
    private string _connectionString = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        _connectionString = _postgres.GetConnectionString(_databaseName);

        SetEnvironment("FLOWOS_APPLY_MIGRATIONS", "true");
        SetEnvironment("Media__Filesystem__RootPath", Path.Combine(Path.GetTempPath(), "flowos-google-seed-media", Guid.NewGuid().ToString("N")));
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
    public async Task Seed_MakesAnAccountWithAGoogleLoginAndNoPhone_LinkedToAClient_AndRunningItAgainChangesNothing()
    {
        await SeedAsync();

        const string email = "'" + DemoStudentGoogleNoPhoneScenario.StudentEmail + "'";
        // The account: its e-mail is confirmed, and it holds no phone at all — neither the number nor its confirmation.
        Assert.Equal(1, await CountAsync(
            $"public.\"AspNetUsers\" u where lower(u.\"Email\") = {email} and u.\"EmailConfirmed\" and u.\"PhoneNumber\" is null and not u.\"PhoneNumberConfirmed\""));
        // The Google login Identity keeps for it.
        Assert.Equal(1, await CountAsync(
            $"public.\"AspNetUserLogins\" l join public.\"AspNetUsers\" u on u.\"Id\" = l.\"UserId\" where lower(u.\"Email\") = {email} and l.\"LoginProvider\" = 'Google'"));
        // A student of the studio: a CRM client linked to the account.
        Assert.Equal(1, await CountAsync(
            "crm.clients c join platform.tenants t on t.id = c.tenant_id "
            + $"where t.slug = '{DemoStudentGoogleNoPhoneScenario.TenantSlug}' and c.linked_actor_id is not null"));

        var before = await SnapshotAsync();
        await SeedAsync();
        Assert.Equal(before, await SnapshotAsync());
    }

    private async Task SeedAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await new DemoStudentGoogleNoPhoneScenario().SeedAsync(scope.ServiceProvider, CancellationToken.None);
    }

    private async Task<string> SnapshotAsync()
    {
        string[] tables = ["platform.tenants", "crm.clients", "public.\"AspNetUsers\"", "public.\"AspNetUserLogins\""];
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
