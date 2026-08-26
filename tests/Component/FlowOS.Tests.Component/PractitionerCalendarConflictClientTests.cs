// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #4471 — the two Web-client entry points Feature #4401's UI half wires up:
// EventDetailClient.HasCalendarConflictAsync (the practitioner's own view, GetPractitionerCalendarConflictsHandler.HandleAsync)
// and ScheduleAdminClient.HasPractitionerUnavailableConflictAsync (the studio-admin view, HandleForStudioAsync).
// Both compose Practitioner (busy blocks) with Scheduling (the instructor's own commitments) in the Web
// layer — neither module may reference the other — so these tests exercise the composition through fakes
// rather than a real EF-backed repository on either side.
public sealed class PractitionerCalendarConflictClientTests
{
    [Fact]
    public async Task EventDetailClient_HasCalendarConflictAsync_BusyBlockOverlapsSession_ReturnsTrue()
    {
        var tenantId = TenantId.New();
        var actorId = new PlatformActorId(Guid.NewGuid());
        var slotId = ScheduleSlotId.New();
        var start = DateTimeOffset.UtcNow.AddDays(1);
        var end = start.AddHours(1);
        var instructor = StudioInstructor.Create(tenantId, "Olena");
        instructor.LinkActor(actorId);

        var slots = new FakeScheduleSlotRepository([SeedSlot(tenantId, slotId, actorId, start, end, instructor.Id)]);
        var instructors = new FakeStudioInstructorRepository([instructor]);
        var busyBlocks = new FakeBusyBlockRepository([
            PractitionerCalendarBusyBlock.Create(actorId, PractitionerIntegrationId.New(), start.AddMinutes(-15), start.AddMinutes(15), DateTimeOffset.UtcNow)
        ]);
        var client = BuildEventDetailClient(slots, instructors, busyBlocks);

        var hasConflict = await client.HasCalendarConflictAsync(slotId.Value, actorId, start, end, CancellationToken.None);

        Assert.True(hasConflict);
    }

    [Fact]
    public async Task EventDetailClient_HasCalendarConflictAsync_NoBusyBlock_ReturnsFalse()
    {
        var tenantId = TenantId.New();
        var actorId = new PlatformActorId(Guid.NewGuid());
        var slotId = ScheduleSlotId.New();
        var start = DateTimeOffset.UtcNow.AddDays(1);
        var end = start.AddHours(1);
        var instructor = StudioInstructor.Create(tenantId, "Olena");
        instructor.LinkActor(actorId);

        var slots = new FakeScheduleSlotRepository([SeedSlot(tenantId, slotId, actorId, start, end, instructor.Id)]);
        var instructors = new FakeStudioInstructorRepository([instructor]);
        var busyBlocks = new FakeBusyBlockRepository([]);
        var client = BuildEventDetailClient(slots, instructors, busyBlocks);

        var hasConflict = await client.HasCalendarConflictAsync(slotId.Value, actorId, start, end, CancellationToken.None);

        Assert.False(hasConflict);
    }

    [Fact]
    public async Task ScheduleAdminClient_HasPractitionerUnavailableConflictAsync_InstructorConflicted_ReturnsTrue()
    {
        var tenantId = TenantId.New();
        var actorId = new PlatformActorId(Guid.NewGuid());
        var slotId = ScheduleSlotId.New();
        var start = DateTimeOffset.UtcNow.AddDays(1);
        var end = start.AddHours(1);
        var instructor = StudioInstructor.Create(tenantId, "Olena");
        instructor.LinkActor(actorId);

        var slots = new FakeScheduleSlotRepository([SeedSlot(tenantId, slotId, actorId, start, end, instructor.Id)]);
        var instructors = new FakeStudioInstructorRepository([instructor]);
        var busyBlocks = new FakeBusyBlockRepository([
            PractitionerCalendarBusyBlock.Create(actorId, PractitionerIntegrationId.New(), start.AddMinutes(-15), start.AddMinutes(15), DateTimeOffset.UtcNow)
        ]);
        var client = BuildScheduleAdminClient(slots, instructors, busyBlocks);

        var unavailable = await client.HasPractitionerUnavailableConflictAsync(tenantId, slotId.Value, CancellationToken.None);

        Assert.True(unavailable);
    }

