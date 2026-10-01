// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #4390 — StudioCollaboration.End() raised CollaborationEnded with zero subscribers, so a StudioInstructor
// roster row stayed LinkedActorId-set (selectable/bookable on the create-class form) indefinitely after
// the collaboration that consented to the link actually ended.
public sealed class CollaborationEndedInstructorUnlinkHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();

    [Fact]
    public async Task HandleAsync_LinkedUnreferencedRow_RemovesIt()
    {
        var actor = PlatformActorId.New();
        var roster = new FakeStudioInstructorRepository();
        var instructor = StudioInstructor.Create(Tenant, "Departing Teacher");
        instructor.LinkActor(actor);
        roster.All.Add(instructor);
        var handler = Build(roster);

        await handler.HandleAsync(Message(actor), CancellationToken.None);

        Assert.Empty(roster.All);
    }

    [Fact]
    public async Task HandleAsync_LinkedRowStillReferencedByAClass_UnlinksItAndKeepsIt()
    {
        var actor = PlatformActorId.New();
        var roster = new FakeStudioInstructorRepository();
        var instructor = StudioInstructor.Create(Tenant, "Departing Teacher");
        instructor.LinkActor(actor);
        roster.All.Add(instructor);
        var handler = Build(roster, referenced: true);

        await handler.HandleAsync(Message(actor), CancellationToken.None);

        Assert.Null(roster.All.Single().LinkedActorId);
    }

    [Fact]
    public async Task HandleAsync_Redelivered_DoesNotThrowOnTheSecondDelivery()
    {
        var actor = PlatformActorId.New();
        var roster = new FakeStudioInstructorRepository();
        var instructor = StudioInstructor.Create(Tenant, "Departing Teacher");
        instructor.LinkActor(actor);
        roster.All.Add(instructor);
        var handler = Build(roster);

        await handler.HandleAsync(Message(actor), CancellationToken.None);
        await handler.HandleAsync(Message(actor), CancellationToken.None);

        Assert.Empty(roster.All);
    }

    [Fact]
    public async Task HandleAsync_NoRosterRowLinkedToTheActor_DoesNothing()
    {
        var actor = PlatformActorId.New();
        var roster = new FakeStudioInstructorRepository();
        var handler = Build(roster);

        await handler.HandleAsync(Message(actor), CancellationToken.None);

        Assert.Empty(roster.All);
    }

    [Fact]
    public async Task HandleAsync_ActorLinkedInADifferentTenant_LeavesThatRowLinked()
    {
        var actor = PlatformActorId.New();
        var roster = new FakeStudioInstructorRepository();
        var otherTenantInstructor = StudioInstructor.Create(TenantId.New(), "Other Studio's Teacher");
        otherTenantInstructor.LinkActor(actor);
        roster.All.Add(otherTenantInstructor);
        var handler = Build(roster);

        await handler.HandleAsync(Message(actor), CancellationToken.None);

        Assert.Equal(actor, roster.All.Single().LinkedActorId);
    }

    private static CollaborationEndedInstructorUnlinkHandler Build(FakeStudioInstructorRepository roster, bool referenced = false)
    {
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.ExistsForInstructorAsync(default, default, default).ReturnsForAnyArgs(referenced);
        var recurring = Substitute.For<IRecurringScheduleRepository>();
        recurring.ExistsForInstructorAsync(default, default, default).ReturnsForAnyArgs(false);

        var services = new ServiceCollection();
        services.AddSingleton<IStudioInstructorRepository>(roster);
        services.AddSingleton(slots);
        services.AddSingleton(recurring);
        services.AddScoped<DeleteStudioInstructorHandler>();
        var provider = services.BuildServiceProvider();

        return new CollaborationEndedInstructorUnlinkHandler(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<CollaborationEndedInstructorUnlinkHandler>.Instance);
    }

    private static OutboxMessage Message(PlatformActorId actor) =>
        OutboxMessage.For(
            Tenant,
            "FlowOS.Modules.Practitioner.Domain.Events.CollaborationEnded",
            JsonSerializer.Serialize(new
            {
                CollaborationId = new { Value = Guid.NewGuid() },
                TenantId = new { Value = Tenant.Value },
                PractitionerActorId = new { Value = actor.Value },
                ReasonCode = "practitioner_left",
                OccurredAt = DateTimeOffset.UtcNow,
            }),
            DateTimeOffset.UtcNow);

    private sealed class FakeStudioInstructorRepository : IStudioInstructorRepository
    {
        public List<StudioInstructor> All { get; } = [];

        public Task<StudioInstructor?> FindAsync(FlowOS.Modules.Scheduling.Domain.ValueObjects.StudioInstructorId id, TenantId tenantId, CancellationToken ct)
            => Task.FromResult(All.FirstOrDefault(i => i.Id == id && i.TenantId == tenantId));
        public Task<IReadOnlyList<StudioInstructor>> GetByTenantAsync(TenantId tenantId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<StudioInstructor>>(All.Where(i => i.TenantId == tenantId).ToList());
        public Task<IReadOnlyList<StudioInstructor>> GetByLinkedActorIdsAsync(IReadOnlyList<PlatformActorId> actorIds, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<StudioInstructor>>(All.Where(i => i.LinkedActorId.HasValue && actorIds.Contains(i.LinkedActorId.Value)).ToList());
        public Task<IReadOnlyList<StudioInstructor>> GetByIdsAsync(IReadOnlyList<FlowOS.Modules.Scheduling.Domain.ValueObjects.StudioInstructorId> ids, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<StudioInstructor>>(All.Where(i => ids.Contains(i.Id)).ToList());
        public Task AddAsync(StudioInstructor instructor, CancellationToken ct) { All.Add(instructor); return Task.CompletedTask; }
        public Task RemoveAsync(StudioInstructor instructor, CancellationToken ct) { All.Remove(instructor); return Task.CompletedTask; }
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }
}
