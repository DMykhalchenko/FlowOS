using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Relationships;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using BookingSubject = FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubject;

namespace FlowOS.Tests.Component;

// #5160 / DEC-118 / INV-REL-002 — AddEventParticipantToClientBaseHandler's caller since #2559. The
// payload is produced by SERIALIZING THE REAL BookingConfirmed EVENT (never hand-written JSON), matching
// OrderOnBookingConfirmedHandlerTests' own discipline: a fixture shaped to its own decoder proves nothing.
public sealed class AddEventParticipantOnVenuelessBookingConfirmedHandlerTests
{
    private readonly Guid _bookingId = Guid.NewGuid();
    private readonly Guid _slotId = Guid.NewGuid();

    [Fact]
    public async Task VenuelessBookingConfirmed_AddsParticipantToTeachersPortableClientBase()
    {
        var teacher = PlatformActorId.New();
        var participant = PlatformActorId.New();
        var profiles = new RecordingProfiles();
        var edges = new RecordingEdges();

        await Handler(VenuelessSlot(teacher), profiles, edges)
            .HandleAsync(Message(participant), CancellationToken.None);

        Assert.Single(edges.TeacherEdges);
        Assert.Equal(teacher, edges.TeacherEdges[0].TeacherId);
        Assert.Equal(participant, edges.TeacherEdges[0].StudentId);
        Assert.Single(profiles.Added);
        Assert.Equal(participant, profiles.Added[0].ActorId);
    }

    // Outbox delivery is at-least-once — a replay must not create a second edge or a second profile.
    // AddEventParticipantToClientBaseHandler already guarantees this internally (own unit tests); this
    // proves the WIRING carries it through, not just the domain handler in isolation.
    [Fact]
    public async Task Replay_IsIdempotent_NoDuplicateProfileOrEdge()
    {
        var teacher = PlatformActorId.New();
        var participant = PlatformActorId.New();
        var profiles = new RecordingProfiles();
        var edges = new RecordingEdges();
        var handler = Handler(VenuelessSlot(teacher), profiles, edges);
        var message = Message(participant);

        await handler.HandleAsync(message, CancellationToken.None);
        await handler.HandleAsync(message, CancellationToken.None);

        Assert.Single(edges.TeacherEdges);
        Assert.Single(profiles.Added);
    }

    // DEC-119 — the exact and only filter the Cmd Scope calls for: a tenant-scoped confirmation is
    // Payments'/CRM's event, not this one.
    [Fact]
    public async Task TenantScopedBookingConfirmed_IsIgnored()
    {
        var tenant = FlowOS.BuildingBlocks.Domain.Tenancy.TenantId.New();
        var edges = new RecordingEdges();

        await Handler(VenuelessSlot(PlatformActorId.New()), new RecordingProfiles(), edges)
            .HandleAsync(TenantScopedMessage(tenant), CancellationToken.None);

        Assert.Empty(edges.TeacherEdges);
    }

    // The slot may have been deleted between confirmation and drain — an outbox handler must skip, not
    // throw, over a data race (ADR-0015; mirrors OrderOnBookingConfirmedHandler's own "no slot" fallback).
    // #7480 — a practitioner's class in a studio's hall is booked by the student's own actor under the HALL's tenant. The filter is the
    // subject, not the tenant: the same StudentProfile + teacher→student edge is formed as for a venue-less class, and the studio's CRM
    // is never written. The payload is the REAL event a rented-hall booking raises.
    [Fact]
    public async Task RentedHallBookingConfirmed_AddsParticipantToTeachersPortableClientBase()
    {
        var teacher = PlatformActorId.New();
        var participant = PlatformActorId.New();
        var hall = FlowOS.BuildingBlocks.Domain.Tenancy.TenantId.New();
        var profiles = new RecordingProfiles();
        var edges = new RecordingEdges();
        var message = OutboxMessage.For(
            hall,
            "FlowOS.Modules.Booking.Domain.Events.BookingConfirmed",
            JsonSerializer.Serialize(new BookingConfirmed(
                hall, new BookingId(_bookingId), BookingSubject.OfActor(participant), new BookingSlotId(_slotId),
                MembershipId: null, IsTrial: false, new DateTimeOffset(2030, 1, 5, 9, 0, 0, TimeSpan.Zero))),
            new DateTimeOffset(2030, 1, 5, 9, 0, 0, TimeSpan.Zero));

        await Handler(VenuelessSlot(teacher), profiles, edges).HandleAsync(message, CancellationToken.None);

        Assert.Single(edges.TeacherEdges);
        Assert.Equal(teacher, edges.TeacherEdges[0].TeacherId);
        Assert.Equal(participant, edges.TeacherEdges[0].StudentId);
        Assert.Single(profiles.Added);
    }

