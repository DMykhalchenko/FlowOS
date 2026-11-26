using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Localization;
using FlowOS.Web.Profile;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #3966 — a booking-open class tagged with a discipline the student chose was invisible in Discover
// whenever the TEACHER had not personally declared that discipline on their practitioner profile, even
// though the storefront and the booking path treat the class's own tag as authoritative. Reproduced live
// on staging: demo-stand published five booking-open Hatha classes taught by an instructor who had
// declared Bikram/Pilates/Flow but not Hatha — invisible in Discover, bookable through the storefront.
public sealed class PractitionerDiscoveryFeedSourceTests
{
    private static readonly DateTimeOffset From = DateTimeOffset.UtcNow;
    private static readonly DateTimeOffset To = DateTimeOffset.UtcNow.AddDays(30);

    [Fact]
    public async Task GetAsync_SlotDisciplineMatches_TeacherHasNotDeclaredIt_StillReachable()
    {
        var tenantId = TenantId.New();
        var actorId = new PlatformActorId(Guid.NewGuid());

        // The teacher's own declared specialities do NOT include Hatha. Active, same as the real
        // staging profile — GetByActorIdsAsync is Active-only (#3966), so a Draft/Suspended/Deleted
        // profile must NOT surface here even when its actor teaches a matching slot.
        var teacherProfile = PractitionerProfile.Create(actorId, "Демо Викладач");
        teacherProfile.AddDiscipline(new PractitionerDiscipline("Bikram", "Yoga", DisciplineElement.Fire));
        teacherProfile.Activate();

        var instructor = StudioInstructor.Create(tenantId, "Демо Викладач");
        instructor.LinkActor(actorId);

        // The class itself IS tagged Hatha and is booking-open — the storefront and booking path would
        // both show it.
        var slot = ScheduleSlot.Create(
            tenantId, "Хатха-йога · демо",
            new TimeRange(DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1)),
            capacity: 10, discipline: "Hatha", HallId.New(), instructor.Id);
        slot.OpenBooking();

