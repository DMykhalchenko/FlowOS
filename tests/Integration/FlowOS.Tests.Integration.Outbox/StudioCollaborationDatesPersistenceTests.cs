// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>#9801 — the two dates of a collaboration survive a real PostgreSQL round trip through accept, pause and resume, and a row from before them reads null.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class StudioCollaborationDatesPersistenceTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public StudioCollaborationDatesPersistenceTests(OutboxFixture db) => _db = db;

    private PractitionerDbContext Db() => new(new DbContextOptionsBuilder<PractitionerDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public async Task AcceptPauseResume_EachStepIsReadBackFromTheDatabase()
    {
        var actor = PlatformActorId.New();
        var tenant = TenantId.New();
        var studio = CollaborationParty.Studio(tenant);
        var practitioner = CollaborationParty.Practitioner(actor);
        var clock = new Clock(new DateTimeOffset(2026, 5, 12, 9, 0, 0, TimeSpan.Zero));
        var collaboration = StudioCollaboration.Invite(tenant, actor, PractitionerProfileId.New(), studio);

        await using (var db = Db())
        {
            db.StudioCollaborations.Add(collaboration);
            await db.SaveChangesAsync();
        }

        async Task<CollaborationDto> ReadAsync()
        {
            await using var read = Db();
            return CollaborationDto.From(await read.StudioCollaborations.AsNoTracking().SingleAsync(c => c.Id == collaboration.Id));
        }

        Assert.Null((await ReadAsync()).ActivatedAt);

        collaboration.Accept(practitioner, clock);
        await using (var db = Db()) { db.StudioCollaborations.Update(collaboration); await db.SaveChangesAsync(); }
        var active = await ReadAsync();
        Assert.Equal(clock.Now, active.ActivatedAt);
        Assert.Null(active.PausedAt);

        clock.Now = new DateTimeOffset(2026, 10, 20, 14, 0, 0, TimeSpan.Zero);
        collaboration.Pause(studio, clock);
        await using (var db = Db()) { db.StudioCollaborations.Update(collaboration); await db.SaveChangesAsync(); }
        var paused = await ReadAsync();
        Assert.Equal(clock.Now, paused.PausedAt);
        Assert.Equal(new DateTimeOffset(2026, 5, 12, 9, 0, 0, TimeSpan.Zero), paused.ActivatedAt);

        collaboration.Resume(studio);
        await using (var db = Db()) { db.StudioCollaborations.Update(collaboration); await db.SaveChangesAsync(); }
        Assert.Null((await ReadAsync()).PausedAt);
    }

    [Fact]
    public async Task ARowFromBeforeTheColumns_ReadsNull()
    {
        var actor = PlatformActorId.New();
        var tenant = TenantId.New();
        var collaboration = StudioCollaboration.Invite(tenant, actor, PractitionerProfileId.New(), CollaborationParty.Studio(tenant));
        await using (var db = Db()) { db.StudioCollaborations.Add(collaboration); await db.SaveChangesAsync(); }

        await using var raw = Db();
        await raw.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE practitioner.studio_collaborations SET status = {(int)CollaborationStatus.Active}, activated_at = NULL, paused_at = NULL WHERE id = {collaboration.Id.Value}");

        await using var read = Db();
        var dto = CollaborationDto.From(await read.StudioCollaborations.AsNoTracking().SingleAsync(c => c.Id == collaboration.Id));
        Assert.Equal("Active", dto.Status);
        Assert.Null(dto.ActivatedAt);
        Assert.Null(dto.PausedAt);
    }
}
