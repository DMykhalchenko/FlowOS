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

    // #10291 — the history replay walks the ids of sealed occurrences, every tenant and none, sealed before an instant; an open one is not
    // in it, and an instant before the seal leaves the sealed one out too.
    [Fact]
    public async Task ListSealedIds_ReturnsSealedOccurrencesOfEveryScope_SealedBeforeTheInstant_AndNoOpenOne()
    {
        var host = TrustSubjectRef.From(PlatformActorId.New());
        var studio = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, EndOfClass, discipline: "yoga");
        studio.RecordStudentPresent(TrustSubjectRef.From(PlatformActorId.New()), host, CommitKind.Booked);
        studio.SealOnTimeout(new AlwaysAssembled());
        var noStudio = ActOccurrence.Open(null, SlotId.New(), host, EndOfClass, discipline: "yoga");
        noStudio.RecordStudentPresent(TrustSubjectRef.From(PlatformActorId.New()), host, CommitKind.Booked);
        noStudio.SealOnTimeout(new AlwaysAssembled());
        var open = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, EndOfClass, discipline: "yoga");
        await using (var ctx = new AttendanceDbContext(Options()))
        {
            ctx.ActOccurrences.AddRange(studio, noStudio, open);
            await ctx.SaveChangesAsync();
        }

        await using var read = new AttendanceDbContext(Options());
        var repository = new ActOccurrenceRepository(read);
        var later = await repository.ListSealedIdsAsync(DateTimeOffset.MaxValue.AddDays(-1), CancellationToken.None);
        var before = await repository.ListSealedIdsAsync(studio.SealedAt!.Value.AddMinutes(-1), CancellationToken.None);

        Assert.Contains(studio.Id, later);
        Assert.Contains(noStudio.Id, later);
        Assert.DoesNotContain(open.Id, later);
        Assert.DoesNotContain(studio.Id, before);
        Assert.DoesNotContain(noStudio.Id, before);
    }

    // #7462 (DEC-268) — the overview of a space counts, per slot, the Students Present at a SEALED occurrence of this tenant. A slot with no sealed occurrence has no entry (no closed class is not a zero),
    // and a closed class nobody came to has a zero; the teacher, a part not fulfilled, and another tenant's class are not in the count.
    [Fact]
    public async Task CountPresentStudentsBySlots_CountsOnlyPresentStudentsOfSealedOccurrencesOfThisTenant()
    {
        var tenant = TenantId.New();
        var host = TrustSubjectRef.From(PlatformActorId.New());
        var teacher = TrustSubjectRef.From(PlatformActorId.New());
        var first = TrustSubjectRef.From(PlatformActorId.New());
        var second = TrustSubjectRef.From(PlatformActorId.New());
        var missed = TrustSubjectRef.From(PlatformActorId.New());
        var twoCame = SlotId.New();
        var nobodyCame = SlotId.New();
        var stillOpen = SlotId.New();
        var neverOpened = SlotId.New();
        var anotherTenants = SlotId.New();

        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var closed = ActOccurrence.Open(tenant, twoCame, host, EndOfClass, discipline: "yoga");
            closed.RecordTeacherPresent(teacher, host);
            closed.RecordStudentPresent(first, host, CommitKind.Booked);
            closed.RecordStudentPresent(second, host, CommitKind.Booked);
            closed.ExpectPart(ActRole.Student, missed);
            closed.RecordPartNotFulfilled(host, ActRole.Student, missed);
            closed.SealOnTimeout(new AlwaysAssembled());

            var empty = ActOccurrence.Open(tenant, nobodyCame, host, EndOfClass, discipline: "yoga");
            empty.RecordTeacherPresent(teacher, host);
            empty.SealOnTimeout(new AlwaysAssembled());

            var open = ActOccurrence.Open(tenant, stillOpen, host, EndOfClass, discipline: "yoga");
            open.RecordStudentPresent(first, host, CommitKind.Booked);

            var foreign = ActOccurrence.Open(TenantId.New(), anotherTenants, host, EndOfClass, discipline: "yoga");
            foreign.RecordStudentPresent(first, host, CommitKind.Booked);
            foreign.SealOnTimeout(new AlwaysAssembled());

            ctx.ActOccurrences.AddRange(closed, empty, open, foreign);
            await ctx.SaveChangesAsync();
        }

        await using var read = new AttendanceDbContext(Options());
        var counts = await new ActOccurrenceRepository(read).CountPresentStudentsBySlotsAsync(
            tenant, [twoCame.Value, nobodyCame.Value, stillOpen.Value, neverOpened.Value, anotherTenants.Value], CancellationToken.None);

        Assert.Equal(2, counts.Count);
        Assert.Equal(2, counts[twoCame.Value]);
        Assert.Equal(0, counts[nobodyCame.Value]);
    }

    // #7463 (DEC-269) — a leader's own class with no studio (DEC-364) has the null tenant; asked with null it is found, asked with a tenant it is not, and a tenant's class is not found by null.
    // The students are listed only for the slots and the tenant asked about — a studio's roster never leaks through another tenant's slot ids.
    [Fact]
    public async Task PresentStudentsBySlots_AreReadPerTenant_AndTheNullTenantIsTheClassesWithNoStudio()
    {
        var tenant = TenantId.New();
        var host = TrustSubjectRef.From(PlatformActorId.New());
        var first = TrustSubjectRef.From(PlatformActorId.New());
        var second = TrustSubjectRef.From(PlatformActorId.New());
        var studioSlot = SlotId.New();
        var noStudioSlot = SlotId.New();

        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var inStudio = ActOccurrence.Open(tenant, studioSlot, host, EndOfClass, discipline: "yoga");
            inStudio.RecordStudentPresent(first, host, CommitKind.Booked);
            inStudio.SealOnTimeout(new AlwaysAssembled());
            var noStudio = ActOccurrence.Open(null, noStudioSlot, host, EndOfClass, discipline: "yoga");
            noStudio.RecordStudentPresent(first, host, CommitKind.Booked);
            noStudio.RecordStudentPresent(second, host, CommitKind.Booked);
            noStudio.SealOnTimeout(new AlwaysAssembled());
            ctx.ActOccurrences.AddRange(inStudio, noStudio);
            await ctx.SaveChangesAsync();
        }

        await using var read = new AttendanceDbContext(Options());
        var repository = new ActOccurrenceRepository(read);
        var ids = new[] { studioSlot.Value, noStudioSlot.Value };

        var counts = await repository.CountPresentStudentsBySlotsAsync(null, ids, CancellationToken.None);
        var tenantCounts = await repository.CountPresentStudentsBySlotsAsync(tenant, ids, CancellationToken.None);
        var visits = await repository.ListPresentStudentsBySlotsAsync(null, ids, CancellationToken.None);
        var tenantVisits = await repository.ListPresentStudentsBySlotsAsync(tenant, ids, CancellationToken.None);

        Assert.Equal(2, Assert.Single(counts).Value);
        Assert.Equal(noStudioSlot.Value, Assert.Single(counts).Key);
        Assert.Equal(1, Assert.Single(tenantCounts).Value);
        Assert.Equal(2, visits.Count);
        Assert.All(visits, v => Assert.Equal(noStudioSlot.Value, v.SlotId));
        var only = Assert.Single(tenantVisits);
        Assert.Equal((first, studioSlot.Value), (only.Subject, only.SlotId));
        Assert.Empty(await repository.ListPresentStudentsBySlotsAsync(TenantId.New(), ids, CancellationToken.None));
        Assert.Empty(await repository.ListPresentStudentsBySlotsAsync(tenant, [], CancellationToken.None));
    }

    [Fact]
    public async Task CountPresentStudentsBySlots_ForNoSlots_IsEmpty()
    {
        await using var read = new AttendanceDbContext(Options());

        Assert.Empty(await new ActOccurrenceRepository(read).CountPresentStudentsBySlotsAsync(TenantId.New(), [], CancellationToken.None));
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
