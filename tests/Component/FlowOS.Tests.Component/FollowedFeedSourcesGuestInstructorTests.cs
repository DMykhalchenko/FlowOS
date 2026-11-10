using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Feed;
using FlowOS.Web.Profile;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #5839 / DEC-131 — WorkspaceUpcomingSource (#5769, removed in #6368) was the only caller wired to pass viewerTenantId
// through DiscoveryFeedSource.GetAsync. FollowedStudiosFeedSource ("Обране"/«Актуальне» tracked legs)
// and FollowedActorsIntentFeedSource (the tracked-actor leg) reach the same guest-instructor eyebrow
// marker and were never wired — a host following or tracking into their own studio still saw «· гість»
// on their own class. These tests cover the pass-through, not IsGuestInstructor's own computation
// (already covered by DiscoveryFeedSourceGuestInstructorTests).
public sealed class FollowedFeedSourcesGuestInstructorTests
{
    private static readonly TenantId HostTenant = new(Guid.NewGuid());
    private static readonly TenantId OtherTenant = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly DateTimeOffset Later = Now.AddHours(1);
    private static readonly HallId Space = HallId.New();

    [Fact]
    public async Task FollowedStudiosFeedSource_ViewerOperatesTheRowsOwnTenant_SuppressesGuestMarker()
    {
        var result = await GetFollowedStudiosAsync(viewerTenantId: HostTenant);

        Assert.False(Assert.Single(result).IsGuest);
    }

    [Fact]
    public async Task FollowedStudiosFeedSource_ViewerOperatesADifferentTenant_StillMarksGuest()
    {
        var result = await GetFollowedStudiosAsync(viewerTenantId: OtherTenant);

        Assert.True(Assert.Single(result).IsGuest);
    }

    [Fact]
    public async Task FollowedStudiosFeedSource_NoViewerTenant_StillMarksGuest()
    {
        var result = await GetFollowedStudiosAsync(viewerTenantId: null);

        Assert.True(Assert.Single(result).IsGuest);
    }

    [Fact]
    public async Task FollowedActorsIntentFeedSource_ViewerOperatesTheRowsOwnTenant_SuppressesGuestMarker()
    {
        var result = await GetFollowedActorsIntentAsync(viewerTenantId: HostTenant);

        Assert.False(Assert.Single(result).IsGuest);
    }

    [Fact]
    public async Task FollowedActorsIntentFeedSource_ViewerOperatesADifferentTenant_StillMarksGuest()
    {
        var result = await GetFollowedActorsIntentAsync(viewerTenantId: OtherTenant);

        Assert.True(Assert.Single(result).IsGuest);
    }

    private static async Task<IReadOnlyList<DiscoverySlotFeedItemDto>> GetFollowedStudiosAsync(TenantId? viewerTenantId)
    {
        var followerId = new PlatformActorId(Guid.NewGuid());
        var instructorActorId = new PlatformActorId(Guid.NewGuid());

        var edges = Substitute.For<IEdgeRepository>();
        edges.GetFollowedStudiosAsync(followerId, Arg.Any<CancellationToken>()).Returns([HostTenant]);

        var provider = BuildProvider(instructorActorId, edges);
        var source = new FollowedStudiosFeedSource(provider.GetRequiredService<IServiceScopeFactory>());

        return await source.GetAsync(
            followerId, Now.AddMinutes(-5), Later.AddDays(1), CancellationToken.None, viewerTenantId: viewerTenantId);
    }

    private static async Task<IReadOnlyList<DiscoverySlotFeedItemDto>> GetFollowedActorsIntentAsync(TenantId? viewerTenantId)
    {
        var followerId = new PlatformActorId(Guid.NewGuid());
        var instructorActorId = new PlatformActorId(Guid.NewGuid());

        var edges = Substitute.For<IEdgeRepository>();
        edges.GetFollowedActorsAsync(followerId, Arg.Any<CancellationToken>()).Returns([instructorActorId]);

        var provider = BuildProvider(instructorActorId, edges);
        var source = new FollowedActorsIntentFeedSource(provider.GetRequiredService<IServiceScopeFactory>());

        return await source.GetAsync(
            followerId, Now.AddMinutes(-5), Later.AddDays(1), CancellationToken.None, viewerTenantId: viewerTenantId);
    }

    // Builds the scope-factory-rooted DI graph both feed sources resolve DiscoveryFeedSource (and its
    // own dependencies) from — one instructor, resident/active at HostTenant, teaching one open slot
    // there. Mirrors DiscoveryFeedSourceGuestInstructorTests' fixture.
    private static ServiceProvider BuildProvider(PlatformActorId instructorActorId, IEdgeRepository edges)
    {
        var instructor = StudioInstructor.Create(HostTenant, "Гостя");
        instructor.LinkActor(instructorActorId);

        var slot = ScheduleSlot.CreateHistoricalFixture(
            HostTenant, "Ранкова Хатха", new TimeRange(Now, Later), 10, "yoga", Space, instructor.Id);
        slot.OpenBooking();

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetAllBookingOpenByDateRangeAsync(default, default, default).ReturnsForAnyArgs([slot]);

        var instructors = Substitute.For<IStudioInstructorRepository>();
        instructors.GetByIdsAsync(default!, default).ReturnsForAnyArgs([instructor]);

        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindAsync(HostTenant, Arg.Any<CancellationToken>())
            .Returns(Tenant.Create(HostTenant, "Простір Ко", "prostir-ko"));

        var halls = Substitute.For<IHallRepository>();
        halls.GetByTenantAsync(default!, default).ReturnsForAnyArgs([]);

        var profiles = Substitute.For<IPractitionerProfileRepository>();

        var collaboration = StudioCollaboration.Invite(
            HostTenant, instructorActorId, PractitionerProfileId.New(), CollaborationParty.Studio(HostTenant));
        collaboration.Accept(CollaborationParty.Practitioner(instructorActorId));
        var collaborationRepo = Substitute.For<IStudioCollaborationRepository>();
        collaborationRepo.GetByActorAsync(instructorActorId, Arg.Any<CancellationToken>()).Returns([collaboration]);

        var services = new ServiceCollection();
        services.AddScoped(_ => edges);
        services.AddScoped(_ => slots);
        services.AddScoped(_ => instructors);
        services.AddScoped(_ => tenants);
        services.AddScoped(_ => halls);
        services.AddScoped(_ => profiles);
        services.AddScoped(_ => collaborationRepo);
        services.AddScoped<GetPublicOpenSlotsHandler>();
        services.AddScoped<FlowOS.Modules.Scheduling.Application.Hiding.ISchedulingHiddenActors, AllVisibleSchedulingHiddenActors>();
        services.AddScoped<GetOwnPractitionerProfileHandler>();
        services.AddScoped<GetCollaborationsByActorHandler>();
        services.AddScoped(_ => Substitute.For<IPersonAvatarClient>());
        services.AddScoped(_ => Substitute.For<IDisciplineTaxonomyReader>());
        services.AddScoped<DiscoveryFeedSource>();

        return services.BuildServiceProvider();
    }
}