        var profileRepo = Substitute.For<IPractitionerProfileRepository>();
        profileRepo.GetByDisciplineAsync("Hatha", 0, 20, Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<PractitionerProfile>)[]);
        profileRepo.GetByActorIdsAsync(
                Arg.Is<IReadOnlyList<PlatformActorId>>(ids => ids.Contains(actorId)),
                Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<PractitionerProfile>)[teacherProfile]);

        var slotRepo = Substitute.For<IScheduleSlotRepository>();
        slotRepo.GetAllBookingOpenByDateRangeAsync(Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<ScheduleSlot>)[slot]);

        var instructorRepo = Substitute.For<IStudioInstructorRepository>();
        instructorRepo.GetByIdsAsync(Arg.Any<IReadOnlyList<StudioInstructorId>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<StudioInstructor>)[instructor]);

        var tenantRepo = Substitute.For<ITenantRepository>();
        tenantRepo.FindAsync(new TenantId(tenantId.Value), Arg.Any<CancellationToken>())
            .Returns(Tenant.Create(tenantId, "demo-stand", "demo-stand"));

        var bookingRepo = Substitute.For<IBookingRepository>();
        bookingRepo.CountConfirmedForSlotAsync(
                Arg.Any<TenantId>(), Arg.Any<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId>(), Arg.Any<CancellationToken>())
            .Returns(0);

        var taxonomyReader = Substitute.For<IDisciplineTaxonomyReader>();
        taxonomyReader.GetAll().Returns((IReadOnlyList<DisciplineTaxonomyEntry>)[]);

        var occurrenceRepo = Substitute.For<IActOccurrenceRepository>();
        occurrenceRepo.CountConductedBySubjectsAsync(Arg.Any<IReadOnlyCollection<TrustSubjectRef>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyDictionary<TrustSubjectRef, int>)new Dictionary<TrustSubjectRef, int>());

        var avatarClient = Substitute.For<IPersonAvatarClient>();
        avatarClient.GetManyAsync(Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyDictionary<Guid, string>)new Dictionary<Guid, string>());

        var services = new ServiceCollection();
        services.AddScoped(_ => profileRepo);
        services.AddScoped(_ => slotRepo);
        services.AddScoped(_ => instructorRepo);
        services.AddScoped(_ => tenantRepo);
        services.AddScoped(_ => bookingRepo);
        services.AddScoped(_ => taxonomyReader);
        services.AddScoped(_ => occurrenceRepo);
        services.AddScoped(_ => Substitute.For<IStudioCollaborationRepository>());
        services.AddScoped<GetPractitionersByDisciplineHandler>();
        services.AddScoped<GetPractitionersByActorIdsHandler>();
        services.AddScoped<FlowOS.Modules.Practitioner.Application.Hiding.IPractitionerHiddenActors, AllVisiblePractitionerHiddenActors>();
        services.AddScoped<GetPublicOpenSlotsHandler>();
        services.AddScoped<FlowOS.Modules.Scheduling.Application.Hiding.ISchedulingHiddenActors, AllVisibleSchedulingHiddenActors>();
        services.AddScoped<GetConductedClassCountsQueryHandler>();
        using var provider = services.BuildServiceProvider();

        var sut = new PractitionerDiscoveryFeedSource(
            Localizer(),
            avatarClient,
            provider.GetRequiredService<IServiceScopeFactory>());

        var rows = await sut.GetAsync(["Hatha"], From, To, CancellationToken.None);

        Assert.Contains(rows, r => r.ActorId == actorId.Value);
    }

    // #6420 — the host's «Викладачі» cell row carries the studio's own standing, resolved upstream
    // here per IEventFeedItem.StatusSuffix's own law ("never here" — i.e. never inside the component),
    // and the extra InitiatedBy/PausedBy guard fields the family's "keys = the guards" law needs
    // before offering Відкликати/Відновити (DetailSheet/spec.md → PractitionerDetail row).
    [Fact]
    public async Task GetAsync_StudioTenantSet_ActiveCollaboration_RowCarriesStandingAndGuardFields()
    {
        var tenantId = TenantId.New();
        var actorId = new PlatformActorId(Guid.NewGuid());

        var teacherProfile = PractitionerProfile.Create(actorId, "Демо Викладач");
        teacherProfile.AddDiscipline(new PractitionerDiscipline("Hatha", "Yoga", DisciplineElement.Fire));
        teacherProfile.Activate();

        // Studio-initiated and accepted — InitiatedBy must read back as Studio, matching the row's
        // "the studio may withdraw its own invite" gate.
        var collaboration = StudioCollaboration.Invite(
            tenantId, actorId, teacherProfile.Id, CollaborationParty.Studio(tenantId));
        collaboration.Accept(CollaborationParty.Practitioner(actorId));

        var profileRepo = Substitute.For<IPractitionerProfileRepository>();
        profileRepo.GetByDisciplineAsync("Hatha", 0, 20, Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<PractitionerProfile>)[teacherProfile]);
        profileRepo.GetByActorIdsAsync(Arg.Any<IReadOnlyList<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<PractitionerProfile>)[]);

        var slotRepo = Substitute.For<IScheduleSlotRepository>();
        slotRepo.GetAllBookingOpenByDateRangeAsync(Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<ScheduleSlot>)[]);

        var instructorRepo = Substitute.For<IStudioInstructorRepository>();

        var tenantRepo = Substitute.For<ITenantRepository>();
        tenantRepo.FindAsync(new TenantId(tenantId.Value), Arg.Any<CancellationToken>())
            .Returns(Tenant.Create(tenantId, "demo-stand", "demo-stand"));

        var bookingRepo = Substitute.For<IBookingRepository>();
        bookingRepo.CountConfirmedForSlotAsync(
                Arg.Any<TenantId>(), Arg.Any<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId>(), Arg.Any<CancellationToken>())
            .Returns(0);

        var taxonomyReader = Substitute.For<IDisciplineTaxonomyReader>();
        taxonomyReader.GetAll().Returns((IReadOnlyList<DisciplineTaxonomyEntry>)[]);

        var occurrenceRepo = Substitute.For<IActOccurrenceRepository>();
        occurrenceRepo.CountConductedBySubjectsAsync(Arg.Any<IReadOnlyCollection<TrustSubjectRef>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyDictionary<TrustSubjectRef, int>)new Dictionary<TrustSubjectRef, int>());

        var avatarClient = Substitute.For<IPersonAvatarClient>();
        avatarClient.GetManyAsync(Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyDictionary<Guid, string>)new Dictionary<Guid, string>());

        var collaborationRepo = Substitute.For<IStudioCollaborationRepository>();
        collaborationRepo.GetByTenantAsync(tenantId, 0, int.MaxValue, Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<StudioCollaboration>)[collaboration]);

        var services = new ServiceCollection();
        services.AddScoped(_ => profileRepo);
        services.AddScoped(_ => slotRepo);
        services.AddScoped(_ => instructorRepo);
        services.AddScoped(_ => tenantRepo);
        services.AddScoped(_ => bookingRepo);
        services.AddScoped(_ => taxonomyReader);
        services.AddScoped(_ => occurrenceRepo);
        services.AddScoped(_ => collaborationRepo);
        services.AddScoped<GetPractitionersByDisciplineHandler>();
        services.AddScoped<GetPractitionersByActorIdsHandler>();
        services.AddScoped<FlowOS.Modules.Practitioner.Application.Hiding.IPractitionerHiddenActors, AllVisiblePractitionerHiddenActors>();
        services.AddScoped<GetPublicOpenSlotsHandler>();
        services.AddScoped<FlowOS.Modules.Scheduling.Application.Hiding.ISchedulingHiddenActors, AllVisibleSchedulingHiddenActors>();
        services.AddScoped<GetConductedClassCountsQueryHandler>();
        using var provider = services.BuildServiceProvider();

        var localizer = Localizer();
        var sut = new PractitionerDiscoveryFeedSource(localizer, avatarClient, provider.GetRequiredService<IServiceScopeFactory>());

        var rows = await sut.GetAsync(["Hatha"], From, To, CancellationToken.None, studioTenantId: tenantId);

        var row = Assert.Single(rows);
        Assert.Equal("Active", row.CollaborationStatus);
        Assert.Equal(collaboration.Id.Value, row.CollaborationId);
        Assert.Equal(CollaborationPartyRole.Studio, row.CollaborationInitiatedBy);
        Assert.Equal(localizer["Feed.Practitioner.Standing.Active"].Value, row.StandingLabel);
        Assert.Equal(row.StandingLabel, ((IEventFeedItem)row).StatusSuffix);
    }

    // #11449 — «Де веде» on a teacher's sheet: the roster rows come back in no order, so the studios read by name (the tenant id last).
    [Fact]
    public async Task GetAsync_WhereTheyTeach_ReadsByStudioName_WhateverOrderTheRosterCameIn()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var teacher = PractitionerProfile.Create(actorId, "Демо Викладач");
        teacher.AddDiscipline(new PractitionerDiscipline("Hatha", "Yoga", DisciplineElement.Fire));
        teacher.Activate();

        var studios = new[] { "Ґама", "Бета", "альфа" }.Select(name => (Id: TenantId.New(), Name: name)).ToList();
        var roster = studios.Select(s =>
        {
            var instructor = StudioInstructor.Create(s.Id, "Демо Викладач");
            instructor.LinkActor(actorId);
            return instructor;
        }).ToList();

        var profileRepo = Substitute.For<IPractitionerProfileRepository>();
        profileRepo.GetByDisciplineAsync("Hatha", 0, 20, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<PractitionerProfile>)[teacher]);
        profileRepo.GetByActorIdsAsync(Arg.Any<IReadOnlyList<PlatformActorId>>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<PractitionerProfile>)[]);
        var slotRepo = Substitute.For<IScheduleSlotRepository>();
        slotRepo.GetAllBookingOpenByDateRangeAsync(Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<ScheduleSlot>)[]);
        var instructorRepo = Substitute.For<IStudioInstructorRepository>();
        instructorRepo.GetByLinkedActorIdsAsync(Arg.Any<IReadOnlyList<PlatformActorId>>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<StudioInstructor>)roster);
        var tenantRepo = Substitute.For<ITenantRepository>();
        foreach (var s in studios)
            tenantRepo.FindAsync(s.Id, Arg.Any<CancellationToken>()).Returns(Tenant.Create(s.Id, s.Name, $"slug-{Guid.NewGuid():N}"));
        var bookingRepo = Substitute.For<IBookingRepository>();
        var taxonomyReader = Substitute.For<IDisciplineTaxonomyReader>();
        taxonomyReader.GetAll().Returns((IReadOnlyList<DisciplineTaxonomyEntry>)[]);
        var occurrenceRepo = Substitute.For<IActOccurrenceRepository>();
        occurrenceRepo.CountConductedBySubjectsAsync(Arg.Any<IReadOnlyCollection<TrustSubjectRef>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyDictionary<TrustSubjectRef, int>)new Dictionary<TrustSubjectRef, int>());
        var avatarClient = Substitute.For<IPersonAvatarClient>();
        avatarClient.GetManyAsync(Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyDictionary<Guid, string>)new Dictionary<Guid, string>());

        var services = new ServiceCollection();
        services.AddScoped(_ => profileRepo);
        services.AddScoped(_ => slotRepo);
        services.AddScoped(_ => instructorRepo);
        services.AddScoped(_ => tenantRepo);
        services.AddScoped(_ => bookingRepo);
        services.AddScoped(_ => taxonomyReader);
        services.AddScoped(_ => occurrenceRepo);
        services.AddScoped(_ => Substitute.For<IStudioCollaborationRepository>());
        services.AddScoped<GetPractitionersByDisciplineHandler>();
        services.AddScoped<GetPractitionersByActorIdsHandler>();
        services.AddScoped<FlowOS.Modules.Practitioner.Application.Hiding.IPractitionerHiddenActors, AllVisiblePractitionerHiddenActors>();
        services.AddScoped<GetPublicOpenSlotsHandler>();
        services.AddScoped<FlowOS.Modules.Scheduling.Application.Hiding.ISchedulingHiddenActors, AllVisibleSchedulingHiddenActors>();
        services.AddScoped<GetConductedClassCountsQueryHandler>();
        using var provider = services.BuildServiceProvider();

        var rows = await new PractitionerDiscoveryFeedSource(Localizer(), avatarClient, provider.GetRequiredService<IServiceScopeFactory>())
            .GetAsync(["Hatha"], From, To, CancellationToken.None);

        var row = Assert.Single(rows);
        Assert.Equal(["альфа", "Бета", "Ґама"], row.Studios.Select(s => s.Name));
    }

    // The student's Discover never passes a studioTenantId — #6420's row status marker (and the extra
    // guard fields it depends on) must stay absent there, exactly as CollaborationStatus already does.
    [Fact]
    public async Task GetAsync_NoStudioTenant_StatusSuffixAbsent()
    {
        var tenantId = TenantId.New();
        var actorId = new PlatformActorId(Guid.NewGuid());

        var teacherProfile = PractitionerProfile.Create(actorId, "Демо Викладач");
        teacherProfile.AddDiscipline(new PractitionerDiscipline("Hatha", "Yoga", DisciplineElement.Fire));
        teacherProfile.Activate();

        var profileRepo = Substitute.For<IPractitionerProfileRepository>();
        profileRepo.GetByDisciplineAsync("Hatha", 0, 20, Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<PractitionerProfile>)[teacherProfile]);
        profileRepo.GetByActorIdsAsync(Arg.Any<IReadOnlyList<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<PractitionerProfile>)[]);

        var slotRepo = Substitute.For<IScheduleSlotRepository>();
        slotRepo.GetAllBookingOpenByDateRangeAsync(Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<ScheduleSlot>)[]);

        var instructorRepo = Substitute.For<IStudioInstructorRepository>();
        var tenantRepo = Substitute.For<ITenantRepository>();
        var bookingRepo = Substitute.For<IBookingRepository>();

        var taxonomyReader = Substitute.For<IDisciplineTaxonomyReader>();
        taxonomyReader.GetAll().Returns((IReadOnlyList<DisciplineTaxonomyEntry>)[]);

        var occurrenceRepo = Substitute.For<IActOccurrenceRepository>();
        occurrenceRepo.CountConductedBySubjectsAsync(Arg.Any<IReadOnlyCollection<TrustSubjectRef>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyDictionary<TrustSubjectRef, int>)new Dictionary<TrustSubjectRef, int>());

        var avatarClient = Substitute.For<IPersonAvatarClient>();
        avatarClient.GetManyAsync(Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyDictionary<Guid, string>)new Dictionary<Guid, string>());

        var collaborationRepo = Substitute.For<IStudioCollaborationRepository>();

        var services = new ServiceCollection();
        services.AddScoped(_ => profileRepo);
        services.AddScoped(_ => slotRepo);
        services.AddScoped(_ => instructorRepo);
        services.AddScoped(_ => tenantRepo);
        services.AddScoped(_ => bookingRepo);
        services.AddScoped(_ => taxonomyReader);
        services.AddScoped(_ => occurrenceRepo);
        services.AddScoped(_ => collaborationRepo);
        services.AddScoped<GetPractitionersByDisciplineHandler>();
        services.AddScoped<GetPractitionersByActorIdsHandler>();
        services.AddScoped<FlowOS.Modules.Practitioner.Application.Hiding.IPractitionerHiddenActors, AllVisiblePractitionerHiddenActors>();
        services.AddScoped<GetPublicOpenSlotsHandler>();
        services.AddScoped<FlowOS.Modules.Scheduling.Application.Hiding.ISchedulingHiddenActors, AllVisibleSchedulingHiddenActors>();
        services.AddScoped<GetConductedClassCountsQueryHandler>();
        using var provider = services.BuildServiceProvider();

        var sut = new PractitionerDiscoveryFeedSource(Localizer(), avatarClient, provider.GetRequiredService<IServiceScopeFactory>());

        var rows = await sut.GetAsync(["Hatha"], From, To, CancellationToken.None);

        var row = Assert.Single(rows);
        Assert.Null(row.CollaborationStatus);
        Assert.Null(((IEventFeedItem)row).StatusSuffix);
        await collaborationRepo.DidNotReceiveWithAnyArgs().GetByTenantAsync(default!, default, default, default);
    }

    // #6676 — a studio-less (venue-less) class used to drop out of Discover because the eligibility filter
    // required a TenantId. It has no roster instructor either, so the owning practitioner is what says
    // whose class it is; it is named «Без студії» and its fill comes from the tenant-free batch count.
    [Fact]
    public async Task GetAsync_VenuelessSlotOwnedByPractitioner_StaysInDiscover_WithoutTenantLookups()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());

        var teacherProfile = PractitionerProfile.Create(actorId, "Вчитель без студії");
        teacherProfile.AddDiscipline(new PractitionerDiscipline("Hatha", "Yoga", DisciplineElement.Fire));
        teacherProfile.Activate();

        var slot = ScheduleSlot.Create(
            tenantId: null, "У парку",
            new TimeRange(DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1)),
            capacity: 8, discipline: "Hatha", hallId: null, location: "Парк Шевченка",
            ownedBy: SlotOwner.Practitioner(actorId));
        slot.OpenBooking(silent: true);

        var profileRepo = Substitute.For<IPractitionerProfileRepository>();
        profileRepo.GetByDisciplineAsync("Hatha", 0, 20, Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<PractitionerProfile>)[teacherProfile]);
        profileRepo.GetByActorIdsAsync(Arg.Any<IReadOnlyList<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<PractitionerProfile>)[]);

        var slotRepo = Substitute.For<IScheduleSlotRepository>();
        slotRepo.GetAllBookingOpenByDateRangeAsync(Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<ScheduleSlot>)[slot]);

        var bookingRepo = Substitute.For<IBookingRepository>();
        bookingRepo.CountConfirmedForSlotsAsync(
                Arg.Any<IReadOnlyCollection<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyDictionary<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId, int>)
                new Dictionary<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId, int>
                {
                    [new FlowOS.Modules.Booking.Domain.ValueObjects.SlotId(slot.Id.Value)] = 3,
                });

        var taxonomyReader = Substitute.For<IDisciplineTaxonomyReader>();
        taxonomyReader.GetAll().Returns((IReadOnlyList<DisciplineTaxonomyEntry>)[]);

        var occurrenceRepo = Substitute.For<IActOccurrenceRepository>();
        occurrenceRepo.CountConductedBySubjectsAsync(Arg.Any<IReadOnlyCollection<TrustSubjectRef>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyDictionary<TrustSubjectRef, int>)new Dictionary<TrustSubjectRef, int>());

        var avatarClient = Substitute.For<IPersonAvatarClient>();
        avatarClient.GetManyAsync(Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyDictionary<Guid, string>)new Dictionary<Guid, string>());

        var instructorRepo = Substitute.For<IStudioInstructorRepository>();
        var tenantRepo = Substitute.For<ITenantRepository>();

        var services = new ServiceCollection();
        services.AddScoped(_ => profileRepo);
        services.AddScoped(_ => slotRepo);
        services.AddScoped(_ => instructorRepo);
        services.AddScoped(_ => tenantRepo);
        services.AddScoped(_ => bookingRepo);
        services.AddScoped(_ => taxonomyReader);
        services.AddScoped(_ => occurrenceRepo);
        services.AddScoped(_ => Substitute.For<IStudioCollaborationRepository>());
        services.AddScoped<GetPractitionersByDisciplineHandler>();
        services.AddScoped<GetPractitionersByActorIdsHandler>();
        services.AddScoped<FlowOS.Modules.Practitioner.Application.Hiding.IPractitionerHiddenActors, AllVisiblePractitionerHiddenActors>();
        services.AddScoped<GetPublicOpenSlotsHandler>();
        services.AddScoped<FlowOS.Modules.Scheduling.Application.Hiding.ISchedulingHiddenActors, AllVisibleSchedulingHiddenActors>();
        services.AddScoped<GetConductedClassCountsQueryHandler>();
        using var provider = services.BuildServiceProvider();

        var localizer = Localizer();
        var sut = new PractitionerDiscoveryFeedSource(localizer, avatarClient, provider.GetRequiredService<IServiceScopeFactory>());

        var rows = await sut.GetAsync(["Hatha"], From, To, CancellationToken.None);

        var row = Assert.Single(rows);
        var cls = Assert.Single(row.Classes);
        Assert.Equal(slot.Id.Value, cls.SlotId);
        Assert.Equal(localizer["Practitioner.NoStudio"].Value, cls.StudioName);
        Assert.Equal(8, cls.CapacityTotal);
        Assert.Equal(3, cls.CapacityBooked);
        await bookingRepo.DidNotReceiveWithAnyArgs().CountConfirmedForSlotAsync(default!, default, default);
    }

    // #6678 — a hoteling class (studio venue, practitioner owner, no roster entry for the owner there) is the
    // owner's class: it stays in the owner's Discover row, named for its studio, counted per tenant.
    [Fact]
    public async Task GetAsync_HotelingSlotOwnedByPractitionerWithoutRosterEntry_ShowsUnderTheOwner_NamedForItsStudio()
    {
        var tenantId = TenantId.New();
        var actorId = new PlatformActorId(Guid.NewGuid());

        var teacherProfile = PractitionerProfile.Create(actorId, "Орендар зали");
        teacherProfile.AddDiscipline(new PractitionerDiscipline("Hatha", "Yoga", DisciplineElement.Fire));
        teacherProfile.Activate();

        var slot = ScheduleSlot.Create(
            tenantId, "Оренда зали",
            new TimeRange(DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1)),
            capacity: 6, discipline: "Hatha", HallId.New(),
            ownedBy: SlotOwner.Practitioner(actorId));
        slot.OpenBooking(silent: true);

        var profileRepo = Substitute.For<IPractitionerProfileRepository>();
        profileRepo.GetByDisciplineAsync("Hatha", 0, 20, Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<PractitionerProfile>)[teacherProfile]);
        profileRepo.GetByActorIdsAsync(Arg.Any<IReadOnlyList<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<PractitionerProfile>)[]);

        var slotRepo = Substitute.For<IScheduleSlotRepository>();
        slotRepo.GetAllBookingOpenByDateRangeAsync(Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<ScheduleSlot>)[slot]);

        var tenantRepo = Substitute.For<ITenantRepository>();
        tenantRepo.FindAsync(new TenantId(tenantId.Value), Arg.Any<CancellationToken>())
            .Returns(Tenant.Create(tenantId, "Синтез", "syntez"));

        var bookingRepo = Substitute.For<IBookingRepository>();
        bookingRepo.CountConfirmedForSlotAsync(
                Arg.Any<TenantId>(), Arg.Any<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId>(), Arg.Any<CancellationToken>())
            .Returns(2);

        var taxonomyReader = Substitute.For<IDisciplineTaxonomyReader>();
        taxonomyReader.GetAll().Returns((IReadOnlyList<DisciplineTaxonomyEntry>)[]);

        var occurrenceRepo = Substitute.For<IActOccurrenceRepository>();
        occurrenceRepo.CountConductedBySubjectsAsync(Arg.Any<IReadOnlyCollection<TrustSubjectRef>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyDictionary<TrustSubjectRef, int>)new Dictionary<TrustSubjectRef, int>());

        var avatarClient = Substitute.For<IPersonAvatarClient>();
        avatarClient.GetManyAsync(Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyDictionary<Guid, string>)new Dictionary<Guid, string>());

        var services = new ServiceCollection();
        services.AddScoped(_ => profileRepo);
        services.AddScoped(_ => slotRepo);
        services.AddScoped(_ => Substitute.For<IStudioInstructorRepository>());
        services.AddScoped(_ => tenantRepo);
        services.AddScoped(_ => bookingRepo);
        services.AddScoped(_ => taxonomyReader);
        services.AddScoped(_ => occurrenceRepo);
        services.AddScoped(_ => Substitute.For<IStudioCollaborationRepository>());
        services.AddScoped<GetPractitionersByDisciplineHandler>();
        services.AddScoped<GetPractitionersByActorIdsHandler>();
        services.AddScoped<FlowOS.Modules.Practitioner.Application.Hiding.IPractitionerHiddenActors, AllVisiblePractitionerHiddenActors>();
        services.AddScoped<GetPublicOpenSlotsHandler>();
        services.AddScoped<FlowOS.Modules.Scheduling.Application.Hiding.ISchedulingHiddenActors, AllVisibleSchedulingHiddenActors>();
        services.AddScoped<GetConductedClassCountsQueryHandler>();
        using var provider = services.BuildServiceProvider();

        var sut = new PractitionerDiscoveryFeedSource(Localizer(), avatarClient, provider.GetRequiredService<IServiceScopeFactory>());

        var rows = await sut.GetAsync(["Hatha"], From, To, CancellationToken.None);

        var cls = Assert.Single(Assert.Single(rows).Classes);
        Assert.Equal(slot.Id.Value, cls.SlotId);
        Assert.Equal("Синтез", cls.StudioName);
        Assert.Equal(2, cls.CapacityBooked);
    }

    // The REAL resource set — PublicResource is internal, and NSubstitute cannot proxy an
    // IStringLocalizer<T> over an internal T (no InternalsVisibleTo for the dynamic-proxy assembly).
    private static IStringLocalizer<PublicResource> Localizer()
    {
        var factory = new Microsoft.Extensions.Localization.ResourceManagerStringLocalizerFactory(
            Microsoft.Extensions.Options.Options.Create(new Microsoft.Extensions.Localization.LocalizationOptions { ResourcesPath = "Resources" }),
            Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);
        return new Microsoft.Extensions.Localization.StringLocalizer<PublicResource>(factory);
    }
}
