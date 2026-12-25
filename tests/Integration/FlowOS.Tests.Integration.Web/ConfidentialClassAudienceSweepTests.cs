// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Scheduling;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #7671 — the hourly sweep reaches a class marked for an audience before the confidentiality flag went on. Only a real database translates the filter on the converted audiences column.
[Trait("Category", "RequiresContainer")]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001", Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class ConfidentialClassAudienceSweepTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Start = new(2100, 1, 4, 18, 0, 0, TimeSpan.Zero);
    private readonly SharedPostgresContainer _postgres = new();
    private DbContextOptions<SchedulingDbContext> _options = default!;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        var database = "flowos_audience_sweep_" + Guid.NewGuid().ToString("N");
        await _postgres.EnsureDatabaseAsync(database);
        var connectionString = _postgres.GetConnectionString(database);
        _options = new DbContextOptionsBuilder<SchedulingDbContext>().UseNpgsql(connectionString).Options;
        await using var db = new SchedulingDbContext(_options);
        await db.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync() => await _postgres.DisposeAsync();

    [Fact]
    public async Task TheSweep_StampsOnlyTheMarkedClasses_AndKeepsTheirAudiences()
    {
        var pregnant = Draft("audience.pregnant");
        var children = Draft("audience.children");
        var unmarked = Draft();
        await using (var db = new SchedulingDbContext(_options))
        {
            db.ScheduleSlots.AddRange(pregnant, children, unmarked);
            await db.SaveChangesAsync();
        }

        await using (var db = new SchedulingDbContext(_options))
        {
            var defaults = new ByAudience();
            Assert.Equal(1, await new ConfidentialClassStamper(db, defaults).StampClassAudiencesAsync(CancellationToken.None));
            // the neutral mark is not even read: the hourly sweep loads only what it can change
            Assert.Equal(1, defaults.Asked);
        }

        await using var read = new SchedulingDbContext(_options);
        var slots = await read.ScheduleSlots.AsNoTracking().ToDictionaryAsync(s => s.Id);
        Assert.True(slots[pregnant.Id].ConfidentialByDefault);
        Assert.Equal(["audience.pregnant"], slots[pregnant.Id].Audiences);
        Assert.False(slots[children.Id].ConfidentialByDefault);
        Assert.False(slots[unmarked.Id].ConfidentialByDefault);
        Assert.Empty(slots[unmarked.Id].Audiences);
    }

    private static ScheduleSlot Draft(params string[] audiences)
    {
        var slot = ScheduleSlot.CreateDraft(null, "Group", SlotOwner.Practitioner(PlatformActorId.New()), new TimeRange(Start, Start.AddHours(1)), 10, "Hatha");
        slot.SetAudiences(audiences);
        return slot;
    }

    private sealed class ByAudience : IConfidentialClassDefaults
    {
        public int Asked { get; private set; }

        public Task<bool> ForClassAsync(string? discipline, IReadOnlyList<string> classAudiences, Guid leaderActorId, CancellationToken cancellationToken)
        {
            Asked++;
            return Task.FromResult(classAudiences.Contains("audience.pregnant"));
        }
    }
}
