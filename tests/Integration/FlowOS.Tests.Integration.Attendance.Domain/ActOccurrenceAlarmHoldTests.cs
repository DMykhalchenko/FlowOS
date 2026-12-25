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

// #7347 / DEC-229 item 6 — the timeout sweep's query adds the held time to the class's end in SQL (timestamptz + interval), which an in-memory fake would
// pass whatever the translation did. This runs against a real server; the control — an occurrence nobody held — proves the query can answer «yes».
[Trait("Category", "RequiresContainer")]
[Collection(AttendancePostgresCollection.Name)]
public sealed class ActOccurrenceAlarmHoldTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset End = new(2099, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"attendance_alarm_hold_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new AttendanceDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<AttendanceDbContext> Options() =>
        new DbContextOptionsBuilder<AttendanceDbContext>().UseNpgsql(_connectionString).Options;

    private async Task<(TenantId Tenant, SlotId Slot, ActOccurrenceId Id)> OpenAsync()
    {
        var tenant = TenantId.New();
        var slot = SlotId.New();
        await using var ctx = new AttendanceDbContext(Options());
        var occurrence = ActOccurrence.Open(tenant, slot, TrustSubjectRef.From(PlatformActorId.New()), End);
        ctx.ActOccurrences.Add(occurrence);
        await ctx.SaveChangesAsync();
        return (tenant, slot, occurrence.Id);
    }

    private async Task<HashSet<Guid>> OverdueAtAsync(DateTimeOffset cutoff)
    {
        await using var ctx = new AttendanceDbContext(Options());
        var refs = await new ActOccurrenceRepository(ctx).FindOpenPastGraceAsync(cutoff, CancellationToken.None);
        return refs.Select(r => r.OccurrenceId).ToHashSet();
    }

    private async Task HoldAsync(TenantId? tenant, SlotId slot, DateTimeOffset since)
    {
        await using var ctx = new AttendanceDbContext(Options());
        await new HoldOccurrenceForAlarmHandler(new ActOccurrenceRepository(ctx))
            .HandleAsync(new HoldOccurrenceForAlarmCommand(tenant, slot, since), CancellationToken.None);
    }

    private async Task ReleaseAsync(TenantId? tenant, SlotId slot, DateTimeOffset ended)
    {
        await using var ctx = new AttendanceDbContext(Options());
        await new ReleaseOccurrenceFromAlarmHandler(new ActOccurrenceRepository(ctx))
            .HandleAsync(new ReleaseOccurrenceFromAlarmCommand(tenant, slot, ended), CancellationToken.None);
    }

    [Fact]
    public async Task AnOccurrenceNobodyHeld_IsOverdueOnceItsEndHasPassed_TheControl()
    {
        var (_, _, id) = await OpenAsync();

        Assert.Contains(id.Value, await OverdueAtAsync(End));
        Assert.DoesNotContain(id.Value, await OverdueAtAsync(End.AddTicks(-1)));
    }

    [Fact]
    public async Task AHeldOccurrence_IsNotOverdue_HoweverLateTheCutoff()
    {
        var (tenant, slot, id) = await OpenAsync();

        await HoldAsync(tenant, slot, End.AddMinutes(-30));

        Assert.DoesNotContain(id.Value, await OverdueAtAsync(End.AddDays(365)));
    }

    [Fact]
    public async Task AfterTheAlarmEnds_TheEndOfTheClassMovesLaterByTheTimeItWasHeld()
    {
        var (tenant, slot, id) = await OpenAsync();
        await HoldAsync(tenant, slot, End);

        await ReleaseAsync(tenant, slot, End.AddHours(2));

        Assert.DoesNotContain(id.Value, await OverdueAtAsync(End.AddHours(2).AddTicks(-1)));
        Assert.Contains(id.Value, await OverdueAtAsync(End.AddHours(2)));
    }

    [Fact]
    public async Task AnAlarmOfOneTenant_DoesNotHoldAnotherTenantsOccurrence()
    {
        var (_, slot, id) = await OpenAsync();

        await HoldAsync(TenantId.New(), slot, End);

        Assert.Contains(id.Value, await OverdueAtAsync(End));
    }

    [Fact]
    public async Task AnOccurrenceWithNoTenant_IsHeldAndReleasedLikeAnyOther()
    {
        var (_, slot, id) = await OpenAsync();
        await using (var ctx = new AttendanceDbContext(Options()))
            await ctx.Database.ExecuteSqlRawAsync("UPDATE attendance.act_occurrences SET tenant_id = NULL WHERE id = {0}", id.Value);

        await HoldAsync(null, slot, End);
        Assert.DoesNotContain(id.Value, await OverdueAtAsync(End.AddDays(30)));

        await ReleaseAsync(null, slot, End.AddHours(1));
        Assert.Contains(id.Value, await OverdueAtAsync(End.AddHours(1)));
    }
}
