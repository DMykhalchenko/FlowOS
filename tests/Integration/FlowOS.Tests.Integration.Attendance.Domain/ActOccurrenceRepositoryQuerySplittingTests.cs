// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
#if NET11_0_OR_GREATER
using System.Data.Common;
#endif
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

#if NET11_0_OR_GREATER
    // #11863 — a parent that starts matching between the parent statement and a child statement gives EF child rows it
    // cannot correlate. EF 11 throws; the repository reads again.
    [Fact]
    public async Task ASplitReadOvertakenByAWrite_IsReadAgain()
    {
        await using (var ctx = new AttendanceDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var host = TrustSubjectRef.From(PlatformActorId.New());
        var tenantId = TenantId.New();
        var occurrences = Enumerable.Range(0, 2)
            .Select(_ =>
            {
                var occurrence = ActOccurrence.Open(tenantId, SlotId.New(), host, new DateTimeOffset(2026, 1, 15, 10, 0, 0, TimeSpan.Zero), discipline: "yoga");
                occurrence.RecordTeacherPresent(TrustSubjectRef.From(PlatformActorId.New()), host);
                occurrence.RecordStudentPresent(TrustSubjectRef.From(PlatformActorId.New()), host, CommitKind.Booked);
                occurrence.SealOnTimeout(new AlwaysAssembled());
                return occurrence;
            })
            .OrderBy(o => o.Id.Value.ToString(), StringComparer.Ordinal)
            .ToList();
        var lateId = occurrences[0].Id;

        await using (var ctx = new AttendanceDbContext(Options()))
        {
            ctx.ActOccurrences.AddRange(occurrences);
            await ctx.SaveChangesAsync();
            await ctx.ActOccurrences.Where(o => o.Id == lateId)
                .ExecuteUpdateAsync(set => set.SetProperty(o => o.Discipline, (string?)null));
        }

        var write = new WriteBeforeSecondStatement(async () =>
        {
            await using var other = new AttendanceDbContext(Options());
            await other.ActOccurrences.Where(o => o.Id == lateId)
                .ExecuteUpdateAsync(set => set.SetProperty(o => o.Discipline, "yoga"));
            await other.ActOccurrences.Where(o => o.Id != lateId)
                .ExecuteUpdateAsync(set => set.SetProperty(o => o.Discipline, "pilates"));
        });
        var options = new DbContextOptionsBuilder<AttendanceDbContext>(Options()).AddInterceptors(write).Options;

        await using var reading = new AttendanceDbContext(options);
        var loaded = await new ActOccurrenceRepository(reading).FindAllSealedWithDisciplineAsync(CancellationToken.None);

        Assert.True(write.Done);
        Assert.Equal(occurrences.Select(o => o.Id).ToHashSet(), loaded.Select(o => o.Id).ToHashSet());
        Assert.All(loaded, o => Assert.Equal(3, o.Parts.Count));
        // Read by the failed attempt before the write: the second attempt must not hand that copy back.
        Assert.Equal("pilates", loaded.Single(o => o.Id != lateId).Discipline);
    }

    private sealed class WriteBeforeSecondStatement(Func<Task> write) : DbCommandInterceptor
    {
        private int _statements;

        public bool Done { get; private set; }

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (++_statements == 2)
            {
                await write();
                Done = true;
            }

            return result;
        }
    }
#endif

    private static void AssertFullyLoaded(ActOccurrence? occurrence, int expectedEdges)
    {
        Assert.NotNull(occurrence);
        Assert.Equal(3, occurrence!.Parts.Count);
        Assert.Single(occurrence.IssuedSignals);
        Assert.Equal(expectedEdges, occurrence.ComposedLedgerEdges.Count);
    }
}
