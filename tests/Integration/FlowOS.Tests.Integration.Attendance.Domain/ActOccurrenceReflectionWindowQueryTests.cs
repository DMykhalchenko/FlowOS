// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Attendance.Domain;

// #8664 — the reflection inbox's pre-filter asks the aggregate's window (ActOccurrence.ReflectionWindowOpenAt),
// anchored on the END of the class. It used to anchor on SealedAt, which put the window's edge wherever the seal
// happened to land: an early seal lost up to the class length, and a late seal kept a window the aggregate had
// already closed. SealOnTimeout stamps the real seal instant, so the class ends are fixed instants far from it
// — one decades ahead of the seal (an early seal), one months behind it (a late seal) — and the query clock is
// a fixed instant measured from the class end.
[Trait("Category", "RequiresContainer")]
[Collection(AttendancePostgresCollection.Name)]
public sealed class ActOccurrenceReflectionWindowQueryTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset EndsLongAfterTheSeal = new(2099, 1, 1, 19, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset EndedLongBeforeTheSeal = new(2026, 1, 1, 19, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        var databaseName = $"attendance_reflection_window_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new AttendanceDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private DbContextOptions<AttendanceDbContext> Options() =>
        new DbContextOptionsBuilder<AttendanceDbContext>().UseNpgsql(_connectionString).Options;

    private static TrustSubjectRef ASubject() => TrustSubjectRef.From(PlatformActorId.New());

    [Fact]
    public async Task AnEarlySeal_KeepsItsWindowUntilFortyEightHoursAfterTheClassEnd()
    {
        var (tenant, student) = await AddSealedClassAsync(EndsLongAfterTheSeal);
        var inside = EndsLongAfterTheSeal + ActOccurrence.ReflectionWindow - TimeSpan.FromHours(1);
        var outside = EndsLongAfterTheSeal + ActOccurrence.ReflectionWindow + TimeSpan.FromHours(1);

        await using var ctx = new AttendanceDbContext(Options());
        var repository = new ActOccurrenceRepository(ctx);

        Assert.Single(await repository.FindSealedWithinReflectionWindowAsync(tenant, student, inside, CancellationToken.None));
        Assert.Single(await repository.FindSealedWithinReflectionWindowForSubjectAsync(student, inside, CancellationToken.None));
        Assert.Empty(await repository.FindSealedWithinReflectionWindowAsync(tenant, student, outside, CancellationToken.None));
        Assert.Empty(await repository.FindSealedWithinReflectionWindowForSubjectAsync(student, outside, CancellationToken.None));
    }

    [Fact]
    public async Task ALateSeal_DoesNotKeepAWindowTheAggregateHasClosed()
    {
        var (tenant, student) = await AddSealedClassAsync(EndedLongBeforeTheSeal);
        var inside = EndedLongBeforeTheSeal + ActOccurrence.ReflectionWindow - TimeSpan.FromHours(1);
        var outside = EndedLongBeforeTheSeal + ActOccurrence.ReflectionWindow + TimeSpan.FromHours(1);

        await using var ctx = new AttendanceDbContext(Options());
        var repository = new ActOccurrenceRepository(ctx);

        Assert.Single(await repository.FindSealedWithinReflectionWindowAsync(tenant, student, inside, CancellationToken.None));
        Assert.Single(await repository.FindSealedWithinReflectionWindowForSubjectAsync(student, inside, CancellationToken.None));
        Assert.Empty(await repository.FindSealedWithinReflectionWindowAsync(tenant, student, outside, CancellationToken.None));
        Assert.Empty(await repository.FindSealedWithinReflectionWindowForSubjectAsync(student, outside, CancellationToken.None));
    }

    [Fact]
    public async Task TheFilterAgreesWithTheAggregate_AtTheExactEdgeOfTheWindow()
    {
        var (tenant, student) = await AddSealedClassAsync(EndedLongBeforeTheSeal);
        var edge = EndedLongBeforeTheSeal + ActOccurrence.ReflectionWindow;

        await using var ctx = new AttendanceDbContext(Options());
        var repository = new ActOccurrenceRepository(ctx);

        var atTheEdge = Assert.Single(await repository.FindSealedWithinReflectionWindowAsync(tenant, student, edge, CancellationToken.None));
        Assert.True(atTheEdge.IsReflectionWindowOpen(edge));
        Assert.Empty(await repository.FindSealedWithinReflectionWindowAsync(tenant, student, edge + TimeSpan.FromTicks(10), CancellationToken.None));
        Assert.False(atTheEdge.IsReflectionWindowOpen(edge + TimeSpan.FromTicks(10)));
    }

    [Fact]
    public async Task AnActThatIsNotSealed_IsNotInTheInbox_EvenInsideTheWindow()
    {
        var tenant = TenantId.New();
        var host = ASubject();
        var student = ASubject();
        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var open = ActOccurrence.Open(tenant, SlotId.New(), host, EndedLongBeforeTheSeal);
            open.RecordStudentPresent(student, host, CommitKind.Booked);
            ctx.ActOccurrences.Add(open);
            await ctx.SaveChangesAsync();
        }

        var inside = EndedLongBeforeTheSeal + TimeSpan.FromHours(1);
        await using var read = new AttendanceDbContext(Options());
        var repository = new ActOccurrenceRepository(read);

        Assert.Empty(await repository.FindSealedWithinReflectionWindowAsync(tenant, student, inside, CancellationToken.None));
        Assert.Empty(await repository.FindSealedWithinReflectionWindowForSubjectAsync(student, inside, CancellationToken.None));
    }

    private async Task<(TenantId Tenant, TrustSubjectRef Student)> AddSealedClassAsync(DateTimeOffset classEnd)
    {
        var tenant = TenantId.New();
        var host = ASubject();
        var student = ASubject();
        await using var ctx = new AttendanceDbContext(Options());
        var occurrence = ActOccurrence.Open(tenant, SlotId.New(), host, classEnd);
        occurrence.RecordStudentPresent(student, host, CommitKind.Booked);
        occurrence.SealOnTimeout(new AlwaysAssembled());
        ctx.ActOccurrences.Add(occurrence);
        await ctx.SaveChangesAsync();
        return (tenant, student);
    }

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
}
