// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// DEC-384 / #7345 — the mastery dedup key goes from (actor, occurrence) to (actor, occurrence, discipline_key) so a class of several parts can credit each
// practice once. Credits written before it carry no key; the migration must fold their practice the way the application does, or a redelivery of an old
// occurrence would not find its credit and would count twice. Fixture rows are raw SQL in the schema version under test, never through the current model.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class WidenMasteryCreditKeyToDisciplineTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string BeforeMigration = "20261007051411_AddDefaultClassFormatAndMeetingLink";
    private const string Migration = "20261028074342_WidenMasteryCreditKeyToDiscipline";

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_mastery_key_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private PractitionerDbContext Context() =>
        new(new DbContextOptionsBuilder<PractitionerDbContext>().UseNpgsql(_connectionString).Options);

    private static Task InsertCreditAsync(PractitionerDbContext ctx, Guid actor, Guid occurrence, string discipline, string? key = null) =>
        key is null
            ? ctx.Database.ExecuteSqlRawAsync(
                """insert into practitioner.mastery_occurrence_credits (id, actor_id, occurrence_ref, discipline_name, counted_at) values ({0}, {1}, {2}, {3}, now())""",
                Guid.NewGuid(), actor, occurrence, discipline)
            : ctx.Database.ExecuteSqlRawAsync(
                """insert into practitioner.mastery_occurrence_credits (id, actor_id, occurrence_ref, discipline_name, discipline_key, counted_at) values ({0}, {1}, {2}, {3}, {4}, now())""",
                Guid.NewGuid(), actor, occurrence, discipline, key);

    [Fact]
    public async Task ExistingCredits_GetTheirKey_SoARedeliveryStillFindsThem()
    {
        var actor = Guid.NewGuid();
        var occurrence = Guid.NewGuid();

        await using (var ctx = Context())
            await ctx.GetService<IMigrator>().MigrateAsync(BeforeMigration);
        await using (var ctx = Context())
            await InsertCreditAsync(ctx, actor, occurrence, " Vinyasa ");

        await using (var ctx = Context())
            await ctx.GetService<IMigrator>().MigrateAsync(Migration);

        await using var read = Context();
        var key = await read.Database.SqlQueryRaw<string>(
            """select discipline_key as "Value" from practitioner.mastery_occurrence_credits where actor_id = {0}""", actor).SingleAsync();
        Assert.Equal("vinyasa", key);
    }

    [Fact]
    public async Task OneOccurrence_CanCreditSeveralPractices_ButNotThePracticeTwice()
    {
        var actor = Guid.NewGuid();
        var occurrence = Guid.NewGuid();

        await using (var ctx = Context())
            await ctx.GetService<IMigrator>().MigrateAsync(Migration);

        await using (var ctx = Context())
        {
            await InsertCreditAsync(ctx, actor, occurrence, "Vinyasa", "vinyasa");
            // A different practice of the same occurrence for the same person: allowed (this is what the old key refused).
            await InsertCreditAsync(ctx, actor, occurrence, "Breathwork", "breathwork");
        }

        // CONTROL — the index is there and fires: the same practice again is refused by Postgres, which is the guarantee a redelivery race relies on.
        await using var again = Context();
        var refused = await Assert.ThrowsAnyAsync<Exception>(() => InsertCreditAsync(again, actor, occurrence, "Vinyasa", "vinyasa"));
        Assert.Contains("23505", (refused as DbUpdateException)?.InnerException?.Data["SqlState"]?.ToString()
            ?? (refused.InnerException as PostgresException)?.SqlState ?? refused.ToString());
    }
}
