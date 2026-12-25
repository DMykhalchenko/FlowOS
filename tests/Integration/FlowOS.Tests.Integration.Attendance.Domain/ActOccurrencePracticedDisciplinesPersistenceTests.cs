// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Attendance.Domain;

// DEC-384 / #7345 — the practices of a class's parts are one jsonb list on the occurrence; '[]' (every row before the column) reads as just Discipline.
[Trait("Category", "RequiresContainer")]
[Collection(AttendancePostgresCollection.Name)]
public sealed class ActOccurrencePracticedDisciplinesPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset End = new(2099, 6, 1, 11, 0, 0, TimeSpan.Zero);
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"attendance_practiced_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = Context();
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private AttendanceDbContext Context()
        => new(new DbContextOptionsBuilder<AttendanceDbContext>().UseNpgsql(_connectionString).Options);

    private static async Task<ActOccurrence> RoundTripAsync(string? discipline, IReadOnlyList<string>? practiced, string connectionString)
    {
        var occurrence = ActOccurrence.Open(
            TenantId.New(), SlotId.New(), TrustSubjectRef.From(PlatformActorId.New()), End, discipline, practicedDisciplines: practiced);

        var options = new DbContextOptionsBuilder<AttendanceDbContext>().UseNpgsql(connectionString).Options;
        await using (var write = new AttendanceDbContext(options))
        {
            write.Set<ActOccurrence>().Add(occurrence);
            await write.SaveChangesAsync();
        }

        await using var read = new AttendanceDbContext(options);
        return await read.Set<ActOccurrence>().SingleAsync(o => o.Id == occurrence.Id);
    }

    [Fact]
    public async Task ThePracticesOfSeveralParts_RoundTrip_InOrder()
    {
        var loaded = await RoundTripAsync("yoga", ["yoga", "breathwork", "meditation"], _connectionString);

        Assert.Equal(["yoga", "breathwork", "meditation"], loaded.PracticedDisciplines);
        Assert.Equal(["yoga", "breathwork", "meditation"], loaded.CreditedDisciplines);
    }

    [Fact]
    public async Task AClassOfOnePractice_ReadsBackAsNoPartsAndCreditsItsDiscipline()
    {
        var loaded = await RoundTripAsync("yoga", null, _connectionString);

        Assert.Empty(loaded.PracticedDisciplines);
        Assert.Equal(["yoga"], loaded.CreditedDisciplines);
    }
}
