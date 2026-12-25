// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Attendance.Domain;

// #7311 slice 2b — the class (slot id) of a SET of occurrences in one read, across tenants and without loading the aggregate, against the real
// server: occurrences of two studios and a studio-less one (DEC-364: a null tenant) answer together, and an id that names no occurrence is absent.
// The unit suite of the client uses a double of this interface; this runs the actual Contains over the converted struct id.
[Trait("Category", "RequiresContainer")]
[Collection(AttendancePostgresCollection.Name)]
public sealed class ActOccurrenceSlotLookupTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"attendance_slot_lookup_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new AttendanceDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<AttendanceDbContext> Options() =>
        new DbContextOptionsBuilder<AttendanceDbContext>().UseNpgsql(_connectionString).Options;

    private static ActOccurrence OccurrenceOf(TenantId tenant, SlotId slot) =>
        ActOccurrence.Open(tenant, slot, TrustSubjectRef.From(PlatformActorId.New()), DateTimeOffset.UtcNow.AddHours(1));

    [Fact]
    public async Task OccurrencesOfTwoStudiosAndAStudioLessOne_AnswerTogether_AndAnUnknownIdIsAbsent()
    {
        var slotA = SlotId.New();
        var slotB = SlotId.New();
        var slotC = SlotId.New();
        var first = OccurrenceOf(TenantId.New(), slotA);
        var second = OccurrenceOf(TenantId.New(), slotB);
        var studioLess = OccurrenceOf(TenantId.New(), slotC);
        var unknown = new ActOccurrenceId(Guid.NewGuid());

        await using (var write = new AttendanceDbContext(Options()))
        {
            write.ActOccurrences.AddRange(first, second, studioLess);
            await write.SaveChangesAsync();
            await write.Database.ExecuteSqlRawAsync("UPDATE attendance.act_occurrences SET tenant_id = NULL WHERE id = {0}", studioLess.Id.Value);
        }

        await using var read = new AttendanceDbContext(Options());
        var slots = await new ActOccurrenceSlotLookup(read).GetSlotIdsAsync([first.Id, second.Id, studioLess.Id, unknown], CancellationToken.None);

        Assert.Equal(3, slots.Count);
        Assert.Equal(slotA.Value, slots[first.Id]);
        Assert.Equal(slotB.Value, slots[second.Id]);
        Assert.Equal(slotC.Value, slots[studioLess.Id]);
        Assert.False(slots.ContainsKey(unknown));
    }

    [Fact]
    public async Task NoIds_IsAnEmptyAnswer()
    {
        await using var read = new AttendanceDbContext(Options());

        Assert.Empty(await new ActOccurrenceSlotLookup(read).GetSlotIdsAsync([], CancellationToken.None));
    }
}
