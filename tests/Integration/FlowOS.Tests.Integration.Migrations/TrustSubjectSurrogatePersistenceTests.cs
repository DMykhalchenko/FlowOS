// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// DEC-057 — the surrogate half of ParticipantPart.Subject is encoded as a single "Kind:Guid" string
// column (AttendanceDbContext.FormatSubject/ParseSubject), not EF's ComplexProperty — a nullable
// complex property whose member carried its own HasConversion hit a KeyNotFoundException in the
// EF Core InMemory provider's query shaper under concurrent test-suite execution. This exercises the
// real Npgsql-backed round trip: a surrogate subject must survive a save + fresh reload, and must
// stay distinguishable from a platform-rooted one that happens to carry the same raw Guid.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class TrustSubjectSurrogatePersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_surrogate_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<AttendanceDbContext> Options() =>
        new DbContextOptionsBuilder<AttendanceDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    [Fact]
    public async Task SurrogateWalkInSubject_SurvivesSaveAndReload()
    {
        await using (var ctx = new AttendanceDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = TenantId.New();
        var host = TrustSubjectRef.From(PlatformActorId.New());
        var surrogate = TrustSubjectRef.From(tenant, new ClientId(Guid.NewGuid()));

        ActOccurrenceId occurrenceId;
        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var occ = ActOccurrence.Open(tenant, SlotId.New(), host, DateTimeOffset.UtcNow);
            occ.RecordStudentPresent(surrogate, host, CommitKind.WalkIn);
            occurrenceId = occ.Id;

            ctx.ActOccurrences.Add(occ);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var repo = new ActOccurrenceRepository(ctx);
            var reloaded = await repo.FindAsync(occurrenceId, tenant, CancellationToken.None);

            var part = Assert.Single(reloaded!.Parts, p => p.Role == ActRole.Student);
            Assert.Equal(surrogate, part.Subject);
            Assert.False(part.Subject!.Value.IsPlatformRooted);
            Assert.Equal(TrustSubjectKind.TenantSurrogate, part.Subject!.Value.Kind);
        }
    }

    // The two identity spaces are independently generated Guids — this pins that a coincidental raw
    // collision still round-trips as two DISTINCT subjects, never merged into one by the storage
    // format (the whole reason Kind is encoded at all, per DEC-057).
    [Fact]
    public async Task PlatformActorAndSurrogate_WithTheSameRawGuid_RoundTripAsDistinctSubjects()
    {
        await using (var ctx = new AttendanceDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = TenantId.New();
        var raw = Guid.NewGuid();
        var host = TrustSubjectRef.From(PlatformActorId.New());
        var actorSubject = TrustSubjectRef.From(PlatformActorId.From(raw));
        var surrogateSubject = TrustSubjectRef.From(tenant, new ClientId(raw));

        ActOccurrenceId occurrenceId;
        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var occ = ActOccurrence.Open(tenant, SlotId.New(), host, DateTimeOffset.UtcNow);
            occ.RecordTeacherPresent(actorSubject, host);
            occ.RecordStudentPresent(surrogateSubject, host, CommitKind.WalkIn);
            occurrenceId = occ.Id;

            ctx.ActOccurrences.Add(occ);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var repo = new ActOccurrenceRepository(ctx);
            var reloaded = await repo.FindAsync(occurrenceId, tenant, CancellationToken.None);

            var teacherPart = Assert.Single(reloaded!.Parts, p => p.Role == ActRole.Teacher);
            var studentPart = Assert.Single(reloaded.Parts, p => p.Role == ActRole.Student);

            Assert.True(teacherPart.Subject!.Value.IsPlatformRooted);
            Assert.False(studentPart.Subject!.Value.IsPlatformRooted);
            Assert.Equal(raw, teacherPart.Subject!.Value.Opaque);
            Assert.Equal(raw, studentPart.Subject!.Value.Opaque);
            Assert.NotEqual(teacherPart.Subject!.Value, studentPart.Subject!.Value);
        }
    }
}
