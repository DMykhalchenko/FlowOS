using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Feed;
using FlowOS.Web.Profile;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #4936 / DEC-105/DEC-110 — "guest at THAT tenant" is per (actor, tenant): a practitioner can be a
// resident of one studio and a guest at another, so the join must scope the collaboration lookup to
// the row's own tenant rather than "has any Active collaboration anywhere".
public sealed class DiscoveryFeedSourceGuestInstructorTests
{
    private static readonly TenantId HostTenant = new(Guid.NewGuid());
    private static readonly TenantId OtherTenant = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly DateTimeOffset Later = Now.AddHours(1);
    private static readonly HallId Space = HallId.New();

    [Fact]
    public async Task InstructorWithActiveCollaborationAtThisTenant_IsMarkedGuest()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var collaboration = ActiveCollaborationAt(HostTenant, actorId);

        var result = await GetAsync(actorId, collaborations: [collaboration]);

        Assert.True(Assert.Single(result).IsGuest);
    }

    [Fact]
    public async Task InstructorWithActiveCollaborationAtADifferentTenant_IsNotMarkedGuestHere()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var collaboration = ActiveCollaborationAt(OtherTenant, actorId);

        var result = await GetAsync(actorId, collaborations: [collaboration]);

        Assert.False(Assert.Single(result).IsGuest);
    }

    [Fact]
    public async Task InstructorWithNoCollaboration_IsNotMarkedGuest()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());

        var result = await GetAsync(actorId, collaborations: []);

        Assert.False(Assert.Single(result).IsGuest);
    }

    [Fact]
    public async Task InstructorWithAnInvitedNotYetActiveCollaboration_IsNotMarkedGuest()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var invited = StudioCollaboration.Invite(HostTenant, actorId, PractitionerProfileId.New(), CollaborationParty.Studio(HostTenant));

        var result = await GetAsync(actorId, collaborations: [invited]);

        Assert.False(Assert.Single(result).IsGuest);
    }

    // #5740 / DEC-131 — the marker presumes the viewer is the studio's OUTSIDE audience (DEC-105's own
    // stated rationale). A viewer who operates the row's own tenant is never that audience, so a real
    // guest instructor there must still read as a resident to that one viewer.
    [Fact]
    public async Task InstructorWithActiveCollaborationAtTheViewersOwnTenant_IsNotMarkedGuest()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var collaboration = ActiveCollaborationAt(HostTenant, actorId);

        var result = await GetAsync(actorId, collaborations: [collaboration], viewerTenantId: HostTenant);

        Assert.False(Assert.Single(result).IsGuest);
    }

    [Fact]
    public async Task InstructorWithActiveCollaborationAtThisTenant_ViewerFromAnotherTenant_IsStillMarkedGuest()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var collaboration = ActiveCollaborationAt(HostTenant, actorId);

        var result = await GetAsync(actorId, collaborations: [collaboration], viewerTenantId: OtherTenant);

        Assert.True(Assert.Single(result).IsGuest);
    }

    private static StudioCollaboration ActiveCollaborationAt(TenantId tenant, PlatformActorId actorId)
    {
        var collaboration = StudioCollaboration.Invite(tenant, actorId, PractitionerProfileId.New(), CollaborationParty.Studio(tenant));
        collaboration.Accept(CollaborationParty.Practitioner(actorId));
        return collaboration;
    }

    // #9975, DEC-139 — the discovery feed lists a class through the public open-slots read, so a class led by a person hidden everywhere is not in it; the SAME feed with nobody hidden lists it (the control),
    // and a feed whose hiding projection is not seeded lists nothing.
    [Fact]
    public async Task AClassLedByAPersonHiddenEverywhere_IsNotInTheFeed_WhileTheSameClassWithNobodyHiddenIs()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());

        var visible = await GetAsync(actorId, collaborations: [], hidden: new AllVisibleSchedulingHiddenActors());
        var hidden = await GetAsync(actorId, collaborations: [], hidden: FixedSchedulingHiddenActors.Hiding(actorId));
        var notSeeded = await GetAsync(actorId, collaborations: [], hidden: FixedSchedulingHiddenActors.NotSeeded);

        Assert.Single(visible);
        Assert.Empty(hidden);
        Assert.Empty(notSeeded);
    }

    private static async Task<IReadOnlyList<DiscoverySlotFeedItemDto>> GetAsync(
        PlatformActorId instructorActorId, IReadOnlyList<StudioCollaboration> collaborations,
        TenantId? viewerTenantId = null,
        FlowOS.Modules.Scheduling.Application.Hiding.ISchedulingHiddenActors? hidden = null)
    {
        var instructor = StudioInstructor.Create(HostTenant, "Гостя");
        instructor.LinkActor(instructorActorId);

        var slot = ScheduleSlot.CreateHistoricalFixture(
            HostTenant, "Ранкова Хатха", new TimeRange(Now, Later), 10, "yoga", Space, instructor.Id);
        slot.OpenBooking();

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetAllBookingOpenByDateRangeAsync(default, default, default)
            .ReturnsForAnyArgs([slot]);

        var instructors = Substitute.For<IStudioInstructorRepository>();
        instructors.GetByIdsAsync(default!, default).ReturnsForAnyArgs([instructor]);

        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindAsync(HostTenant, Arg.Any<CancellationToken>())
            .Returns(Tenant.Create(HostTenant, "Простір Ко", "prostir-ko"));

        var halls = Substitute.For<IHallRepository>();
        halls.GetByTenantAsync(default!, default).ReturnsForAnyArgs([]);

        var profiles = Substitute.For<IPractitionerProfileRepository>();

        var collaborationRepo = Substitute.For<IStudioCollaborationRepository>();
        collaborationRepo.GetByActorAsync(instructorActorId, Arg.Any<CancellationToken>())
            .Returns(collaborations);

        var services = new ServiceCollection();
        services.AddScoped(_ => slots);
        services.AddScoped(_ => instructors);
        services.AddScoped(_ => tenants);
        services.AddScoped(_ => halls);
        services.AddScoped(_ => profiles);
        services.AddScoped(_ => collaborationRepo);
        services.AddScoped<GetPublicOpenSlotsHandler>();
        services.AddScoped<FlowOS.Modules.Scheduling.Application.Hiding.ISchedulingHiddenActors>(_ => hidden ?? new AllVisibleSchedulingHiddenActors());
        services.AddScoped<GetOwnPractitionerProfileHandler>();
        services.AddScoped<GetCollaborationsByActorHandler>();
        services.AddScoped(_ => Substitute.For<IDisciplineTaxonomyReader>());
        await using var provider = services.BuildServiceProvider();

        var source = new DiscoveryFeedSource(
            Substitute.For<IPersonAvatarClient>(),
            provider.GetRequiredService<IServiceScopeFactory>());

        return await source.GetAsync(Now.AddMinutes(-5), Later.AddDays(1), CancellationToken.None, viewerTenantId: viewerTenantId);
    }
}
