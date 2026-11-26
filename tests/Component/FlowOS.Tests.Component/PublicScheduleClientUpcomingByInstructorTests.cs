// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #5495 — GetUpcomingClassesByInstructorAsync's ORDER is now load-bearing, and nothing asserted it.
// The practitioner page's sticky CTA books `_sessions[0]` and prints that session's own date-time in
// its label, so a list that arrives in any other order does not fail: it books the wrong class and
// says the wrong time, with equal confidence, and no test or exception anywhere notices.
//
// The repository is deliberately made to return the slots in the WRONG order — that is what a
// database with no ORDER BY does, and returning them already sorted would let this test pass with the
// client's own OrderBy deleted.
public sealed class PublicScheduleClientUpcomingByInstructorTests
{
    [Fact]
    public async Task UpcomingClasses_AreOrderedByStart_EvenWhenTheRepositoryIsNot()
    {
        var tenant = Tenant.Create(TenantId.New(), "Синтез", "syntez");
        var actor = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(tenant.Id, "Маргарита");
        instructor.LinkActor(actor);

        var inThreeDays = Slot(tenant.Id, instructor.Id, "Пізня", DateTimeOffset.UtcNow.AddDays(3));
        var tomorrow = Slot(tenant.Id, instructor.Id, "Найближча", DateTimeOffset.UtcNow.AddDays(1));
        var inTwoDays = Slot(tenant.Id, instructor.Id, "Середня", DateTimeOffset.UtcNow.AddDays(2));

        using var harness = new Harness(tenant, [inThreeDays, tomorrow, inTwoDays], instructor);

        var sessions = await harness.Client.GetUpcomingClassesByInstructorAsync(actor.Value, CancellationToken.None);

        // The positive control lives in the same assertion: three rows came back, so an ordering that
        // "matches" cannot be a list the harness never populated.
        Assert.Equal(["Найближча", "Середня", "Пізня"], sessions.Select(s => s.Title));
        Assert.Equal(tomorrow.Id.Value, sessions[0].SlotId);
    }

    // #11449 — two classes of one teacher at one start: the sticky CTA books `_sessions[0]`, so the pair must keep one order between reads
    // whichever way the repository returns them (the slot id breaks the tie).
    [Fact]
    public async Task TwoClassesAtOneStart_KeepOneOrder_WhateverOrderTheRepositoryReturnsThem()
    {
        var tenant = Tenant.Create(TenantId.New(), "Синтез", "syntez");
        var actor = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(tenant.Id, "Маргарита");
        instructor.LinkActor(actor);
        var start = new DateTimeOffset(2099, 3, 2, 18, 0, 0, TimeSpan.Zero);
        var slots = Enumerable.Range(0, 4).Select(i => Slot(tenant.Id, instructor.Id, $"Клас {i}", start)).ToList();

        using var forward = new Harness(tenant, slots, instructor);
        using var backward = new Harness(tenant, [.. Enumerable.Reverse(slots)], instructor);
        var first = (await forward.Client.GetUpcomingClassesByInstructorAsync(actor.Value, CancellationToken.None)).Select(s => s.SlotId).ToList();
        var second = (await backward.Client.GetUpcomingClassesByInstructorAsync(actor.Value, CancellationToken.None)).Select(s => s.SlotId).ToList();

        Assert.Equal(4, first.Count);
        Assert.Equal(first, second);
        Assert.Equal(first.Order(), first);
    }

    // #6676 — a venue-less session has no TenantId and no roster instructor, so the only thing that says
    // whose class it is, is its owner. It must reach the practitioner's profile and book through the
    // slug-less door, and another practitioner's venue-less class must not leak onto this profile.
    [Fact]
    public async Task UpcomingClasses_IncludeTheOwnersVenuelessSession_AndRouteItThroughTheSlugLessDoor()
    {
        var tenant = Tenant.Create(TenantId.New(), "Синтез", "syntez");
        var actor = new PlatformActorId(Guid.NewGuid());
        var otherActor = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(tenant.Id, "Маргарита");
        instructor.LinkActor(actor);

        var studioClass = Slot(tenant.Id, instructor.Id, "У студії", DateTimeOffset.UtcNow.AddDays(2));
        var mineVenueless = VenuelessSlot(actor, "У парку", DateTimeOffset.UtcNow.AddDays(1));
        var othersVenueless = VenuelessSlot(otherActor, "Чуже", DateTimeOffset.UtcNow.AddDays(1));

        using var harness = new Harness(tenant, [studioClass, mineVenueless, othersVenueless], instructor);

        var sessions = await harness.Client.GetUpcomingClassesByInstructorAsync(actor.Value, CancellationToken.None);

        Assert.Equal(["У парку", "У студії"], sessions.Select(s => s.Title));
        Assert.Equal($"/events/{mineVenueless.Id.Value}/book", sessions[0].BookingHref);
        Assert.Null(sessions[0].StudioName);
        Assert.Equal($"/s/syntez/book/{studioClass.Id.Value}", sessions[1].BookingHref);
    }

