// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// TRC-ICAL-FEED-001 (#4403) — GetPublishedSessionsForFeed, the explicit cross-module contract the iCal
// feed endpoint (Task C) calls through.
public sealed class GetPublishedSessionsForFeedHandlerTests
{
    private static readonly TenantId TenantA = TenantId.New();
    private static readonly TenantId TenantB = TenantId.New();
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow.Date.AddDays(1).AddHours(12);
    private static readonly HallId Space = HallId.New();

    private static async Task<ScheduleSlot> CreateOpenSlotAsync(
        FakeScheduleSlotRepository repo, TenantId tenantId, DateTimeOffset start, string title = "Class")
    {
        var slot = ScheduleSlot.Create(tenantId, title, new TimeRange(start, start.AddHours(1)), 10, "Hatha", Space);
        await repo.AddAsync(slot, CancellationToken.None);
        slot.OpenBooking();
        await repo.SaveChangesAsync(CancellationToken.None);
        return slot;
    }

    [Fact]
    public async Task NoTenants_ReturnsEmpty()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new GetPublishedSessionsForFeedHandler(repo, NullLogger<GetPublishedSessionsForFeedHandler>.Instance);

        var result = await handler.HandleAsync(
            new GetPublishedSessionsForFeedQuery([], Now.AddDays(-7), Now.AddDays(90)),
            CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public async Task PublishedSlot_DefaultFlag_IsIncluded()
    {
        var repo = new FakeScheduleSlotRepository();
        await CreateOpenSlotAsync(repo, TenantA, Now.AddHours(1));

        var handler = new GetPublishedSessionsForFeedHandler(repo, NullLogger<GetPublishedSessionsForFeedHandler>.Instance);
        var result = await handler.HandleAsync(
            new GetPublishedSessionsForFeedQuery([TenantA], Now.AddDays(-7), Now.AddDays(90)),
            CancellationToken.None);

        Assert.Single(result);
    }

    [Fact]
    public async Task SlotExcludedFromFeed_IsNotReturned()
    {
        var repo = new FakeScheduleSlotRepository();
        var slot = await CreateOpenSlotAsync(repo, TenantA, Now.AddHours(1));
        slot.SetIncludeInPublicFeed(false);
        await repo.SaveChangesAsync(CancellationToken.None);

        var handler = new GetPublishedSessionsForFeedHandler(repo, NullLogger<GetPublishedSessionsForFeedHandler>.Instance);
        var result = await handler.HandleAsync(
            new GetPublishedSessionsForFeedQuery([TenantA], Now.AddDays(-7), Now.AddDays(90)),
            CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public async Task DraftSlot_IsNotReturned()
    {
        var repo = new FakeScheduleSlotRepository();
        var slot = ScheduleSlot.Create(TenantA, "Draft Class", new TimeRange(Now.AddHours(1), Now.AddHours(2)), 10, "Hatha", Space);
        await repo.AddAsync(slot, CancellationToken.None);

        var handler = new GetPublishedSessionsForFeedHandler(repo, NullLogger<GetPublishedSessionsForFeedHandler>.Instance);
        var result = await handler.HandleAsync(
            new GetPublishedSessionsForFeedQuery([TenantA], Now.AddDays(-7), Now.AddDays(90)),
            CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public async Task CancelledSlot_IsNotReturned()
    {
        var repo = new FakeScheduleSlotRepository();
        var slot = await CreateOpenSlotAsync(repo, TenantA, Now.AddHours(1));
        slot.Cancel("ops.cancelled", DateTimeOffset.UtcNow);
        await repo.SaveChangesAsync(CancellationToken.None);

        var handler = new GetPublishedSessionsForFeedHandler(repo, NullLogger<GetPublishedSessionsForFeedHandler>.Instance);
        var result = await handler.HandleAsync(
            new GetPublishedSessionsForFeedQuery([TenantA], Now.AddDays(-7), Now.AddDays(90)),
            CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public async Task WindowBoundaries_OutsideRange_IsExcluded()
    {
        var repo = new FakeScheduleSlotRepository();
        var from = Now;
        var to = Now.AddDays(1);

        // Starts before the window.
        await CreateOpenSlotAsync(repo, TenantA, from.AddMinutes(-1), "Too early");
        // Starts after the window.
        await CreateOpenSlotAsync(repo, TenantA, to.AddMinutes(1), "Too late");
        // Exactly on the boundaries — inclusive per the repository's [from, to] window.
        await CreateOpenSlotAsync(repo, TenantA, from, "On start boundary");

        var handler = new GetPublishedSessionsForFeedHandler(repo, NullLogger<GetPublishedSessionsForFeedHandler>.Instance);
        var result = await handler.HandleAsync(
            new GetPublishedSessionsForFeedQuery([TenantA], from, to),
            CancellationToken.None);

        Assert.Single(result);
        Assert.Equal("On start boundary", result[0].Title);
    }

    [Fact]
    public async Task OnlyIncludesRequestedTenants()
    {
        var repo = new FakeScheduleSlotRepository();
        await CreateOpenSlotAsync(repo, TenantA, Now.AddHours(1), "Studio A");
        await CreateOpenSlotAsync(repo, TenantB, Now.AddHours(1), "Studio B");

        var handler = new GetPublishedSessionsForFeedHandler(repo, NullLogger<GetPublishedSessionsForFeedHandler>.Instance);
        var result = await handler.HandleAsync(
            new GetPublishedSessionsForFeedQuery([TenantA], Now.AddDays(-7), Now.AddDays(90)),
            CancellationToken.None);

        Assert.Single(result);
        Assert.Equal("Studio A", result[0].Title);
    }

    // Blueprint error table: "Feed too large (> 500 sessions in window): Truncate to nearest 500, newest
    // first; log warning." 501 published sessions, each one hour apart from Now — truncation must keep
    // exactly 500 and drop the single oldest one.
    [Fact]
    public async Task MoreThan500PublishedSlots_TruncatesToNewest500()
    {
        var repo = new FakeScheduleSlotRepository();
        for (var i = 0; i < 501; i++)
        {
            await CreateOpenSlotAsync(repo, TenantA, Now.AddHours(i), $"Class {i}");
        }

        var handler = new GetPublishedSessionsForFeedHandler(repo, NullLogger<GetPublishedSessionsForFeedHandler>.Instance);
        var result = await handler.HandleAsync(
            new GetPublishedSessionsForFeedQuery([TenantA], Now.AddDays(-7), Now.AddDays(90)),
            CancellationToken.None);

        Assert.Equal(500, result.Count);
        Assert.DoesNotContain(result, s => s.Title == "Class 0");
        Assert.Contains(result, s => s.Title == "Class 500");
    }

    [Fact]
    public async Task Exactly500PublishedSlots_IsNotTruncated()
    {
        var repo = new FakeScheduleSlotRepository();
        for (var i = 0; i < 500; i++)
        {
            await CreateOpenSlotAsync(repo, TenantA, Now.AddHours(i), $"Class {i}");
        }

        var handler = new GetPublishedSessionsForFeedHandler(repo, NullLogger<GetPublishedSessionsForFeedHandler>.Instance);
        var result = await handler.HandleAsync(
            new GetPublishedSessionsForFeedQuery([TenantA], Now.AddDays(-7), Now.AddDays(90)),
            CancellationToken.None);

        Assert.Equal(500, result.Count);
        Assert.Contains(result, s => s.Title == "Class 0");
    }
}