    [Fact]
    public async Task ScheduleAdminClient_HasPractitionerUnavailableConflictAsync_NoInstructorAssigned_ReturnsFalse()
    {
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var start = DateTimeOffset.UtcNow.AddDays(1);
        var end = start.AddHours(1);

        var slots = new FakeScheduleSlotRepository([SeedSlot(tenantId, slotId, instructorActorId: null, start, end, instructorId: null)]);
        var client = BuildScheduleAdminClient(slots, new FakeStudioInstructorRepository([]), new FakeBusyBlockRepository([]));

        var unavailable = await client.HasPractitionerUnavailableConflictAsync(tenantId, slotId.Value, CancellationToken.None);

        Assert.False(unavailable);
    }

    [Fact]
    public async Task ScheduleAdminClient_HasPractitionerUnavailableConflictAsync_InstructorNotLinked_ReturnsFalse()
    {
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var start = DateTimeOffset.UtcNow.AddDays(1);
        var end = start.AddHours(1);
        // Not linked to a platform actor (DEC-032) — no personal calendar exists to conflict with.
        var instructor = StudioInstructor.Create(tenantId, "Olena");

        var slots = new FakeScheduleSlotRepository([SeedSlot(tenantId, slotId, instructorActorId: null, start, end, instructor.Id)]);
        var instructors = new FakeStudioInstructorRepository([instructor]);
        var client = BuildScheduleAdminClient(slots, instructors, new FakeBusyBlockRepository([]));

        var unavailable = await client.HasPractitionerUnavailableConflictAsync(tenantId, slotId.Value, CancellationToken.None);

        Assert.False(unavailable);
    }

    private static ScheduleSlot SeedSlot(
        TenantId tenantId, ScheduleSlotId slotId, PlatformActorId? instructorActorId, DateTimeOffset start, DateTimeOffset end, StudioInstructorId? instructorId = null)
    {
        var slot = ScheduleSlot.Create(tenantId, "Vinyasa Flow", new TimeRange(start, end), 10, "Vinyasa", HallId.New());
        SetId(slot, slotId);
        if (instructorId is { } id)
            slot.AssignInstructor(id);
        return slot;
    }

    private static void SetId(ScheduleSlot slot, ScheduleSlotId id)
        => typeof(ScheduleSlot).GetProperty(nameof(ScheduleSlot.Id))!.SetValue(slot, id);

    private static EventDetailClient BuildEventDetailClient(
        FakeScheduleSlotRepository slots, FakeStudioInstructorRepository instructors, FakeBusyBlockRepository busyBlocks)
    {
        // HasCalendarConflictAsync calls GetPractitionerCalendarConflictsHandler.HandleAsync directly — it
        // never touches GetEventDetailHandler, so only that handler's own dependency chain is registered.
        var services = new ServiceCollection();
        services.AddScoped<IScheduleSlotRepository>(_ => slots);
        services.AddScoped<IStudioInstructorRepository>(_ => instructors);
        services.AddScoped<IPractitionerCalendarBusyBlockRepository>(_ => busyBlocks);
        services.AddScoped<GetPractitionerCalendarBusyBlocksHandler>();
        services.AddScoped<GetTeacherCommitmentsHandler>();
        services.AddScoped<GetPractitionerCalendarConflictsHandler>();

        var provider = services.BuildServiceProvider();
        return new EventDetailClient(provider.GetRequiredService<IServiceScopeFactory>());
    }

    private static ScheduleAdminClient BuildScheduleAdminClient(
        FakeScheduleSlotRepository slots, FakeStudioInstructorRepository instructors, FakeBusyBlockRepository busyBlocks)
    {
        // HasPractitionerUnavailableConflictAsync calls only GetSlotForEditHandler, IStudioInstructorRepository
        // and GetPractitionerCalendarConflictsHandler — none of ScheduleAdminClient's other methods (halls,
        // bookings) are reachable from it, so only that chain is registered.
        var services = new ServiceCollection();
        services.AddScoped<IScheduleSlotRepository>(_ => slots);
        services.AddScoped<GetSlotForEditHandler>();
        services.AddScoped<IStudioInstructorRepository>(_ => instructors);
        services.AddScoped<IPractitionerCalendarBusyBlockRepository>(_ => busyBlocks);
        services.AddScoped<GetPractitionerCalendarBusyBlocksHandler>();
        services.AddScoped<GetTeacherCommitmentsHandler>();
        services.AddScoped<GetPractitionerCalendarConflictsHandler>();

        var provider = services.BuildServiceProvider();
        return new ScheduleAdminClient(provider.GetRequiredService<IServiceScopeFactory>());
    }

