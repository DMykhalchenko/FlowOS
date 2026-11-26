// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Attendance.Domain;

// #7555 (D34-S1 «Активність») — when each space of the operator's list last held and closed a class. A real PostgreSQL, because the query groups by
// a value-converted NULLABLE tenant column (a class with no studio has none) and `ids.Contains(...)` over it translates only there.
[Trait("Category", "RequiresContainer")]
[Collection(AttendancePostgresCollection.Name)]
public sealed class ActOccurrenceLastSealedAtTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        var databaseName = $"attendance_last_sealed_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new AttendanceDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private DbContextOptions<AttendanceDbContext> Options() =>
        new DbContextOptionsBuilder<AttendanceDbContext>().UseNpgsql(_connectionString).Options;

    private static TrustSubjectRef Person() => TrustSubjectRef.From(PlatformActorId.New());

    private async Task<DateTimeOffset?> HeldAsync(TenantId? tenant, bool seal)
    {
        var host = Person();
        var opened = new DateTimeOffset(2026, 10, 26, 9, 0, 0, TimeSpan.Zero);
        var occurrence = ActOccurrence.Open(tenant, SlotId.New(), host, opened);
        occurrence.RecordTeacherPresent(Person(), host);
        occurrence.RecordStudentPresent(Person(), host, CommitKind.Booked);
        if (seal)
            occurrence.Seal(host, new AlwaysAssembled());

        await using var ctx = new AttendanceDbContext(Options());
        ctx.ActOccurrences.Add(occurrence);
        await ctx.SaveChangesAsync();
        return occurrence.SealedAt;
    }

    [Fact]
    public async Task EachSpaceGetsItsLatestSealedClass_AnOpenOneAndASpaceWithNoneAreAbsent_AndAStudioLessClassBelongsToNoSpace()
    {
        var busy = TenantId.New();
        var onlyOpen = TenantId.New();
        var never = TenantId.New();
        await HeldAsync(busy, seal: true);
        var later = await HeldAsync(busy, seal: true);
        await HeldAsync(onlyOpen, seal: false);
        await HeldAsync(tenant: null, seal: true);

        await using var ctx = new AttendanceDbContext(Options());
        var last = await new ActOccurrenceRepository(ctx).LastSealedAtForTenantsAsync([busy, onlyOpen, never], CancellationToken.None);

        Assert.Equal([busy], last.Keys);
        Assert.NotNull(later);
        Assert.Equal(later!.Value.UtcDateTime, last[busy].UtcDateTime, TimeSpan.FromMilliseconds(1));
        Assert.Empty(await new ActOccurrenceRepository(ctx).LastSealedAtForTenantsAsync([], CancellationToken.None));
    }

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
}
