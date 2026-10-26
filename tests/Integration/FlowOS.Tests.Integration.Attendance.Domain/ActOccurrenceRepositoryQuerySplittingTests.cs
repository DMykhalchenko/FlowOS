// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace FlowOS.Tests.Integration.Attendance.Domain;

// #6243 — ActOccurrence loads THREE collections at once (Parts by Include, IssuedSignals and
// ComposedLedgerEdges as owned collections), which EF warns about when no QuerySplittingBehavior is
// configured. The warnings are raised while the query COMPILES, so turning them into exceptions and
// running every aggregate-loading method against a real Postgres is what proves each one states its
// splitting behaviour — and, because split loading is a different SQL shape, that no child row is lost.
[Trait("Category", "RequiresContainer")]
[Collection(AttendancePostgresCollection.Name)]
public sealed class ActOccurrenceRepositoryQuerySplittingTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        var databaseName = $"attendance_query_splitting_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private DbContextOptions<AttendanceDbContext> Options() =>
        new DbContextOptionsBuilder<AttendanceDbContext>()
            .UseNpgsql(_connectionString)
            .ConfigureWarnings(w => w.Throw(
                RelationalEventId.MultipleCollectionIncludeWarning,
                CoreEventId.RowLimitingOperationWithoutOrderByWarning))
            .Options;

    [Fact]
    public async Task EveryAggregateLoad_StatesItsSplittingBehaviour_AndLoadsEveryChildRow()
    {
        await using (var ctx = new AttendanceDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var host = TrustSubjectRef.From(PlatformActorId.New());
        var teacher = TrustSubjectRef.From(PlatformActorId.New());
        var student = TrustSubjectRef.From(PlatformActorId.New());
        var tenantId = TenantId.New();
        var slotId = SlotId.New();
        ActOccurrenceId occurrenceId;

        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var occurrence = ActOccurrence.Open(tenantId, slotId, host, DateTimeOffset.UtcNow, discipline: "yoga");
            occurrence.RecordTeacherPresent(teacher, host);
            occurrence.RecordStudentPresent(student, host, CommitKind.Booked);
            occurrence.SealOnTimeout(new AlwaysAssembled());
            occurrence.IssueTrustSignal(student, teacher, ActRole.Teacher, TrustSentiment.Strengthened, occurrence.SealedAt!.Value);
            occurrence.MarkLedgerEdgesComposed(occurrence.ReconcileLedgerEligibilities(new AlwaysAssembled()));
            Assert.NotEmpty(occurrence.ComposedLedgerEdges);

            ctx.ActOccurrences.Add(occurrence);
            await ctx.SaveChangesAsync();
            occurrenceId = occurrence.Id;
        }

        int expectedEdges;
        await using (var ctx = new AttendanceDbContext(Options()))
            expectedEdges = await ctx.Set<ActOccurrence>().SelectMany(o => o.ComposedLedgerEdges).CountAsync();

        var now = DateTimeOffset.UtcNow;
        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var repository = new ActOccurrenceRepository(ctx);
            AssertFullyLoaded(await repository.FindAsync(occurrenceId, tenantId, CancellationToken.None), expectedEdges);
        }

        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var repository = new ActOccurrenceRepository(ctx);
            AssertFullyLoaded(await repository.FindBySlotAsync(slotId, tenantId, CancellationToken.None), expectedEdges);
        }

        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var repository = new ActOccurrenceRepository(ctx);
            AssertFullyLoaded(Assert.Single(await repository.FindSealedWithinReflectionWindowAsync(tenantId, student, now, CancellationToken.None)), expectedEdges);
        }

        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var repository = new ActOccurrenceRepository(ctx);
            AssertFullyLoaded(Assert.Single(await repository.FindSealedWithinReflectionWindowForSubjectAsync(student, now, CancellationToken.None)), expectedEdges);
        }

        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var repository = new ActOccurrenceRepository(ctx);
            AssertFullyLoaded(Assert.Single(await repository.FindAllSealedWithDisciplineAsync(CancellationToken.None)), expectedEdges);
        }

        // Sealed, so it is (correctly) not in the result — the call is here for the query it compiles.
        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var repository = new ActOccurrenceRepository(ctx);
            Assert.Empty(await repository.FindOpenOrClosingByParticipantSubjectAsync(student, CancellationToken.None));
        }
    }

    private static void AssertFullyLoaded(ActOccurrence? occurrence, int expectedEdges)
    {
        Assert.NotNull(occurrence);
        Assert.Equal(3, occurrence!.Parts.Count);
        Assert.Single(occurrence.IssuedSignals);
        Assert.Equal(expectedEdges, occurrence.ComposedLedgerEdges.Count);
    }

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
}