    // #13848 — the owner of a class booked into it (another person leads it): the event is delivered, with no edge from a person to themselves.
    [Fact]
    public async Task TheOwnerBookedIntoTheirOwnClass_IsDeliveredWithNoEdge()
    {
        var teacher = PlatformActorId.New();
        var edges = new RecordingEdges();

        await Handler(VenuelessSlot(teacher), new RecordingProfiles(), edges)
            .HandleAsync(Message(teacher), CancellationToken.None);

        Assert.Empty(edges.TeacherEdges);
    }

    [Fact]
    public async Task MissingSlot_SkipsWithoutThrowing()
    {
        var edges = new RecordingEdges();

        await Handler(slot: null, new RecordingProfiles(), edges)
            .HandleAsync(Message(PlatformActorId.New()), CancellationToken.None);

        Assert.Empty(edges.TeacherEdges);
    }

    private AddEventParticipantOnVenuelessBookingConfirmedHandler Handler(
        ScheduleSlot? slot, IStudentProfileRepository profiles, IEdgeRepository edges)
    {
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>()).Returns(slot);

        var services = new ServiceCollection();
        services.AddSingleton(slots);
        services.AddSingleton(profiles);
        services.AddSingleton(edges);
        services.AddScoped<AddEventParticipantToClientBaseHandler>();
        var provider = services.BuildServiceProvider();

