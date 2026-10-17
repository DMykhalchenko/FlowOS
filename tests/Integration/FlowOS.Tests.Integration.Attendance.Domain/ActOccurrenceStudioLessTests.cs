// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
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

    [Fact]
    public async Task TheCrossTenantSweepsLeaveAStudioLessOccurrenceAlone_NotThrowOnIt()
    {
        var (first, _, _) = await TwoOccurrencesOfOneSlotAsync();
        await DropTheTenantOfAsync(first);
        var repository = () => new ActOccurrenceRepository(new AttendanceDbContext(Options()));

        // The timeout sweep needs a tenant to address its command; the studio-less one is timed out in a later slice (DEC-364 item 3). It must not
        // take the sweep for every other tenant down with it.
        var open = await repository().FindOpenPastGraceAsync(DateTimeOffset.UtcNow.AddDays(30), CancellationToken.None);

        Assert.DoesNotContain(open, o => o.OccurrenceId == first.Value);
        Assert.NotEmpty(open);
    }

    // #7932 — the pending-reflections feed of a person must keep answering when one of the acts they were at has no studio. The control is the same
    // person's act WITH a tenant: it must still be offered, or an empty answer would pass for the wrong reason.
    [Fact]
    public async Task APersonsPendingReflections_StillAnswer_WhenOneOfTheirActsHasNoStudio()
    {
        var host = Host();
        var teacher = Host();
        var student = Host();
        ActOccurrenceId withTenant;
        ActOccurrenceId withoutTenant;
        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var a = SealedAct(TenantId.New(), host, teacher, student);
            var b = SealedAct(TenantId.New(), host, teacher, student);
            ctx.ActOccurrences.AddRange(a, b);
            await ctx.SaveChangesAsync();
            withTenant = a.Id;
            withoutTenant = b.Id;
        }

        await DropTheTenantOfAsync(withoutTenant);

        await using var read = new AttendanceDbContext(Options());
        var repository = new ActOccurrenceRepository(read);
        var found = await repository.FindSealedWithinReflectionWindowForSubjectAsync(student, DateTimeOffset.UtcNow, CancellationToken.None);

        Assert.Contains(found, o => o.Id == withTenant);
        Assert.DoesNotContain(found, o => o.Id == withoutTenant);

        var pending = await new GetPendingReflectionsForSubjectQueryHandler(repository)
            .HandleAsync(new GetPendingReflectionsForSubjectQuery(student, DateTimeOffset.UtcNow), CancellationToken.None);
        Assert.DoesNotContain(pending, p => p.OccurrenceId == withoutTenant.Value);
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