    private sealed class FakeScheduleSlotRepository(IReadOnlyList<ScheduleSlot> seeded) : IScheduleSlotRepository
    {
        public Task<ScheduleSlot?> FindAsync(ScheduleSlotId id, TenantId tenantId, CancellationToken ct)
            => Task.FromResult(seeded.FirstOrDefault(s => s.Id == id && s.TenantId == tenantId));
        public Task<ScheduleSlot?> FindByIdAsync(ScheduleSlotId id, CancellationToken ct)
            => Task.FromResult(seeded.FirstOrDefault(s => s.Id == id));
        public Task<IReadOnlyList<ScheduleSlot>> GetByTenantAsync(TenantId tenantId, int skip, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetByIdsAsync(TenantId tenantId, IReadOnlyCollection<ScheduleSlotId> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountByTenantAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByDateRangeAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByTenantIdsAndDateRangeAsync(IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetPublishedForFeedByTenantIdsAsync(IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlySet<TenantId>> ListTenantIdsWithBookingOpenSlotAsync(IReadOnlyCollection<TenantId> candidateTenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByInstructorIdsAsync(IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();

        // Mirrors the real repository's own filter (StartUtc >= from && StartUtc < to), see
        // ScheduleSlotRepository.GetByInstructorIdsAndDateRangeAsync — the exact boundary the callers
        // above rely on (passing [StartUtc, EndUtc) for a single session always includes it).
        public Task<IReadOnlyList<ScheduleSlot>> GetByInstructorIdsAndDateRangeAsync(IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<ScheduleSlot>>(seeded
                .Where(s => s.InstructorId.HasValue && instructorIds.Contains(s.InstructorId.Value)
                    && s.TimeRange.StartUtc >= from && s.TimeRange.StartUtc < to)
                .ToList());

        public Task<IReadOnlyList<ScheduleSlot>> GetAllBookingOpenByDateRangeAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetActiveByTenantAndDateRangeAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetOverlappingAsync(TenantId tenantId, DateTimeOffset startUtc, DateTimeOffset endUtc, HallId hallId, StudioInstructorId? instructorId, ScheduleSlotId? excludeSlotId, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(ScheduleSlot slot, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeBusyBlockRepository(IReadOnlyList<PractitionerCalendarBusyBlock> seeded) : IPractitionerCalendarBusyBlockRepository
    {
        public Task<IReadOnlyList<PractitionerCalendarBusyBlock>> GetByActorAndWindowAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PractitionerCalendarBusyBlock>>(seeded
                .Where(b => b.ActorId == actorId && b.StartUtc < to && from < b.EndUtc)
                .ToList());

        public Task ReplaceWindowAsync(PractitionerIntegrationId practitionerIntegrationId, DateTimeOffset windowStart, DateTimeOffset windowEnd, IReadOnlyList<PractitionerCalendarBusyBlock> fresh, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeStudioInstructorRepository(IReadOnlyList<StudioInstructor> seeded) : IStudioInstructorRepository
    {
        public Task<StudioInstructor?> FindAsync(StudioInstructorId id, TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructor>> GetByTenantAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructor>> GetByLinkedActorIdsAsync(IReadOnlyList<PlatformActorId> actorIds, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<StudioInstructor>>(seeded.Where(i => i.LinkedActorId.HasValue && actorIds.Contains(i.LinkedActorId.Value)).ToList());
        public Task<IReadOnlyList<StudioInstructor>> GetByIdsAsync(IReadOnlyList<StudioInstructorId> ids, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<StudioInstructor>>(seeded.Where(i => ids.Contains(i.Id)).ToList());
        public Task AddAsync(StudioInstructor instructor, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

}