        return new AddEventParticipantOnVenuelessBookingConfirmedHandler(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<AddEventParticipantOnVenuelessBookingConfirmedHandler>.Instance);
    }

    private ScheduleSlot VenuelessSlot(PlatformActorId teacher)
    {
        var start = DateTimeOffset.UtcNow.AddDays(1);
        return ScheduleSlot.Create(
            tenantId: null, "Вуличне заняття", new TimeRange(start, start.AddHours(1)), 10, "Hatha",
            hallId: null, location: "Park", ownedBy: SlotOwner.Practitioner(teacher));
    }

    private OutboxMessage Message(PlatformActorId participant) =>
        OutboxMessage.For(
            tenantId: null,
            "FlowOS.Modules.Booking.Domain.Events.BookingConfirmed",
            JsonSerializer.Serialize(new BookingConfirmed(
                TenantIdOrNull: null,
                new BookingId(_bookingId),
                BookingSubject.OfActor(participant),
                new BookingSlotId(_slotId),
                MembershipId: null,
                IsTrial: false,
                DateTimeOffset.UtcNow)),
            DateTimeOffset.UtcNow);

    private OutboxMessage TenantScopedMessage(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenant) =>
        OutboxMessage.For(
            tenant,
            "FlowOS.Modules.Booking.Domain.Events.BookingConfirmed",
            JsonSerializer.Serialize(new BookingConfirmed(
                tenant,
                new BookingId(_bookingId),
                BookingSubject.OfClient(new FlowOS.Modules.Booking.Domain.ValueObjects.ClientId(Guid.NewGuid())),
                new BookingSlotId(_slotId),
                MembershipId: null,
                IsTrial: false,
                DateTimeOffset.UtcNow)),
            DateTimeOffset.UtcNow);

    private sealed class RecordingProfiles : IStudentProfileRepository
    {
        public List<StudentProfile> Added { get; } = [];

        public Task<StudentProfile?> FindAsync(FlowOS.Modules.Relationships.Domain.ValueObjects.StudentProfileId id, CancellationToken cancellationToken) =>
            Task.FromResult<StudentProfile?>(Added.SingleOrDefault(p => p.Id == id));

        public Task<StudentProfile?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
            Task.FromResult(Added.SingleOrDefault(p => p.ActorId == actorId));

        public Task<IReadOnlyList<StudentProfile>> GetContactOfferCandidatesAsync(int batchSize, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StudentProfile>>([]);

        public Task<IReadOnlyList<StudentProfile>> GetContactOffersDueAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StudentProfile>>([]);

        public Task AddAsync(StudentProfile profile, CancellationToken cancellationToken)
        {
            Added.Add(profile);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class RecordingEdges : IEdgeRepository
    {
        public List<TeacherStudentEdge> TeacherEdges { get; } = [];

        public Task<TeacherStudentEdge?> FindTeacherEdgeAsync(PlatformActorId teacher, PlatformActorId student, CancellationToken cancellationToken) =>
            Task.FromResult(TeacherEdges.SingleOrDefault(e => e.TeacherId == teacher && e.StudentId == student));

        public Task<IReadOnlyList<PlatformActorId>> GetStudentsForTeacherAsync(PlatformActorId teacherId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PlatformActorId>>([]);

        public Task<IReadOnlyList<PlatformActorId>> GetTeachersWithOpenChannelForStudentAsync(PlatformActorId studentId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PlatformActorId>>([]);

        public Task<IReadOnlyList<FlowOS.Modules.Relationships.Application.Queries.RecentStudentEdge>> GetRecentStudentsForTeacherAsync(PlatformActorId teacherId, int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FlowOS.Modules.Relationships.Application.Queries.RecentStudentEdge>>([]);

        public Task AddTeacherEdgeAsync(TeacherStudentEdge edge, CancellationToken cancellationToken)
        {
            TeacherEdges.Add(edge);
            return Task.CompletedTask;
        }

        public Task RemoveTeacherEdgeAsync(TeacherStudentEdge edge, CancellationToken cancellationToken)
        {
            TeacherEdges.Remove(edge);
            return Task.CompletedTask;
        }

        public Task<FlowOS.Modules.Relationships.Domain.Aggregates.FollowEdge?> FindFollowAsync(PlatformActorId follower, FlowOS.Modules.Relationships.Domain.ValueObjects.FollowedRef followed, CancellationToken cancellationToken) =>
            Task.FromResult<FlowOS.Modules.Relationships.Domain.Aggregates.FollowEdge?>(null);

        public Task<IReadOnlyList<PlatformActorId>> GetFollowedActorsAsync(PlatformActorId followerId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PlatformActorId>>([]);

        public Task<IReadOnlyList<PlatformActorId>> GetFollowersAsync(PlatformActorId followedId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PlatformActorId>>([]);

        public Task<bool> IsFollowingAsync(PlatformActorId follower, FlowOS.Modules.Relationships.Domain.ValueObjects.FollowedRef followed, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task<int> CountStudioFollowersAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId studio, CancellationToken cancellationToken) =>
            Task.FromResult(0);

        public Task<IReadOnlyList<FlowOS.BuildingBlocks.Domain.Tenancy.TenantId>> GetFollowedStudiosAsync(PlatformActorId followerId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FlowOS.BuildingBlocks.Domain.Tenancy.TenantId>>([]);

        public Task AddFollowAsync(FlowOS.Modules.Relationships.Domain.Aggregates.FollowEdge edge, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task RemoveFollowAsync(FlowOS.Modules.Relationships.Domain.Aggregates.FollowEdge edge, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<FlowOS.Modules.Relationships.Domain.Aggregates.FollowBlock?> FindFollowBlockAsync(PlatformActorId blocker, PlatformActorId blocked, CancellationToken cancellationToken) =>
            Task.FromResult<FlowOS.Modules.Relationships.Domain.Aggregates.FollowBlock?>(null);

        public Task<IReadOnlyList<PlatformActorId>> GetActorsBlockingAsync(PlatformActorId blockedId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PlatformActorId>>([]);

        public Task<IReadOnlyList<PlatformActorId>> GetBlockedByActorAsync(PlatformActorId blockerId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PlatformActorId>>([]);

        public Task<FlowOS.Modules.Relationships.Domain.Aggregates.FollowRefusal?> FindFollowRefusalAsync(PlatformActorId follower, PlatformActorId followed, CancellationToken cancellationToken) =>
            Task.FromResult<FlowOS.Modules.Relationships.Domain.Aggregates.FollowRefusal?>(null);

        public Task AddFollowRefusalAsync(FlowOS.Modules.Relationships.Domain.Aggregates.FollowRefusal refusal, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task RemoveFollowRefusalAsync(FlowOS.Modules.Relationships.Domain.Aggregates.FollowRefusal refusal, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task AddFollowBlockAsync(FlowOS.Modules.Relationships.Domain.Aggregates.FollowBlock block, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task RemoveFollowBlockAsync(FlowOS.Modules.Relationships.Domain.Aggregates.FollowBlock block, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
