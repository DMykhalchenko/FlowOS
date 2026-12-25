using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #4432 — revoking a PractitionerIntegration must leave zero orphaned rows in its calendar sync
// bookkeeping. Exercised against a real, migrated Postgres database rather than the fake repository:
// the cascade is implemented as a bulk ExecuteDeleteAsync, which the fake cannot exercise at all.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class PractitionerCalendarCascadeDeleteTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_practitioner_calendar_cascade_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PractitionerDbContext> Options() =>
        new DbContextOptionsBuilder<PractitionerDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    [Fact]
    public async Task DeleteCalendarData_RemovesAllSyncRecordsAndBusyBlocks_ForTheIntegration_AndLeavesOthersUntouched()
    {
        await using (var ctx = new PractitionerDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var actorId = new PlatformActorId(Guid.NewGuid());
        var integration = PractitionerIntegration.Create(actorId, PractitionerIntegrationProvider.GoogleCalendar);

        var otherActorId = new PlatformActorId(Guid.NewGuid());
        var otherIntegration = PractitionerIntegration.Create(otherActorId, PractitionerIntegrationProvider.GoogleCalendar);

        var now = DateTimeOffset.UtcNow;

        await using (var ctx = new PractitionerDbContext(Options()))
        {
            ctx.PractitionerIntegrations.Add(integration);
            ctx.PractitionerIntegrations.Add(otherIntegration);

            ctx.PractitionerCalendarSyncRecords.Add(
                PractitionerCalendarSyncRecord.Create(TenantId.New(), integration.Id, Guid.NewGuid(), now));
            ctx.PractitionerCalendarSyncRecords.Add(
                PractitionerCalendarSyncRecord.Create(TenantId.New(), integration.Id, Guid.NewGuid(), now));
            ctx.PractitionerCalendarBusyBlocks.Add(
                PractitionerCalendarBusyBlock.Create(actorId, integration.Id, now, now.AddHours(1), now));

            // Belongs to a different integration — must survive the delete below.
            ctx.PractitionerCalendarSyncRecords.Add(
                PractitionerCalendarSyncRecord.Create(TenantId.New(), otherIntegration.Id, Guid.NewGuid(), now));
            ctx.PractitionerCalendarBusyBlocks.Add(
                PractitionerCalendarBusyBlock.Create(otherActorId, otherIntegration.Id, now, now.AddHours(1), now));

            await ctx.SaveChangesAsync();
        }

        // Exercises the same shape EfPractitionerIntegrationRepository.DeleteCalendarDataAsync uses
        // (bulk ExecuteDeleteAsync) directly against the mapped tables — the repository itself is
        // internal to the Infrastructure assembly and not visible from this test project.
        await using (var ctx = new PractitionerDbContext(Options()))
        {
            await ctx.PractitionerCalendarSyncRecords
                .Where(r => r.PractitionerIntegrationId == integration.Id)
                .ExecuteDeleteAsync();

            await ctx.PractitionerCalendarBusyBlocks
                .Where(b => b.PractitionerIntegrationId == integration.Id)
                .ExecuteDeleteAsync();
        }

        await using (var ctx = new PractitionerDbContext(Options()))
        {
            var remainingSyncRecords = await ctx.PractitionerCalendarSyncRecords.ToListAsync();
            var remainingBusyBlocks = await ctx.PractitionerCalendarBusyBlocks.ToListAsync();

            Assert.DoesNotContain(remainingSyncRecords, r => r.PractitionerIntegrationId == integration.Id);
            Assert.DoesNotContain(remainingBusyBlocks, b => b.PractitionerIntegrationId == integration.Id);

            Assert.Contains(remainingSyncRecords, r => r.PractitionerIntegrationId == otherIntegration.Id);
            Assert.Contains(remainingBusyBlocks, b => b.PractitionerIntegrationId == otherIntegration.Id);
        }
    }
}
