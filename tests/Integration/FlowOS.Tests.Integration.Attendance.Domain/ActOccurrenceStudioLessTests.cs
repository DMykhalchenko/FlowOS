// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace FlowOS.Tests.Integration.Attendance.Domain;

// DEC-364 / #7393 slice 2 — an occurrence may have no tenant, and the key over (slot, tenant) must still hold for it. Nothing opens such an
// occurrence yet, so the studio-less row is made the one way a row without a tenant can exist today: a normal occurrence whose tenant column is
// then set to NULL. A unique index treats NULLs as distinct, which is exactly the case an in-memory provider would pass and PostgreSQL would
// not — this runs against a real server on purpose, and the control proves it can answer «no» by letting the duplicate in without the clause.
[Trait("Category", "RequiresContainer")]
[Collection(AttendancePostgresCollection.Name)]
public sealed class ActOccurrenceStudioLessTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        var databaseName = $"attendance_studio_less_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new AttendanceDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private DbContextOptions<AttendanceDbContext> Options() =>
        new DbContextOptionsBuilder<AttendanceDbContext>().UseNpgsql(_connectionString).Options;

    private static TrustSubjectRef Host() => TrustSubjectRef.From(PlatformActorId.New());

    // Two occurrences of one slot under two DIFFERENT tenants (allowed), returned so a test can drop the tenant of either.
    private async Task<(ActOccurrenceId First, ActOccurrenceId Second, SlotId Slot)> TwoOccurrencesOfOneSlotAsync()
    {
        var slot = SlotId.New();
        await using var ctx = new AttendanceDbContext(Options());
        var first = ActOccurrence.Open(TenantId.New(), slot, Host(), DateTimeOffset.UtcNow.AddHours(1));
        var second = ActOccurrence.Open(TenantId.New(), slot, Host(), DateTimeOffset.UtcNow.AddHours(1));
        ctx.ActOccurrences.AddRange(first, second);
        await ctx.SaveChangesAsync();
        return (first.Id, second.Id, slot);
    }

    private async Task DropTheTenantOfAsync(ActOccurrenceId id)
    {
        await using var ctx = new AttendanceDbContext(Options());
        await ctx.Database.ExecuteSqlRawAsync("UPDATE attendance.act_occurrences SET tenant_id = NULL WHERE id = {0}", id.Value);
    }

    [Fact]
    public async Task AnOccurrenceWithNoTenant_IsReadAsNullTenant_AndNoTenantFindsItBySlot()
    {
        var (first, _, slot) = await TwoOccurrencesOfOneSlotAsync();
        await DropTheTenantOfAsync(first);

        await using var ctx = new AttendanceDbContext(Options());
        var stored = await ctx.ActOccurrences.AsNoTracking().SingleAsync(o => o.Id == first);

        Assert.Null(stored.TenantIdOrNull);
        Assert.Null(((INullableTenantOwned)stored).TenantId);
        // The view every tenant-scoped consumer reads fails loudly for it instead of answering with some tenant.
        var ex = Assert.Throws<InvalidOperationException>(() => stored.TenantId);
        Assert.Equal("attendance.tenant_id_not_applicable_for_studioless_occurrence", ex.Message);

        // Found by no tenant, so a tenant-scoped reader can never be handed a studio-less occurrence.
        Assert.Null(await new ActOccurrenceRepository(ctx).FindBySlotAsync(slot, TenantId.New(), CancellationToken.None));
        Assert.Null(await new ActOccurrenceRepository(ctx).FindAsync(first, TenantId.New(), CancellationToken.None));
    }

    [Fact]
    public async Task ASecondStudioLessOccurrenceOfTheSameSlot_IsRefusedByTheKey()
    {
        var (first, second, _) = await TwoOccurrencesOfOneSlotAsync();
        await DropTheTenantOfAsync(first);

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => DropTheTenantOfAsync(second));

        Assert.Contains("uq_act_occurrences_tenant_slot", ex.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheKeyIsTheOnlyThingThatRefusesTheStudioLessDuplicate()
    {
        await using (var ctx = new AttendanceDbContext(Options()))
        {
            await ctx.Database.ExecuteSqlRawAsync("DROP INDEX attendance.uq_act_occurrences_tenant_slot");
            await ctx.Database.ExecuteSqlRawAsync(
                "CREATE UNIQUE INDEX uq_act_occurrences_tenant_slot ON attendance.act_occurrences (tenant_id, slot_id)");
        }

        var (first, second, _) = await TwoOccurrencesOfOneSlotAsync();
        await DropTheTenantOfAsync(first);
        await DropTheTenantOfAsync(second);

        await using var read = new AttendanceDbContext(Options());
        Assert.Equal(2, await read.ActOccurrences.CountAsync(o => o.TenantIdOrNull == null));
    }

    [Fact]
    public async Task TwoOccurrencesOfTheSameSlotUnderDifferentTenants_StillCoexist()
    {
        var (first, second, _) = await TwoOccurrencesOfOneSlotAsync();

        await using var ctx = new AttendanceDbContext(Options());
        Assert.Equal(2, await ctx.ActOccurrences.CountAsync(o => o.Id == first || o.Id == second));
    }

    // DEC-364 / #7938 — the timeout sweep now returns the studio-less occurrence with a null tenant, and the control is the occurrence WITH a
    // tenant, which must still come back with its own: an «includes it» that dropped every tenanted row would pass for the wrong reason.
    [Fact]
    public async Task TheTimeoutSweep_ReturnsAStudioLessOccurrenceWithANullTenant_AndATenantedOneWithItsOwn()
    {
        var (first, second, _) = await TwoOccurrencesOfOneSlotAsync();
        await DropTheTenantOfAsync(first);
        var repository = new ActOccurrenceRepository(new AttendanceDbContext(Options()));

        var open = await repository.FindOpenPastGraceAsync(DateTimeOffset.UtcNow.AddDays(30), CancellationToken.None);

        Assert.Null(open.Single(o => o.OccurrenceId == first.Value).TenantId);
        Assert.NotNull(open.Single(o => o.OccurrenceId == second.Value).TenantId);
    }

    // #7932 / #7938 — the pending-reflections feed of a person answers with BOTH acts when one has no studio; the studio-less one carries a null
    // tenant instead of taking the whole feed down. The control is the tenanted act, which must still be offered with its tenant.
    [Fact]
    public async Task APersonsPendingReflections_OfferTheStudioLessAct_WithANullTenant()
    {
        var (withTenant, withoutTenant, student) = await TwoSealedActsOfOneStudentAsync();
        await DropTheTenantOfAsync(withoutTenant);

        await using var read = new AttendanceDbContext(Options());
        var pending = await new GetPendingReflectionsForSubjectQueryHandler(new ActOccurrenceRepository(read))
            .HandleAsync(new GetPendingReflectionsForSubjectQuery(student, DateTimeOffset.UtcNow), CancellationToken.None);

        Assert.NotNull(pending.Single(p => p.OccurrenceId == withTenant.Value).TenantId);
        Assert.Null(pending.Single(p => p.OccurrenceId == withoutTenant.Value).TenantId);
    }

    [Fact]
    public async Task TheProfileLists_IncludeAStudioLessSealedAct_WithANullTenant()
    {
        var (withTenant, withoutTenant, student) = await TwoSealedActsOfOneStudentAsync();
        await DropTheTenantOfAsync(withoutTenant);

        await using var read = new AttendanceDbContext(Options());
        var attended = await new ActOccurrenceRepository(read).ListAttendedBySubjectAsync(student, 12, CancellationToken.None);

        Assert.Equal(2, attended.Count);
        Assert.Single(attended, r => r.TenantId is null);
        Assert.Single(attended, r => r.TenantId is not null);
        _ = withTenant;
    }

    [Fact]
    public async Task TheConductedList_IncludesAStudioLessSealedAct_WithANullTenant()
    {
        var host = Host();
        var teacher = Host();
        var student = Host();
        ActOccurrenceId studioLess;
        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var act = SealedAct(TenantId.New(), host, teacher, student);
            ctx.ActOccurrences.Add(act);
            await ctx.SaveChangesAsync();
            studioLess = act.Id;
        }

        await DropTheTenantOfAsync(studioLess);

        await using var read = new AttendanceDbContext(Options());
        var conducted = await new ActOccurrenceRepository(read).ListConductedBySubjectAsync(teacher, 12, CancellationToken.None);

        Assert.Null(Assert.Single(conducted).TenantId);
    }

    // DEC-364 / #7393 slice d — the sweeper opens a studio-less class through the real handler. The at-least-once sweep opens the same slot twice: the second
    // call must find the first (FindBySlotAsync with a null tenant) and the NULLS NOT DISTINCT key must be what makes the pair unique in the table.
    [Fact]
    public async Task OpeningAStudioLessSlotTwice_LeavesOneRow()
    {
        var slot = SlotId.New();
        var teacher = Host();
        var end = DateTimeOffset.UtcNow.AddMinutes(30);

        Guid first;
        await using (var ctx = new AttendanceDbContext(Options()))
        {
            first = (await new OpenOccurrenceOnScheduleHandler(new ActOccurrenceRepository(ctx))
                .HandleAsync(new OpenOccurrenceOnScheduleCommand(null, slot, teacher, end, Conductor: teacher), CancellationToken.None)).OccurrenceId;
        }

        await using var again = new AttendanceDbContext(Options());
        var second = await new OpenOccurrenceOnScheduleHandler(new ActOccurrenceRepository(again))
            .HandleAsync(new OpenOccurrenceOnScheduleCommand(null, slot, teacher, end, Conductor: teacher), CancellationToken.None);

        Assert.True(second.AlreadyOpen);
        Assert.Equal(first, second.OccurrenceId);
        Assert.Equal(1, await again.ActOccurrences.CountAsync(o => o.SlotId == slot && o.TenantIdOrNull == null));
    }

    // The migration cannot be rolled back over a studio-less row: a zero-Guid tenant would file it under a tenant that does not exist. The control is the
    // same rollback with no such row, which must go through — a refusal that fired for every database would pass for the wrong reason.
    [Fact]
    public async Task RollingBackTheNullableTenant_IsRefusedOnlyWhileAStudioLessRowExists()
    {
        const string before = "20260927070636_AddParticipantPartMembership";
        var (first, _, _) = await TwoOccurrencesOfOneSlotAsync();
        await DropTheTenantOfAsync(first);

        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var ex = await Assert.ThrowsAnyAsync<Exception>(() => ctx.GetService<IMigrator>().MigrateAsync(before));
            Assert.Contains("studio-less rows", ex.ToString(), StringComparison.Ordinal);
        }

        await using (var ctx = new AttendanceDbContext(Options()))
            await ctx.Database.ExecuteSqlRawAsync("DELETE FROM attendance.act_occurrences WHERE tenant_id IS NULL");

        await using (var ctx = new AttendanceDbContext(Options()))
            await ctx.GetService<IMigrator>().MigrateAsync(before);
    }

    private async Task<(ActOccurrenceId WithTenant, ActOccurrenceId WithoutTenant, TrustSubjectRef Student)> TwoSealedActsOfOneStudentAsync()
    {
        var host = Host();
        var teacher = Host();
        var student = Host();
        await using var ctx = new AttendanceDbContext(Options());
        var a = SealedAct(TenantId.New(), host, teacher, student);
        var b = SealedAct(TenantId.New(), host, teacher, student);
        ctx.ActOccurrences.AddRange(a, b);
        await ctx.SaveChangesAsync();
        return (a.Id, b.Id, student);
    }

    private static ActOccurrence SealedAct(TenantId tenant, TrustSubjectRef host, TrustSubjectRef teacher, TrustSubjectRef student)
    {
        var occurrence = ActOccurrence.Open(tenant, SlotId.New(), host, DateTimeOffset.UtcNow.AddMinutes(-30));
        occurrence.RecordTeacherPresent(teacher, host);
        occurrence.RecordStudentPresent(student, host, CommitKind.Booked);
        occurrence.SealOnTimeout(new AlwaysAssembled());
        return occurrence;
    }

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
}