    // #6678 — a hoteling class (held at a studio, owned by a practitioner) whose owner has no roster entry
    // there has no instructor, so it was found under nobody. It is the owner's class (DEC-094 rule 1/6): it
    // shows on the owner's profile, through the studio door, and never twice for one person who is both
    // its roster instructor and its owner.
    [Fact]
    public async Task UpcomingClasses_IncludeAHotelingClassByItsOwner_OnceEvenWhenOwnerIsAlsoTheInstructor()
    {
        var tenant = Tenant.Create(TenantId.New(), "Синтез", "syntez");
        var actor = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(tenant.Id, "Маргарита");
        instructor.LinkActor(actor);

        var hoteling = HotelingSlot(tenant.Id, instructorId: null, actor, "Оренда зали", DateTimeOffset.UtcNow.AddDays(1));
        var ownedAndTaught = HotelingSlot(tenant.Id, instructor.Id, actor, "Своє і веду", DateTimeOffset.UtcNow.AddDays(2));

        using var harness = new Harness(tenant, [hoteling, ownedAndTaught], instructor);

        var sessions = await harness.Client.GetUpcomingClassesByInstructorAsync(actor.Value, CancellationToken.None);

        Assert.Equal(["Оренда зали", "Своє і веду"], sessions.Select(s => s.Title));
        Assert.Equal($"/s/syntez/book/{hoteling.Id.Value}", sessions[0].BookingHref);
        Assert.Equal("Синтез", sessions[0].StudioName);
    }

    private static ScheduleSlot HotelingSlot(TenantId tenantId, StudioInstructorId? instructorId, PlatformActorId owner, string title, DateTimeOffset start)
    {
        var slot = ScheduleSlot.Create(
            tenantId, title, new TimeRange(start, start.AddHours(1)),
            capacity: 10, "yoga", hallId: null, instructorId: instructorId,
            ownedBy: SlotOwner.Practitioner(owner));
        slot.OpenBooking(silent: true);
        return slot;
    }

    private static ScheduleSlot VenuelessSlot(PlatformActorId owner, string title, DateTimeOffset start)
    {
        var slot = ScheduleSlot.Create(
            tenantId: null, title, new TimeRange(start, start.AddHours(1)),
            capacity: 10, "yoga", hallId: null, location: "Парк Шевченка",
            ownedBy: SlotOwner.Practitioner(owner));
        slot.OpenBooking(silent: true);
        return slot;
    }

    private static ScheduleSlot Slot(TenantId tenantId, StudioInstructorId instructorId, string title, DateTimeOffset start)
    {
        var slot = ScheduleSlot.Create(
            tenantId, title, new TimeRange(start, start.AddHours(1)),
            capacity: 10, "yoga", hallId: null, instructorId: instructorId);
        // Create() leaves a slot Draft, and the public projection only carries BookingOpen ones.
        slot.OpenBooking(silent: true);
        return slot;
    }

    // Same shape as PublicScheduleClientInstructorTests' harness (ADR-0014 — the client resolves
    // everything from a child scope, so the doubles go through a real ServiceProvider).
    private sealed class Harness : IDisposable
    {
        private readonly ServiceProvider _provider;

        public PublicScheduleClient Client { get; }

        public Harness(Tenant tenant, IReadOnlyList<ScheduleSlot> slots, StudioInstructor instructor)
        {
            var tenants = Substitute.For<ITenantRepository>();
            tenants.FindAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(call => Task.FromResult(((TenantId)call[0]) == tenant.Id ? tenant : null));

            var slotRepository = Substitute.For<IScheduleSlotRepository>();
            slotRepository.GetAllBookingOpenByDateRangeAsync(
                    Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(slots));

            var instructors = Substitute.For<IStudioInstructorRepository>();
            instructors.GetByIdsAsync(Arg.Any<IReadOnlyList<StudioInstructorId>>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyList<StudioInstructor>>([instructor]));

            var trialPolicies = Substitute.For<ITenantTrialPolicyRepository>();
            trialPolicies.FindByTenantAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<TenantTrialPolicy?>(null)!);

            var services = new ServiceCollection();
            services.AddScoped(_ => tenants);
            services.AddScoped(_ => slotRepository);
            services.AddScoped(_ => instructors);
            services.AddScoped(_ => trialPolicies);
            services.AddScoped<GetPublicOpenSlotsHandler>();
            services.AddScoped<FlowOS.Modules.Scheduling.Application.Hiding.ISchedulingHiddenActors, AllVisibleSchedulingHiddenActors>();
            services.AddScoped<GetTrialClassPolicyQueryHandler>();

            _provider = services.BuildServiceProvider();
            Client = new PublicScheduleClient(
                _provider.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<PublicScheduleClient>.Instance);
        }

        public void Dispose() => _provider.Dispose();
    }
}
