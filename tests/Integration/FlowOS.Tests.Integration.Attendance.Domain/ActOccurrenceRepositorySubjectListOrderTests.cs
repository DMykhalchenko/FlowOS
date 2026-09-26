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

// #6364 — a profile's taught/attended list is a calendar, so it orders by when the class HAPPENED.
// It ordered by SealedAt, and a seal lands whenever the sweep, the host or the timeout gets to it, so
// a class sealed late jumped ahead of every class held after it. Each fixture below is sealed in the
// OPPOSITE order to its class time, so a seal-ordered query fails this test rather than passing it.
[Trait("Category", "RequiresContainer")]
[Collection(AttendancePostgresCollection.Name)]
public sealed class ActOccurrenceRepositorySubjectListOrderTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        var databaseName = $"attendance_subject_list_order_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new AttendanceDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private DbContextOptions<AttendanceDbContext> Options() =>
        new DbContextOptionsBuilder<AttendanceDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task ListConducted_OrdersByClassTime_NotBySealTime()
    {
        var host = TrustSubjectRef.From(PlatformActorId.New());
        var teacher = TrustSubjectRef.From(PlatformActorId.New());
        var student = TrustSubjectRef.From(PlatformActorId.New());
        var (earlier, later) = await SeedSealedInReverseClassOrderAsync(host, teacher, student);

        await using var ctx = new AttendanceDbContext(Options());
        var rows = await new ActOccurrenceRepository(ctx).ListConductedBySubjectAsync(teacher, 10, CancellationToken.None);

        Assert.Equal([later.Value, earlier.Value], rows.Select(r => r.SlotId));
        // Each class had one Present student; the teacher and host parts are not attendees.
        Assert.All(rows, r => Assert.Equal(1, r.PresentCount));
    }

    [Fact]
    public async Task ListAttended_OrdersByClassTime_NotBySealTime()
    {
        var host = TrustSubjectRef.From(PlatformActorId.New());
        var teacher = TrustSubjectRef.From(PlatformActorId.New());
        var student = TrustSubjectRef.From(PlatformActorId.New());
        var (earlier, later) = await SeedSealedInReverseClassOrderAsync(host, teacher, student);

        await using var ctx = new AttendanceDbContext(Options());
        var rows = await new ActOccurrenceRepository(ctx).ListAttendedBySubjectAsync(student, 10, CancellationToken.None);

        Assert.Equal([later.Value, earlier.Value], rows.Select(r => r.SlotId));
    }

    private async Task<(SlotId Earlier, SlotId Later)> SeedSealedInReverseClassOrderAsync(
        TrustSubjectRef host, TrustSubjectRef teacher, TrustSubjectRef student)
    {
        var tenantId = TenantId.New();
        var classEnd = new DateTimeOffset(2026, 9, 16, 19, 30, 0, TimeSpan.Zero);
        var earlier = SlotId.New();
        var later = SlotId.New();

        await using var ctx = new AttendanceDbContext(Options());
        // The LATER class is sealed first, the earlier one second — the order a late timeout seal produces.
        foreach (var (slot, end) in new[] { (later, classEnd.AddHours(4)), (earlier, classEnd) })
        {
            var occurrence = ActOccurrence.Open(tenantId, slot, host, end, discipline: "yoga");
            occurrence.RecordTeacherPresent(teacher, host);
            occurrence.RecordStudentPresent(student, host, CommitKind.Booked);
            occurrence.SealOnTimeout(new AlwaysAssembled());
            ctx.ActOccurrences.Add(occurrence);
            await ctx.SaveChangesAsync();
            await Task.Delay(5);
        }

        return (earlier, later);
    }

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
}
