// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Attendance.Domain;

// #8652 — two writers load the same Open occurrence and each seals it. Before the row version both UPDATEs landed (the second
// overwrote the first) and both batches of events reached the outbox; the ledger then credited every edge twice. Runs against a real
// server on purpose: the check is Postgres's xmin, which no in-memory provider has.
[Trait("Category", "RequiresContainer")]
[Collection(AttendancePostgresCollection.Name)]
public sealed class ActOccurrenceConcurrentSealTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        var databaseName = $"attendance_concurrent_seal_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new AttendanceDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private DbContextOptions<AttendanceDbContext> Options() =>
        new DbContextOptionsBuilder<AttendanceDbContext>().UseNpgsql(_connectionString).Options;

    private static TrustSubjectRef Person() => TrustSubjectRef.From(PlatformActorId.New());

    private async Task<(TenantId Tenant, ActOccurrenceId Id, TrustSubjectRef Host)> OpenOccurrenceReadyToSealAsync()
    {
        var tenant = TenantId.New();
        var host = Person();
        var occurrence = ActOccurrence.Open(tenant, SlotId.New(), host, new DateTimeOffset(2026, 10, 26, 9, 0, 0, TimeSpan.Zero));
        occurrence.RecordTeacherPresent(Person(), host);
        occurrence.RecordStudentPresent(Person(), host, CommitKind.Booked);
        await using var ctx = new AttendanceDbContext(Options());
        ctx.ActOccurrences.Add(occurrence);
        await ctx.SaveChangesAsync();
        return (tenant, occurrence.Id, host);
    }

    [Fact]
    public async Task TwoWritersSealingTheSameOpenOccurrence_TheSecondSaveIsRefused()
    {
        var (tenant, id, host) = await OpenOccurrenceReadyToSealAsync();

        await using var firstCtx = new AttendanceDbContext(Options());
        await using var secondCtx = new AttendanceDbContext(Options());
        var first = new ActOccurrenceRepository(firstCtx);
        var second = new ActOccurrenceRepository(secondCtx);

        var firstCopy = await first.FindAsync(id, tenant, CancellationToken.None);
        var secondCopy = await second.FindAsync(id, tenant, CancellationToken.None);
        firstCopy!.Seal(host, new AlwaysAssembled());
        secondCopy!.Seal(host, new AlwaysAssembled());

        await first.SaveChangesAsync(CancellationToken.None);
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => second.SaveChangesAsync(CancellationToken.None));

        Assert.Equal(ActOccurrenceConflict.Code, refused.Message);
        Assert.Empty(secondCtx.ChangeTracker.Entries());
    }

    [Fact]
    public async Task TheLoserOfTheRace_OnRunAgain_FindsTheOccurrenceSealedAndRefusesWithoutAnotherSeal()
    {
        var (tenant, id, host) = await OpenOccurrenceReadyToSealAsync();

        await using var winnerCtx = new AttendanceDbContext(Options());
        var winner = await new ActOccurrenceRepository(winnerCtx).FindAsync(id, tenant, CancellationToken.None);

        await using var loserCtx = new AttendanceDbContext(Options());
        var loserRepository = new ActOccurrenceRepository(loserCtx);
        var loser = await loserRepository.FindAsync(id, tenant, CancellationToken.None);

        winner!.Seal(host, new AlwaysAssembled());
        await winnerCtx.SaveChangesAsync();

        loser!.Seal(host, new AlwaysAssembled());
        await Assert.ThrowsAsync<InvalidOperationException>(() => loserRepository.SaveChangesAsync(CancellationToken.None));

        var reloaded = await loserRepository.FindAsync(id, tenant, CancellationToken.None);
        var refused = Assert.Throws<InvalidOperationException>(() => reloaded!.Seal(host, new AlwaysAssembled()));
        Assert.Equal("act.occurrence_already_sealed", refused.Message);
    }

    [Fact]
    public async Task SequentialSavesOfOneOccurrence_AreNotRefused()
    {
        var (tenant, id, host) = await OpenOccurrenceReadyToSealAsync();

        await using var ctx = new AttendanceDbContext(Options());
        var repository = new ActOccurrenceRepository(ctx);
        var occurrence = await repository.FindAsync(id, tenant, CancellationToken.None);
        occurrence!.RecordStudentPresent(Person(), host, CommitKind.Booked);
        await repository.SaveChangesAsync(CancellationToken.None);

        occurrence.Seal(host, new AlwaysAssembled());
        await repository.SaveChangesAsync(CancellationToken.None);

        await using var verify = new AttendanceDbContext(Options());
        var stored = await new ActOccurrenceRepository(verify).FindAsync(id, tenant, CancellationToken.None);
        Assert.Equal(OccurrenceStatus.Sealed, stored!.Status);
    }

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
}
