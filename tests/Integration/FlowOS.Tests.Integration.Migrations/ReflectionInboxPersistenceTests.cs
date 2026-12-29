using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// T3b: exercises the reflection-inbox query over the REAL EF path that the in-memory unit fake cannot
// cover — the SQL self-participation filter (p.Subject == self translation) and the owned
// _issuedSignals collection auto-loading, on which the per-edge dedup depends.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class ReflectionInboxPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_reflection_inbox_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<AttendanceDbContext> Options() =>
        new DbContextOptionsBuilder<AttendanceDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    private static TrustSubjectRef ASubject() => TrustSubjectRef.From(PlatformActorId.New());

    [Fact]
    public async Task ReflectionInbox_SelfFilterAndOwnedSignalDedup_RoundTripViaRealEf()
    {
        await using (var ctx = new AttendanceDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = TenantId.New();
        var host = ASubject();
        var teacher = ASubject();
        var student = ASubject();
        var slot = SlotId.New();
        ActOccurrenceId occurrenceId;
        DateTimeOffset sealedAt;

        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var occ = ActOccurrence.Open(tenant, slot, host, DateTimeOffset.UtcNow);
            occ.RecordTeacherPresent(teacher, host);
            occ.RecordStudentPresent(student, host, CommitKind.Booked);
            occ.SealOnTimeout(new AlwaysAssembled());
            occurrenceId = occ.Id;
            sealedAt = occ.SealedAt!.Value;
            ctx.ActOccurrences.Add(occ);
            await ctx.SaveChangesAsync();
        }

        // Self-filter (real SQL) + owned _issuedSignals auto-load: student sees both edges, a
        // non-participant sees nothing.
        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var repo = new ActOccurrenceRepository(ctx);

            var forStudent = await repo.FindSealedWithinReflectionWindowAsync(tenant, student, sealedAt, CancellationToken.None);
            var act = Assert.Single(forStudent);
            var edges = act.PendingReflectionEdgesFor(student, sealedAt);
            Assert.Equal(2, edges.Count);

            var forStranger = await repo.FindSealedWithinReflectionWindowAsync(tenant, ASubject(), sealedAt, CancellationToken.None);
            Assert.Empty(forStranger);
        }

        // Persist one edge, then re-query: owned _issuedSignals must auto-load so dedup drops that edge.
        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var repo = new ActOccurrenceRepository(ctx);
            var occ = await repo.FindAsync(occurrenceId, tenant, CancellationToken.None);
            occ!.IssueTrustSignal(student, teacher, ActRole.Teacher, TrustSentiment.Strengthened, sealedAt);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var repo = new ActOccurrenceRepository(ctx);
            var act = Assert.Single(await repo.FindSealedWithinReflectionWindowAsync(tenant, student, sealedAt, CancellationToken.None));

            var persisted = Assert.Single(act.IssuedSignals);
            Assert.Equal(teacher, persisted.Subject);

            var remaining = act.PendingReflectionEdgesFor(student, sealedAt);
            Assert.Equal(ActRole.Host, Assert.Single(remaining).EdgeKind);

            // #13699 — «Готово» with the space left unmarked: the answer is stored and the open edge is not asked about again.
            act.FinishReflection(student, sealedAt);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var act = Assert.Single(await new ActOccurrenceRepository(ctx).FindSealedWithinReflectionWindowForSubjectAsync(student, sealedAt, CancellationToken.None));
            Assert.Equal(student, Assert.Single(act.FinishedReflections).Subject);
            Assert.Empty(act.PendingReflectionEdgesFor(student, sealedAt));
            Assert.NotEmpty(act.PendingReflectionEdgesFor(teacher, sealedAt));
        }
    }

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
}
