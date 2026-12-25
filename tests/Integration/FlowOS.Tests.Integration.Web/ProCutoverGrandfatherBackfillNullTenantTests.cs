// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Tests.TestKit;
using FlowOS.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #8875 — the Pro cutover backfill runs on EVERY boot. Gamification's rewards, achievements and points of a teacher
// carry tenant_id NULL by design (owner_kind = 'Practitioner'; see the comments in GamificationDbContext), so a
// seeded database holds NULLs in exactly the columns the backfill reads, and `reader.GetGuid(0)` threw
// InvalidCastException out of Program.cs: the second start of a seeded database took the host down over a one-time
// grant of trials. A practitioner's row is not a studio's adoption of anything (the same rule the payments source
// states for its own practitioner rows), so it must be skipped — not crash, and not grant a tenant.
//
// The tables are created by hand with only the column the backfill reads: RunAsync checks table and column existence
// itself and skips what is absent, so this is exactly the contract under test, without seeding a whole module.
[Trait("Category", "RequiresContainer")]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class ProCutoverGrandfatherBackfillNullTenantTests : IAsyncLifetime
{
    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_cutover_null_" + Guid.NewGuid().ToString("N");

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        _connectionString = _postgres.GetConnectionString(_databaseName);
    }

    public async ValueTask DisposeAsync() => await _postgres.DisposeAsync();

    [Fact]
    public async Task ASourceWithANullTenant_IsSkipped_AndTheStudiosInItAreStillGranted()
    {
        var studioA = Guid.NewGuid();
        var studioB = Guid.NewGuid();

        await ExecuteAsync($"""
            CREATE SCHEMA gamification;
            CREATE TABLE gamification.rewards (tenant_id uuid NULL);
            CREATE TABLE gamification.achievements (tenant_id uuid NULL);
            INSERT INTO gamification.rewards (tenant_id) VALUES ('{studioA}'), (NULL), ('{Guid.Empty}');
            INSERT INTO gamification.achievements (tenant_id) VALUES ('{studioB}'), (NULL);
            """);

        var granted = new List<SubscriptionSubject>();
        var repository = Substitute.For<ISubscriptionRepository>();
        repository.AddAsync(Arg.Do<Subscription>(s => granted.Add(s.Subject)), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        var options = new DbContextOptionsBuilder<GamificationDbContext>().UseNpgsql(_connectionString).Options;
        await using var source = new GamificationDbContext(options);

        await ProCutoverGrandfatherBackfill.RunAsync(
            source, new GrandfatherProTrialHandler(repository), TimeProvider.System, NullLogger.Instance);

        // Both halves: the studios on either side of a NULL are granted (the NULL did not end the read early), and
        // nothing else is — neither the NULL nor the platform sentinel became a subject.
        Assert.Equal(
            new[] { SubscriptionSubject.Studio(new TenantId(studioA)), SubscriptionSubject.Studio(new TenantId(studioB)) }
                .OrderBy(s => s.Id),
            granted.OrderBy(s => s.Id));
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
