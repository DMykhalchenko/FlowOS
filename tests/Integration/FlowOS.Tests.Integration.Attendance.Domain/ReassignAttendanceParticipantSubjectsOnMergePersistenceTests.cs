// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Attendance.Domain;

// #6092, DEC-137 §4/§6 — the merge step against a REAL database, for the same reason
// RepointPaymentRecordsOnMergePersistenceTests (#6093) exists: a fake repository's SaveChanges cannot
// prove the re-point was ever WRITTEN, and FindOpenOrClosingByParticipantSubjectAsync is a real EF
// query over ParticipantPart.Subject a fake never exercises.
[Trait("Category", "RequiresContainer")]
[Collection(AttendancePostgresCollection.Name)]
public sealed class ReassignAttendanceParticipantSubjectsOnMergePersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"attendance_merge_repoint_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<AttendanceDbContext> Options() =>
        new DbContextOptionsBuilder<AttendanceDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    [Fact]
    public async Task Merge_MovesTheRetiredHostSubjectOnAnOpenOccurrence_AndPersistsIt()
    {
        await using (var ctx = new AttendanceDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var survivorAccountId = Guid.NewGuid();
        var retiredAccountId = Guid.NewGuid();
        var retired = TrustSubjectRef.From(PlatformActorId.From(retiredAccountId));
        var survivor = TrustSubjectRef.From(PlatformActorId.From(survivorAccountId));
        var tenantId = TenantId.New();
        Guid occurrenceId;

        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var occurrence = ActOccurrence.Open(tenantId, SlotId.New(), retired, DateTimeOffset.UtcNow.AddHours(1));
            ctx.ActOccurrences.Add(occurrence);
            await ctx.SaveChangesAsync();
            occurrenceId = occurrence.Id.Value;
        }

        await using (var ctx = new AttendanceDbContext(Options()))
        {
            await new ReassignAttendanceParticipantSubjectsOnMergeHandler(new ActOccurrenceRepository(ctx))
                .HandleAsync(
                    new ReassignAttendanceParticipantSubjectsOnMergeCommand(survivorAccountId, retiredAccountId),
                    CancellationToken.None);
        }

        // A FRESH context: nothing below can be served by a tracked in-memory instance.
        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var repository = new ActOccurrenceRepository(ctx);

            var reloaded = await repository.FindAsync(new ActOccurrenceId(occurrenceId), tenantId, CancellationToken.None);
            Assert.NotNull(reloaded);
            Assert.Equal(survivor, Assert.Single(reloaded!.Parts, p => p.Role == ActRole.Host).Subject);

            var survivorOccurrences = await repository.FindOpenOrClosingByParticipantSubjectAsync(survivor, CancellationToken.None);
            Assert.Single(survivorOccurrences, o => o.Id.Value == occurrenceId);

            var retiredOccurrences = await repository.FindOpenOrClosingByParticipantSubjectAsync(retired, CancellationToken.None);
            Assert.Empty(retiredOccurrences);
        }
    }

    // #8661 — a clock-opened class names the teacher as conductor and lays no teacher part, so the retired
    // account is found on the occurrence through Conductor alone.
    [Fact]
    public async Task Merge_RepointsTheRetiredAccountWhoIsOnlyTheConductor()
    {
        await using (var ctx = new AttendanceDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var survivorAccountId = Guid.NewGuid();
        var retiredAccountId = Guid.NewGuid();
        var retired = TrustSubjectRef.From(PlatformActorId.From(retiredAccountId));
        var survivor = TrustSubjectRef.From(PlatformActorId.From(survivorAccountId));
        var host = TrustSubjectRef.From(PlatformActorId.New());
        var tenantId = TenantId.New();
        Guid occurrenceId;

        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var occurrence = ActOccurrence.OpenOnSchedule(
                tenantId, SlotId.New(), host, new DateTimeOffset(2026, 10, 26, 18, 0, 0, TimeSpan.Zero), conductor: retired);
            ctx.ActOccurrences.Add(occurrence);
            await ctx.SaveChangesAsync();
            occurrenceId = occurrence.Id.Value;
        }

        await using (var ctx = new AttendanceDbContext(Options()))
        {
            await new ReassignAttendanceParticipantSubjectsOnMergeHandler(new ActOccurrenceRepository(ctx))
                .HandleAsync(
                    new ReassignAttendanceParticipantSubjectsOnMergeCommand(survivorAccountId, retiredAccountId),
                    CancellationToken.None);
        }

        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var reloaded = await new ActOccurrenceRepository(ctx)
                .FindAsync(new ActOccurrenceId(occurrenceId), tenantId, CancellationToken.None);
            Assert.NotNull(reloaded);
            Assert.Equal(survivor, reloaded!.Conductor);
        }
    }

    // The per-row conflict is two PARTS of one person in one roster; a retired conductor with no part has
    // nothing to collide with, so the occurrence is not skipped even when the survivor holds a part there.
    [Fact]
    public async Task Merge_RepointsTheRetiredConductor_WhenTheSurvivorHoldsAPartInTheSameOccurrence()
    {
        await using (var ctx = new AttendanceDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var survivorAccountId = Guid.NewGuid();
        var retiredAccountId = Guid.NewGuid();
        var retired = TrustSubjectRef.From(PlatformActorId.From(retiredAccountId));
        var survivor = TrustSubjectRef.From(PlatformActorId.From(survivorAccountId));
        var host = TrustSubjectRef.From(PlatformActorId.New());
        var tenantId = TenantId.New();
        Guid occurrenceId;

        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var occurrence = ActOccurrence.OpenOnSchedule(
                tenantId, SlotId.New(), host, new DateTimeOffset(2026, 10, 26, 18, 0, 0, TimeSpan.Zero), conductor: retired);
            occurrence.RecordStudentPresent(survivor, recordedBy: retired, CommitKind.Booked);
            ctx.ActOccurrences.Add(occurrence);
            await ctx.SaveChangesAsync();
            occurrenceId = occurrence.Id.Value;
        }

        await using (var ctx = new AttendanceDbContext(Options()))
        {
            await new ReassignAttendanceParticipantSubjectsOnMergeHandler(new ActOccurrenceRepository(ctx))
                .HandleAsync(
                    new ReassignAttendanceParticipantSubjectsOnMergeCommand(survivorAccountId, retiredAccountId),
                    CancellationToken.None);
        }

        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var reloaded = await new ActOccurrenceRepository(ctx)
                .FindAsync(new ActOccurrenceId(occurrenceId), tenantId, CancellationToken.None);
            Assert.NotNull(reloaded);
            Assert.Equal(survivor, reloaded!.Conductor);
            Assert.Equal(survivor, Assert.Single(reloaded.Parts, p => p.Role == ActRole.Student).RecordedBy);
        }
    }

    [Fact]
    public async Task Merge_RunTwiceAcrossFreshContexts_IsIdempotent()
    {
        await using (var ctx = new AttendanceDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var survivorAccountId = Guid.NewGuid();
        var retiredAccountId = Guid.NewGuid();
        var retired = TrustSubjectRef.From(PlatformActorId.From(retiredAccountId));
        var survivor = TrustSubjectRef.From(PlatformActorId.From(survivorAccountId));
        var tenantId = TenantId.New();

        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var occurrence = ActOccurrence.Open(tenantId, SlotId.New(), retired, DateTimeOffset.UtcNow.AddHours(1));
            ctx.ActOccurrences.Add(occurrence);
            await ctx.SaveChangesAsync();
        }

        var command = new ReassignAttendanceParticipantSubjectsOnMergeCommand(survivorAccountId, retiredAccountId);
        for (var i = 0; i < 2; i++)
        {
            await using var ctx = new AttendanceDbContext(Options());
            await new ReassignAttendanceParticipantSubjectsOnMergeHandler(new ActOccurrenceRepository(ctx))
                .HandleAsync(command, CancellationToken.None);
        }

        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var survivorOccurrences = await new ActOccurrenceRepository(ctx)
                .FindOpenOrClosingByParticipantSubjectAsync(survivor, CancellationToken.None);
            Assert.Single(survivorOccurrences);
            Assert.Equal(survivor, Assert.Single(survivorOccurrences[0].Parts, p => p.Role == ActRole.Host).Subject);
        }
    }
}
