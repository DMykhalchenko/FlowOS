// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Localization;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #4905 — accepting a studio collaboration used to leave the teacher's followers with no way to learn
// about it (pull-only, no notification). The fix: a followed practitioner with no upcoming class and an
// active StudioInstructor link takes the row's existing no-upcoming-class sub-line slot instead of the
// generic «Поки без занять» fallback.
public sealed class FollowedPeopleFeedSourceTests
{
    private static readonly DateTimeOffset From = DateTimeOffset.UtcNow;
    private static readonly DateTimeOffset To = DateTimeOffset.UtcNow.AddDays(30);

    [Fact]
    public async Task GetAsync_FollowedPersonLinkedToStudio_NoUpcomingClass_SubLineNamesTheStudio()
    {
        var followerId = new PlatformActorId(Guid.NewGuid());
        var teacherActorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();

        var profile = PractitionerProfileDto.From(PractitionerProfile.Create(teacherActorId, "Демо Викладач"));

        var instructor = StudioInstructor.Create(tenantId, "Демо Викладач");
        instructor.LinkActor(teacherActorId);

        var tenant = Tenant.Create(tenantId, "Demo Studio", "demo-studio");

        var (sut, localizer) = Build(
            followed: [teacherActorId],
            profiles: new Dictionary<Guid, PractitionerProfileDto> { [teacherActorId.Value] = profile },
            slots: [],
            instructors: [instructor],
            tenants: new Dictionary<Guid, Tenant> { [tenantId.Value] = tenant });

        var rows = await sut.GetAsync(followerId, From, To, CancellationToken.None);

        var row = Assert.Single(rows);
        Assert.False(row.HasUpcoming);
        Assert.Equal(localizer["Feed.Practitioner.NowTeachesAt", "Demo Studio"].Value, ((IEventFeedItem)row).Title);
    }

    [Fact]
    public async Task GetAsync_FollowedPersonNotLinkedToAnyStudio_NoUpcomingClass_FallsBackToNoClasses()
    {
        var followerId = new PlatformActorId(Guid.NewGuid());
        var teacherActorId = new PlatformActorId(Guid.NewGuid());

        var profile = PractitionerProfileDto.From(PractitionerProfile.Create(teacherActorId, "Демо Викладач"));

        var (sut, localizer) = Build(
            followed: [teacherActorId],
            profiles: new Dictionary<Guid, PractitionerProfileDto> { [teacherActorId.Value] = profile },
            slots: [],
            instructors: [],
            tenants: new Dictionary<Guid, Tenant>());

        var rows = await sut.GetAsync(followerId, From, To, CancellationToken.None);

        var row = Assert.Single(rows);
        Assert.Equal(localizer["Feed.Practitioner.NoClasses"].Value, ((IEventFeedItem)row).Title);
    }

    private static (FollowedPeopleFeedSource Source, IStringLocalizer<PublicResource> Localizer) Build(
        IReadOnlyList<PlatformActorId> followed,
        IReadOnlyDictionary<Guid, PractitionerProfileDto> profiles,
        IReadOnlyList<PublicSlotDto> slots,
        IReadOnlyList<StudioInstructor> instructors,
        IReadOnlyDictionary<Guid, Tenant> tenants)
    {
        var edges = Substitute.For<IEdgeRepository>();
        edges.GetFollowedActorsAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(followed);

        var practitioners = Substitute.For<IPractitionerClient>();
        practitioners.GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(ci => profiles.GetValueOrDefault(ci.Arg<PlatformActorId>().Value));

        var slotRepo = Substitute.For<IScheduleSlotRepository>();
        slotRepo.GetAllBookingOpenByDateRangeAsync(Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<ScheduleSlot>)[]);

        var instructorRepo = Substitute.For<IStudioInstructorRepository>();
        instructorRepo.GetByLinkedActorIdsAsync(Arg.Any<IReadOnlyList<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns(instructors);

        var tenantRepo = Substitute.For<ITenantRepository>();
        tenantRepo.FindAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(ci => tenants.GetValueOrDefault(ci.Arg<TenantId>().Value));

        var bookingRepo = Substitute.For<IBookingRepository>();
        bookingRepo.CountConfirmedForSlotAsync(
                Arg.Any<TenantId>(), Arg.Any<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId>(), Arg.Any<CancellationToken>())
            .Returns(0);

        var taxonomyReader = Substitute.For<IDisciplineTaxonomyReader>();
        taxonomyReader.GetAll().Returns((IReadOnlyList<DisciplineTaxonomyEntry>)[]);

        var avatarClient = Substitute.For<IPersonAvatarClient>();
        avatarClient.GetManyAsync(Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyDictionary<Guid, string>)new Dictionary<Guid, string>());

        var services = new ServiceCollection();
        services.AddScoped(_ => edges);
        services.AddScoped(_ => practitioners);
        services.AddScoped(_ => slotRepo);
        services.AddScoped(_ => instructorRepo);
        services.AddScoped(_ => tenantRepo);
        services.AddScoped(_ => bookingRepo);
        services.AddScoped(_ => taxonomyReader);
        services.AddScoped(_ => avatarClient);
        services.AddScoped<GetPublicOpenSlotsHandler>();
        services.AddScoped<FlowOS.Modules.Scheduling.Application.Hiding.ISchedulingHiddenActors, AllVisibleSchedulingHiddenActors>();
        // Not disposed here — FollowedPeopleFeedSource opens its OWN child scope per call (ADR-0014)
        // and needs the root provider to outlive this method; the test process tears it down on exit.
        var provider = services.BuildServiceProvider();

        var localizer = Localizer();
        var source = new FollowedPeopleFeedSource(provider.GetRequiredService<IServiceScopeFactory>(), localizer);
        return (source, localizer);
    }

    // The REAL resource set — PublicResource is internal, and NSubstitute cannot proxy an
    // IStringLocalizer<T> over an internal T (no InternalsVisibleTo for the dynamic-proxy assembly).
    private static IStringLocalizer<PublicResource> Localizer()
    {
        var factory = new ResourceManagerStringLocalizerFactory(
            Microsoft.Extensions.Options.Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
            Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);
        return new StringLocalizer<PublicResource>(factory);
    }
}
