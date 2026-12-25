// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #11289 — the outbox rows written before the StudentProfile events stopped carrying the name, the declared disciplines and the city still hold them, and the log has no retention. The migration
// removes exactly those keys from exactly those event types. A fresh database has nothing to scrub, so the rows are inserted at the schema version before it and read after.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class ScrubStudentProfileOutboxPayloadsTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string BeforeScrub = "20261117090211_AddPlaceUnderNameKeys";
    private const string Scrub = "20261123214028_ScrubStudentProfileOutboxPayloads";

    private const string NameEvent = "FlowOS.Modules.Relationships.Domain.Events.StudentDisplayNameSet";
    private const string DisciplinesEvent = "FlowOS.Modules.Relationships.Domain.Events.StudentDisciplinePreferencesSet";
    private const string LocationEvent = "FlowOS.Modules.Relationships.Domain.Events.StudentLocationSet";

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_outbox_scrub_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PlatformDbContext> Options() =>
        new DbContextOptionsBuilder<PlatformDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task TheMigration_RemovesTheNameTheDisciplinesAndTheCity_AndOnlyFromTheirOwnEventTypes()
    {
        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.GetService<IMigrator>().MigrateAsync(BeforeScrub);

        var name = Guid.NewGuid();
        var disciplines = Guid.NewGuid();
        var city = Guid.NewGuid();
        var otherEvent = Guid.NewGuid();
        var alreadyClean = Guid.NewGuid();

        await using (var ctx = new PlatformDbContext(Options()))
        {
            await InsertAsync(ctx, name, NameEvent, """{"ActorId":{"Value":"a"},"DisplayName":"Ірина Мороз","OccurredAt":"2026-11-01T00:00:00Z"}""");
            await InsertAsync(ctx, disciplines, DisciplinesEvent, """{"ActorId":{"Value":"a"},"Disciplines":["yoga","pilates"],"OccurredAt":"2026-11-01T00:00:00Z"}""");
            await InsertAsync(ctx, city, LocationEvent, """{"ActorId":{"Value":"a"},"City":"Kharkiv","OccurredAt":"2026-11-01T00:00:00Z"}""");
            // The same key names under another event type are somebody else's payload and stay.
            await InsertAsync(ctx, otherEvent, "FlowOS.Modules.Other.Domain.Events.SomethingElse", """{"City":"keep","DisplayName":"keep"}""");
            await InsertAsync(ctx, alreadyClean, LocationEvent, """{"ActorId":{"Value":"a"},"OccurredAt":"2026-11-02T00:00:00Z"}""");
        }

        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.GetService<IMigrator>().MigrateAsync(Scrub);

        await using var read = new PlatformDbContext(Options());

        Assert.DoesNotContain("Ірина", await PayloadAsync(read, name), StringComparison.Ordinal);
        Assert.DoesNotContain("pilates", await PayloadAsync(read, disciplines), StringComparison.Ordinal);
        Assert.DoesNotContain("Kharkiv", await PayloadAsync(read, city), StringComparison.Ordinal);

        // What is not the unwanted copy is kept: the actor and the moment, so the row is still the event.
        Assert.Contains("ActorId", await PayloadAsync(read, name), StringComparison.Ordinal);
        Assert.Contains("OccurredAt", await PayloadAsync(read, city), StringComparison.Ordinal);

        Assert.Contains("keep", await PayloadAsync(read, otherEvent), StringComparison.Ordinal);
        Assert.Contains("OccurredAt", await PayloadAsync(read, alreadyClean), StringComparison.Ordinal);
    }

    private static Task InsertAsync(PlatformDbContext ctx, Guid id, string eventType, string payload) =>
        ctx.Database.ExecuteSqlRawAsync(
            """insert into flowos.outbox_messages (id, event_type, payload, occurred_at_utc) values ({0}, {1}, {2}, now())""",
            id, eventType, payload);

    private static async Task<string> PayloadAsync(PlatformDbContext ctx, Guid id) =>
        await ctx.Database.SqlQueryRaw<string>(
            """select payload as "Value" from flowos.outbox_messages where id = {0}""", id).SingleAsync();
}
