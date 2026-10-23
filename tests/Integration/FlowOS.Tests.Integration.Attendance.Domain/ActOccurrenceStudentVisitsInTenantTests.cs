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

// #8286 — the «Учні» list reads a studio's whole attended history in one flat query. It runs against a real
// Postgres because the shape that would have been the obvious one (an IN list over Parts.Subject) fails at
// query-compile time there and nowhere else (see CountConductedBySubjectsAsync).
[Trait("Category", "RequiresContainer")]
[Collection(AttendancePostgresCollection.Name)]
public sealed class ActOccurrenceStudentVisitsInTenantTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        var databaseName = $"attendance_student_visits_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new AttendanceDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private DbContextOptions<AttendanceDbContext> Options() =>
        new DbContextOptionsBuilder<AttendanceDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task ListStudentVisits_ReturnsPresentStudentsOfSealedOccurrencesOfThisTenant_ForBothKindsOfSubject()
    {
        var tenant = TenantId.New();
        var host = TrustSubjectRef.From(PlatformActorId.New());
        var account = TrustSubjectRef.From(PlatformActorId.New());
        var noAccount = TrustSubjectRef.From(tenant, new ClientId(Guid.NewGuid()));
        var slot = SlotId.New();
        await SealAsync(tenant, slot, host, account, noAccount);

        await using var ctx = new AttendanceDbContext(Options());
        var visits = await new ActOccurrenceRepository(ctx).ListStudentVisitsInTenantAsync(tenant, CancellationToken.None);

        Assert.Equal(2, visits.Count);
        Assert.Contains(visits, v => v.Subject == account && v.SlotId == slot.Value);
        Assert.Contains(visits, v => v.Subject == noAccount && v.SlotId == slot.Value);
        Assert.Contains(visits, v => v.Subject.Kind == TrustSubjectKind.TenantSurrogate);
    }

    [Fact]
    public async Task ListStudentVisits_DoesNotCount_ANotFulfilledStudent_TheTeacher_OrAnOccurrenceThatIsStillOpen()
    {
        var tenant = TenantId.New();
        var host = TrustSubjectRef.From(PlatformActorId.New());
        var teacher = TrustSubjectRef.From(PlatformActorId.New());
        var came = TrustSubjectRef.From(PlatformActorId.New());
        var missed = TrustSubjectRef.From(PlatformActorId.New());
        var sealedSlot = SlotId.New();
        var openSlot = SlotId.New();

        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var sealedOccurrence = ActOccurrence.Open(tenant, sealedSlot, host, EndOfClass, discipline: "yoga");
            sealedOccurrence.RecordTeacherPresent(teacher, host);
            sealedOccurrence.RecordStudentPresent(came, host, CommitKind.Booked);
            sealedOccurrence.ExpectPart(ActRole.Student, missed);
            sealedOccurrence.RecordPartNotFulfilled(host, ActRole.Student, missed);
            sealedOccurrence.SealOnTimeout(new AlwaysAssembled());
            ctx.ActOccurrences.Add(sealedOccurrence);

            var stillOpen = ActOccurrence.Open(tenant, openSlot, host, EndOfClass, discipline: "yoga");
            stillOpen.RecordStudentPresent(came, host, CommitKind.Booked);
            ctx.ActOccurrences.Add(stillOpen);
            await ctx.SaveChangesAsync();
        }

        await using var read = new AttendanceDbContext(Options());
        var visits = await new ActOccurrenceRepository(read).ListStudentVisitsInTenantAsync(tenant, CancellationToken.None);

        var only = Assert.Single(visits);
        Assert.Equal(came, only.Subject);
        Assert.Equal(sealedSlot.Value, only.SlotId);
    }

    [Fact]
    public async Task ListStudentVisits_NeverReturnsAnotherTenantsVisits()
    {
        var mine = TenantId.New();
        var theirs = TenantId.New();
        var host = TrustSubjectRef.From(PlatformActorId.New());
        var student = TrustSubjectRef.From(PlatformActorId.New());
        await SealAsync(theirs, SlotId.New(), host, student);

        await using var ctx = new AttendanceDbContext(Options());
        var visits = await new ActOccurrenceRepository(ctx).ListStudentVisitsInTenantAsync(mine, CancellationToken.None);

        Assert.Empty(visits);
    }

    private static readonly DateTimeOffset EndOfClass = new(2026, 9, 16, 19, 30, 0, TimeSpan.Zero);

    private async Task SealAsync(TenantId tenant, SlotId slot, TrustSubjectRef host, params TrustSubjectRef[] students)
    {
        await using var ctx = new AttendanceDbContext(Options());
        var occurrence = ActOccurrence.Open(tenant, slot, host, EndOfClass, discipline: "yoga");
        foreach (var student in students)
            occurrence.RecordStudentPresent(student, host, CommitKind.Booked);
        occurrence.SealOnTimeout(new AlwaysAssembled());
        ctx.ActOccurrences.Add(occurrence);
        await ctx.SaveChangesAsync();
    }

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
}
