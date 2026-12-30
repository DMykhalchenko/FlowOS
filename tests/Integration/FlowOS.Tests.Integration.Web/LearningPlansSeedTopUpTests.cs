// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #13819 — a studio seeded before #13243 has a host who teaches only part of what its classes are. With the own-discipline
// check on, the top-up of the next start has to complete the host's list, or it is refused and logs an Error on every start.
[Trait("Category", "RequiresContainer")]
[Collection(MockupsSeedCollection.Name)]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class LearningPlansSeedTopUpTests : IAsyncLifetime
{
    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_plans_seed_" + Guid.NewGuid().ToString("N");
    private readonly Dictionary<string, string?> _savedEnvironment = [];

    private MockupsWebFactory _factory = default!;
    private string _connectionString = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        _connectionString = _postgres.GetConnectionString(_databaseName);

        SetEnvironment("FLOWOS_APPLY_MIGRATIONS", "true");
        SetEnvironment("Media__Filesystem__RootPath", Path.Combine(Path.GetTempPath(), "flowos-plans-seed-media", Guid.NewGuid().ToString("N")));
        SetEnvironment("ConnectionStrings__Platform", _connectionString);
        SetEnvironment("ConnectionStrings__Integrations", _connectionString);
        SetEnvironment("Release__Scheduling__OwnDisciplineCheck", "true");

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
    public async Task Seed_CompletesTheHostsDisciplines_BeforeToppingUpAClassTheyDidNotTeach()
    {
        const string vinyasaSlots = "scheduling.schedule_slots s join platform.tenants t on t.id = s.tenant_id "
            + "where t.slug = 'demo-plans' and s.discipline = 'Vinyasa'";
        await SeedAsync();
        Assert.Equal(1, await CountAsync(vinyasaSlots));

        await ForgetVinyasaAsync();
        // The class and its leader's window go together: the window alone would refuse the new class as an overlap.
        await ExecuteAsync("delete from scheduling.slot_leader_windows where slot_id in (select s.id from " + vinyasaSlots + ")");
        await ExecuteAsync("delete from scheduling.schedule_slots s using platform.tenants t "
            + "where t.id = s.tenant_id and t.slug = 'demo-plans' and s.discipline = 'Vinyasa'");

        await SeedAsync();

        Assert.Equal(1, await CountAsync(vinyasaSlots));
    }

    private async Task ForgetVinyasaAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var host = await users.FindByEmailAsync(DemoLearningPlansScenario.HostEmail);
        var profiles = scope.ServiceProvider.GetRequiredService<IPractitionerProfileRepository>();
        var profile = await profiles.FindByActorAsync(new PlatformActorId(host!.Id), CancellationToken.None);
        profile!.RemoveDiscipline("Vinyasa");
        await profiles.SaveChangesAsync(CancellationToken.None);
    }

    private async Task SeedAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await new DemoLearningPlansScenario().SeedAsync(scope.ServiceProvider, CancellationToken.None);
    }

    private async Task<long> CountAsync(string fromClause)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"select count(*) from {fromClause}", connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private void SetEnvironment(string name, string value)
    {
        _savedEnvironment[name] = Environment.GetEnvironmentVariable(name);
        Environment.SetEnvironmentVariable(name, value);
    }
}
