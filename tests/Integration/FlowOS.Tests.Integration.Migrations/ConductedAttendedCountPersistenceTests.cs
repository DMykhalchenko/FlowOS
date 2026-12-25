using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #1753: the conducted/attended counts are partitioned strictly by trust subject and MUST be
// cross-tenant — a practitioner who taught in two studios has one tally, not two. Exercises the real
// EF predicate translation (Parts.Any over a sealed occurrence) and the cross-tenant sum.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class ConductedAttendedCountPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_count_test_{Guid.NewGuid():N}";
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
    public async Task Counts_SumAcrossTenants_AndExcludeOtherSubjects()
    {
        await using (var ctx = new AttendanceDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenantA = TenantId.New();
        var tenantB = TenantId.New();

        var teacher = ASubject();
        var student = ASubject();
        var otherTeacher = ASubject();
        var otherStudent = ASubject();

        await using (var ctx = new AttendanceDbContext(Options()))
        {
            // Same teacher + student conduct/attend a sealed class in BOTH tenants.
            ctx.ActOccurrences.Add(SealedClass(tenantA, teacher, student));
            ctx.ActOccurrences.Add(SealedClass(tenantB, teacher, student));

            // A different teacher + student in tenantA — must be excluded from teacher/student counts.
            ctx.ActOccurrences.Add(SealedClass(tenantA, otherTeacher, otherStudent));

            // An OPEN class in tenantA for the same teacher/student — not sealed, excluded.
            ctx.ActOccurrences.Add(OpenClass(tenantA, teacher, student));

            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var repo = new ActOccurrenceRepository(ctx);

            Assert.Equal(2, await repo.CountConductedBySubjectAsync(teacher, CancellationToken.None));
            Assert.Equal(2, await repo.CountAttendedBySubjectAsync(student, CancellationToken.None));

            Assert.Equal(1, await repo.CountConductedBySubjectAsync(otherTeacher, CancellationToken.None));
            Assert.Equal(1, await repo.CountAttendedBySubjectAsync(otherStudent, CancellationToken.None));

            // Cross-role exclusion: a teacher is never counted as attended, a student never as conducted.
            Assert.Equal(0, await repo.CountAttendedBySubjectAsync(teacher, CancellationToken.None));
            Assert.Equal(0, await repo.CountConductedBySubjectAsync(student, CancellationToken.None));

            // An uninvolved subject sees nothing.
            Assert.Equal(0, await repo.CountConductedBySubjectAsync(ASubject(), CancellationToken.None));
        }
    }

    private static ActOccurrence SealedClass(TenantId tenant, TrustSubjectRef teacher, TrustSubjectRef student)
    {
        var occ = OpenClass(tenant, teacher, student);
        occ.SealOnTimeout(new AlwaysAssembled());
        return occ;
    }

    private static ActOccurrence OpenClass(TenantId tenant, TrustSubjectRef teacher, TrustSubjectRef student)
    {
        var host = ASubject();
        var occ = ActOccurrence.Open(tenant, SlotId.New(), host, DateTimeOffset.UtcNow);
        occ.RecordTeacherPresent(teacher, host);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);
        return occ;
    }

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
}
