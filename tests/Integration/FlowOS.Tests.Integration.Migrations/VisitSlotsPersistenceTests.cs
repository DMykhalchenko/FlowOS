// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// D52-X44 (#13219) — a written-off visit is a participant part id; its class is found through the occurrence, in whichever space it was held. The EF translation is what this proves.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class VisitSlotsPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Ends = new(2026, 1, 10, 12, 0, 0, TimeSpan.Zero);
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_visits_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private AttendanceDbContext Context() => new(new DbContextOptionsBuilder<AttendanceDbContext>().UseNpgsql(_connectionString).Options);

    [Fact]
    public async Task EachPartId_AnswersTheSlotOfItsOwnClass_AcrossSpaces_AndAnUnknownIdIsAbsent()
    {
        var first = SlotId.New();
        var second = SlotId.New();
        ActOccurrence a = Open(TenantId.New(), first), b = Open(TenantId.New(), second);

        await using (var ctx = Context())
        {
            await ctx.Database.MigrateAsync();
            ctx.ActOccurrences.AddRange(a, b);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = Context())
        {
            var partA = a.Parts.Last().Id.Value;
            var partB = b.Parts.Last().Id.Value;

            var slots = await new ActOccurrenceRepository(ctx).FindSlotsOfPartsAsync([partA, partB, partB, Guid.NewGuid()], CancellationToken.None);

            Assert.Equal(2, slots.Count);
            Assert.Equal(first.Value, slots[partA]);
            Assert.Equal(second.Value, slots[partB]);
        }
    }

    private static ActOccurrence Open(TenantId tenant, SlotId slot)
    {
        var host = TrustSubjectRef.From(PlatformActorId.New());
        var occurrence = ActOccurrence.Open(tenant, slot, host, Ends);
        occurrence.RecordStudentPresent(TrustSubjectRef.From(PlatformActorId.New()), host, CommitKind.Booked);
        return occurrence;
    }
}
