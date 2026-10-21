// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #8265 / DEC-373 — the author's reader of request drafts, against a REAL database: it matches on the owner actor alone (a draft has no tenant), returns a draft with no time,
// and leaves every other slot out. Assertions are scoped to this test's own fresh ids by containment (the shared container holds sibling tests' rows).
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class HostingRequestDraftReaderTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;
    private readonly TenantId _studio = new(Guid.NewGuid());
    private readonly PlatformActorId _teacher = PlatformActorId.New();

    public HostingRequestDraftReaderTests(OutboxFixture db) => _db = db;

    private SchedulingDbContext Context() =>
        new(new DbContextOptionsBuilder<SchedulingDbContext>().UseNpgsql(_db.ConnectionString).Options);

    private async Task<ScheduleSlot> SeedAsync(ScheduleSlot slot)
    {
        await using var ctx = Context();
        var repo = new ScheduleSlotRepository(ctx);
        await repo.AddAsync(slot, CancellationToken.None);
        await repo.SaveChangesAsync(CancellationToken.None);
        return slot;
    }

    private static ScheduleSlot RequestDraft(PlatformActorId teacher, TenantId studio, DateTimeOffset? start) =>
        ScheduleSlot.CreateHostingRequestDraft(teacher, studio, "Гостьове заняття", start is { } s ? new TimeRange(s, s.AddHours(1)) : null);

    [Fact]
    public async Task TheAuthor_ReadsHerDrafts_DatedAndUndated_AndNobodyElseDoes()
    {
        var dated = await SeedAsync(RequestDraft(_teacher, _studio, DateTimeOffset.UtcNow.AddDays(3)));
        var undated = await SeedAsync(RequestDraft(_teacher, _studio, null));
        var someoneElses = await SeedAsync(RequestDraft(PlatformActorId.New(), _studio, DateTimeOffset.UtcNow.AddDays(3)));

        await using var ctx = Context();
        var repo = new ScheduleSlotRepository(ctx);
        var mine = await repo.ListHostingRequestDraftsAsync(_teacher, CancellationToken.None);

        Assert.Contains(mine, d => d.Id == dated.Id);
        Assert.Contains(mine, d => d.Id == undated.Id);
        Assert.DoesNotContain(mine, d => d.Id == someoneElses.Id);
        Assert.All(mine, d => Assert.True(d.IsHostingRequestDraft));
        Assert.Empty(await repo.ListHostingRequestDraftsAsync(PlatformActorId.New(), CancellationToken.None));
    }

    [Fact]
    public async Task AnOrdinaryDraftOfTheSameTeacher_IsNotARequestDraft()
    {
        var ordinary = await SeedAsync(ScheduleSlot.CreateDraft(
            tenantId: null, "Моє заняття", ownedBy: SlotOwner.Practitioner(_teacher), timeRange: null, capacity: null, discipline: null,
            hallId: null, instructorId: null, priceKopecks: null, description: null, format: FlowOS.BuildingBlocks.Domain.Online.ClassFormat.InPerson,
            meetingLink: null, organisedBy: SlotOrganizer.Self(_teacher), paymentTerms: null));

        await using var ctx = Context();
        var mine = await new ScheduleSlotRepository(ctx).ListHostingRequestDraftsAsync(_teacher, CancellationToken.None);

        Assert.DoesNotContain(mine, d => d.Id == ordinary.Id);
    }

    [Fact]
    public async Task TheNewestSavedDraftComesFirst()
    {
        var older = await SeedAsync(RequestDraft(_teacher, _studio, null));
        await Task.Delay(20);
        var newer = await SeedAsync(RequestDraft(_teacher, _studio, null));

        await using var ctx = Context();
        var mine = await new ScheduleSlotRepository(ctx).ListHostingRequestDraftsAsync(_teacher, CancellationToken.None);

        var ids = mine.Select(d => d.Id).ToList();
        Assert.True(ids.IndexOf(newer.Id) < ids.IndexOf(older.Id));
    }
}
