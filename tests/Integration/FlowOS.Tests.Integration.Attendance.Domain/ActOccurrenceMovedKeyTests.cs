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

// #7347 / DEC-385 — a class moved after an alarm closes its occurrence as Moved and the new time opens a NEW one for the same slot, so the unique key of a
// slot's occurrence must ignore the Moved row. Against a real server on purpose: a filtered unique index is what an in-memory provider cannot show. The
// control proves the key still holds for everything else — two live occurrences of one slot are still refused.
[Trait("Category", "RequiresContainer")]
[Collection(AttendancePostgresCollection.Name)]
public sealed class ActOccurrenceMovedKeyTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"attendance_moved_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new AttendanceDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<AttendanceDbContext> Options() =>
        new DbContextOptionsBuilder<AttendanceDbContext>().UseNpgsql(_connectionString).Options;

    private static readonly DateTimeOffset End = new(2099, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private static TrustSubjectRef Host() => TrustSubjectRef.From(PlatformActorId.New());

    [Fact]
    public async Task AMovedOccurrence_DoesNotBlockTheOccurrenceOfTheNewTime()
    {
        var tenant = TenantId.New();
        var slot = SlotId.New();

        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var opened = await new OpenActOccurrenceHandler(new ActOccurrenceRepository(ctx))
                .HandleAsync(new OpenActOccurrenceCommand(tenant, slot, Host(), End), CancellationToken.None);
            var repo = new ActOccurrenceRepository(ctx);
            await new MarkOccurrenceMovedHandler(repo).HandleAsync(new MarkOccurrenceMovedCommand(tenant, slot, End), CancellationToken.None);
            Assert.NotEqual(Guid.Empty, opened.OccurrenceId);
        }

        await using var again = new AttendanceDbContext(Options());
        var second = await new OpenActOccurrenceHandler(new ActOccurrenceRepository(again))
            .HandleAsync(new OpenActOccurrenceCommand(tenant, slot, Host(), End.AddDays(7)), CancellationToken.None);

        Assert.NotEqual(Guid.Empty, second.OccurrenceId);
        Assert.Equal(2, await again.ActOccurrences.CountAsync(o => o.SlotId == slot));
        Assert.Equal(1, await again.ActOccurrences.CountAsync(o => o.SlotId == slot && o.Status == OccurrenceStatus.Moved));
    }

    [Fact]
    public async Task TwoLiveOccurrencesOfOneSlot_AreStillRefused()
    {
        var tenant = TenantId.New();
        var slot = SlotId.New();
        await using var ctx = new AttendanceDbContext(Options());
        ctx.ActOccurrences.Add(ActOccurrence.Open(tenant, slot, Host(), End));
        await ctx.SaveChangesAsync();

        await using var rival = new AttendanceDbContext(Options());
        rival.ActOccurrences.Add(ActOccurrence.Open(tenant, slot, Host(), End));

        await Assert.ThrowsAsync<DbUpdateException>(() => rival.SaveChangesAsync());
    }
}
