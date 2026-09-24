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

    public async Task InitializeAsync()
    {
        var databaseName = $"attendance_merge_repoint_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public Task DisposeAsync() => Task.CompletedTask;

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
