// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #5450 — the SERVER side of the booking card's instructor line. BookingPageTests renders a
// pre-built PublicSlotDetail, so it cannot see this resolution at all: delete the `Status: Active`
// gate below and every rendering test still passes while the public page starts shipping links to
// profile pages that PublicSurfaceExistenceMiddleware refuses — the dead link the spec promises
// never to render. This is the same reason GetAvailableSlotsQuery.InstructorName is public rather
// than internal (#3635): a mapping that quietly stops naming teachers renders without error.
public sealed class PublicScheduleClientInstructorTests
{
    private const string Slug = "syntez";

    // Three slots in ONE harness so "no slug" and "no name" cannot be explained by a fixture that
    // never built a linked teacher at all — the linked-Active row is the positive control for both.
    [Fact]
    public async Task SlotDetail_CarriesTheInstructorName_AndTheSlugOnlyWhenTheLinkedProfileIsActive()
    {
        var tenant = ActiveTenant();

        var activeInstructor = StudioInstructor.Create(tenant.Id, "Маргарита");
        var activeActor = new PlatformActorId(Guid.NewGuid());
        activeInstructor.LinkActor(activeActor);
        var activeProfile = PractitionerProfile.Create(activeActor, "Тестова Практикиня");
        activeProfile.AddDiscipline(new PractitionerDiscipline("Yoga", "Movement", DisciplineElement.Wood));
        activeProfile.Activate();

        var draftInstructor = StudioInstructor.Create(tenant.Id, "Ірина");
        var draftActor = new PlatformActorId(Guid.NewGuid());
        draftInstructor.LinkActor(draftActor);
        var draftProfile = PractitionerProfile.Create(draftActor, "Ірина Коваль");

        var unlinkedInstructor = StudioInstructor.Create(tenant.Id, "Олена");

        var taughtByActive = Slot(tenant.Id, activeInstructor.Id);
        var taughtByDraft = Slot(tenant.Id, draftInstructor.Id);
        var taughtByUnlinked = Slot(tenant.Id, unlinkedInstructor.Id);

        using var harness = Build(
            tenant,
            slots: [taughtByActive, taughtByDraft, taughtByUnlinked],
            roster: [activeInstructor, draftInstructor, unlinkedInstructor],
            profiles: new Dictionary<Guid, PractitionerProfile>
            {
                [activeActor.Value] = activeProfile,
                [draftActor.Value] = draftProfile,
            });

        var active = await DetailAsync(harness, taughtByActive);
        var draft = await DetailAsync(harness, taughtByDraft);
        var unlinked = await DetailAsync(harness, taughtByUnlinked);

        Assert.Equal("Маргарита", active.InstructorName);
        Assert.Equal(activeProfile.Slug.Value, active.InstructorProfileSlug);

        // Named, but not linked: a Draft profile has no public page, and an instructor with no linked
        // actor has no profile to look for. Both still deserve their name on the card.
        Assert.Equal("Ірина", draft.InstructorName);
        Assert.Null(draft.InstructorProfileSlug);

        Assert.Equal("Олена", unlinked.InstructorName);
        Assert.Null(unlinked.InstructorProfileSlug);
    }

    // #11751 — the page is told which route books the slot: a practitioner's class in this hall is the actor's, the studio's own class the studio's.
    [Fact]
    public async Task SlotDetail_SaysWhichRouteBooksTheClass()
    {
        var tenant = ActiveTenant();
        var studios = Slot(tenant.Id, instructorId: null);
        var rented = Slot(tenant.Id, instructorId: null, ownedBy: SlotOwner.Practitioner(new PlatformActorId(Guid.NewGuid())));

        using var harness = Build(tenant, slots: [studios, rented], roster: []);

        Assert.False((await DetailAsync(harness, studios)).ActorRoute);
        Assert.True((await DetailAsync(harness, rented)).ActorRoute);
    }

    // A slot that names no instructor, and one whose roster entry has since been removed, are the same
    // fact to this page: it cannot name a teacher, so it says nothing. The second is not hypothetical —
    // DeleteStudioInstructorHandler removes rows, and slots outlive them.
    [Fact]
    public async Task NoInstructor_AndAMissingRosterEntry_BothResolveToNoNameAndNoSlug()
    {
        var tenant = ActiveTenant();
        var present = StudioInstructor.Create(tenant.Id, "Маргарита");

        var withInstructor = Slot(tenant.Id, present.Id);
        var withoutInstructor = Slot(tenant.Id, instructorId: null);
        var withRemovedInstructor = Slot(tenant.Id, StudioInstructorId.New());

        using var harness = Build(tenant, slots: [withInstructor, withoutInstructor, withRemovedInstructor], roster: [present]);

        // The control: the same harness DOES name a teacher when it can, so the two nulls below are the
        // resolution's answer and not a harness that resolves nothing.
        Assert.Equal("Маргарита", (await DetailAsync(harness, withInstructor)).InstructorName);

        var none = await DetailAsync(harness, withoutInstructor);
        Assert.Null(none.InstructorName);
        Assert.Null(none.InstructorProfileSlug);

        var removed = await DetailAsync(harness, withRemovedInstructor);
        Assert.Null(removed.InstructorName);
        Assert.Null(removed.InstructorProfileSlug);
    }

    // #6767 — the public booking page for an individual session. An OPEN one is shown, and says it is individual;
    // a BY-INVITATION one is not shown at all — it folds into the same "nothing to book" answer as every other
    // unbookable slot, so a guessed or forwarded link neither shows it nor confirms it exists. The group slot
    // and the open individual slot are the controls: without them a null Detail could be any fixture fault.
    [Fact]
    public async Task SlotDetail_AnOpenIndividualSessionIsShown_AByInvitationOneIsNot()
    {
        var tenant = ActiveTenant();
        var group = Slot(tenant.Id, instructorId: null);
        var open = IndividualSlot(tenant.Id, byInvitation: false);
        var invitation = IndividualSlot(tenant.Id, byInvitation: true);

        using var harness = Build(tenant, slots: [group, open, invitation]);

        Assert.Equal("Class", (await DetailAsync(harness, group)).EventType);
        Assert.Equal("Individual", (await DetailAsync(harness, open)).EventType);

        var hidden = await harness.Client.GetSlotDetailAsync(Slug, invitation.Id.Value, CancellationToken.None);
        Assert.Null(hidden.Detail);
        Assert.False(hidden.AlreadyStarted);
    }

    private static ScheduleSlot IndividualSlot(TenantId tenantId, bool byInvitation)
    {
        var start = DateTimeOffset.UtcNow.AddDays(1);
        var slot = ScheduleSlot.Create(
            tenantId, "Практика 1:1", new TimeRange(start, start.AddHours(1)),
            capacity: 1, "yoga", hallId: null, eventType: ScheduleEventType.Individual, byInvitation: byInvitation);
        slot.OpenBooking(silent: true);
        return slot;
    }

    // #9977, DEC-139 — the page of a class led by a teacher hidden from the CATALOGUE still books (a catalogue hide keeps classes) and still names the teacher on the card, but the structured data must not name them: the detail
    // says so. The other teacher of the same harness is the control (named), and a projection that is not seeded withholds a linked teacher.
    [Fact]
    public async Task SlotDetail_OfAClassLedByATeacherHiddenFromTheCatalogue_KeepsTheNameButIsNotNameableInMarkup()
    {
        var tenant = ActiveTenant();
        var hiddenInstructor = StudioInstructor.Create(tenant.Id, "Ірина");
        var hiddenActor = new PlatformActorId(Guid.NewGuid());
        hiddenInstructor.LinkActor(hiddenActor);
        var shownInstructor = StudioInstructor.Create(tenant.Id, "Маргарита");
        shownInstructor.LinkActor(new PlatformActorId(Guid.NewGuid()));
        var ledByHidden = Slot(tenant.Id, hiddenInstructor.Id);
        var ledByShown = Slot(tenant.Id, shownInstructor.Id);

        using var harness = Build(
            tenant, slots: [ledByHidden, ledByShown], roster: [hiddenInstructor, shownInstructor],
            hiddenFromCatalogue: new HiddenPractitioners(new FlowOS.BuildingBlocks.Application.Platform.HiddenActorSet(true, [hiddenActor])));

        var hidden = await DetailAsync(harness, ledByHidden);
        var shown = await DetailAsync(harness, ledByShown);

        Assert.Equal("Ірина", hidden.InstructorName);
        Assert.False(hidden.InstructorNameableInMarkup);
        Assert.Equal("Маргарита", shown.InstructorName);
        Assert.True(shown.InstructorNameableInMarkup);

        using var notSeeded = Build(
            tenant, slots: [ledByShown], roster: [shownInstructor],
            hiddenFromCatalogue: new HiddenPractitioners(FlowOS.BuildingBlocks.Application.Platform.HiddenActorSet.NotReady));
        Assert.False((await DetailAsync(notSeeded, ledByShown)).InstructorNameableInMarkup);
    }

    private sealed class HiddenPractitioners(FlowOS.BuildingBlocks.Application.Platform.HiddenActorSet set) : FlowOS.Modules.Practitioner.Application.Hiding.IPractitionerHiddenActors
    {
        public Task<FlowOS.BuildingBlocks.Application.Platform.HiddenActorSet> GetAsync(int minimumLevel, CancellationToken cancellationToken) => Task.FromResult(set);
    }

    // #9975, DEC-139 — a class led by someone hidden everywhere is not bookable at its direct address either: the same «nothing to book» answer as any other unbookable class, so a kept link neither shows it nor
    // confirms it exists. The two other classes of the SAME harness are the controls: another teacher's class and an unlinked teacher's class still answer, so «nothing» is not a fixture that built no slot.
    // A hiding projection that is not seeded answers «nothing to book» for every class.
    [Fact]
    public async Task SlotDetail_OfAClassLedByAnActorHiddenEverywhere_IsNothingToBook()
    {
        var tenant = ActiveTenant();
        var hiddenInstructor = StudioInstructor.Create(tenant.Id, "Ірина");
        var hiddenActor = new PlatformActorId(Guid.NewGuid());
        hiddenInstructor.LinkActor(hiddenActor);
        var shownInstructor = StudioInstructor.Create(tenant.Id, "Маргарита");
        shownInstructor.LinkActor(new PlatformActorId(Guid.NewGuid()));
        var unlinkedInstructor = StudioInstructor.Create(tenant.Id, "Олена");
        var ledByHidden = Slot(tenant.Id, hiddenInstructor.Id);
        var ledByShown = Slot(tenant.Id, shownInstructor.Id);
        var ledByUnlinked = Slot(tenant.Id, unlinkedInstructor.Id);

        using var harness = Build(
            tenant,
            slots: [ledByHidden, ledByShown, ledByUnlinked],
            roster: [hiddenInstructor, shownInstructor, unlinkedInstructor],
            hidden: FixedSchedulingHiddenActors.Hiding(hiddenActor));

        Assert.Null((await harness.Client.GetSlotDetailAsync(Slug, ledByHidden.Id.Value, CancellationToken.None)).Detail);
        Assert.NotNull((await harness.Client.GetSlotDetailAsync(Slug, ledByShown.Id.Value, CancellationToken.None)).Detail);
        Assert.NotNull((await harness.Client.GetSlotDetailAsync(Slug, ledByUnlinked.Id.Value, CancellationToken.None)).Detail);

        using var notSeeded = Build(
            tenant,
            slots: [ledByShown],
            roster: [shownInstructor],
            hidden: FixedSchedulingHiddenActors.NotSeeded);
        Assert.Null((await notSeeded.Client.GetSlotDetailAsync(Slug, ledByShown.Id.Value, CancellationToken.None)).Detail);
    }

    private static async Task<PublicSlotDetail> DetailAsync(Harness harness, ScheduleSlot slot)
    {
        var lookup = await harness.Client.GetSlotDetailAsync(Slug, slot.Id.Value, CancellationToken.None);
        Assert.NotNull(lookup.Detail);
        return lookup.Detail;
    }

    private static Tenant ActiveTenant() => Tenant.Create(TenantId.New(), "Синтез", Slug);

    private static ScheduleSlot Slot(TenantId tenantId, StudioInstructorId? instructorId, SlotOwner? ownedBy = null, ClassFormat format = ClassFormat.InPerson, ScheduleEventType eventType = ScheduleEventType.Class)
    {
        var start = DateTimeOffset.UtcNow.AddDays(1);
        var slot = ScheduleSlot.Create(
            tenantId, "Ранкова практика", new TimeRange(start, start.AddHours(1)),
            capacity: eventType == ScheduleEventType.Individual ? 1 : 10, "yoga", hallId: format == ClassFormat.InPerson ? null : HallId.New(), instructorId: instructorId, ownedBy: ownedBy, eventType: eventType,
            format: format, meetingLink: format == ClassFormat.InPerson ? null : "https://zoom.us/j/123456789");
        // Create() leaves a slot Draft; GetSlotDetailAsync refuses anything not IsBookableAt, so a
        // Draft fixture would return a null Detail for a reason that has nothing to do with instructors.
        slot.OpenBooking(silent: true);
        return slot;
    }

    private static Harness Build(
        Tenant tenant,
        IReadOnlyList<ScheduleSlot> slots,
        IReadOnlyList<StudioInstructor>? roster = null,
        IReadOnlyDictionary<Guid, PractitionerProfile>? profiles = null,
        FlowOS.Modules.Scheduling.Application.Hiding.ISchedulingHiddenActors? hidden = null,
        FlowOS.Modules.Practitioner.Application.Hiding.IPractitionerHiddenActors? hiddenFromCatalogue = null,
        int confirmed = 0,
        int inTheHall = 0) => new(tenant, slots, roster, profiles, hidden, hiddenFromCatalogue, confirmed, inTheHall);

    // The client resolves everything from a child scope (ADR-0014), so the doubles are wired through a
    // real ServiceProvider and it is handed the scope factory — the pattern StudioPublicHomeClientTests
    // and EventDetailClient are tested with.
    private sealed class Harness : IDisposable
    {
        private readonly ServiceProvider _provider;

        public PublicScheduleClient Client { get; }

        public Harness(
            Tenant tenant,
            IReadOnlyList<ScheduleSlot> slots,
            IReadOnlyList<StudioInstructor>? roster,
            IReadOnlyDictionary<Guid, PractitionerProfile>? profiles,
            FlowOS.Modules.Scheduling.Application.Hiding.ISchedulingHiddenActors? hidden = null,
            FlowOS.Modules.Practitioner.Application.Hiding.IPractitionerHiddenActors? hiddenFromCatalogue = null,
            int confirmed = 0,
            int inTheHall = 0)
        {
            var tenants = Substitute.For<ITenantRepository>();
            tenants.FindBySlugAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(call => Task.FromResult((string)call[0] == tenant.Slug ? tenant : null));

            var slotRepository = Substitute.For<IScheduleSlotRepository>();
            slotRepository.FindAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(call =>
                {
                    var id = ((ScheduleSlotId)call[0]).Value;
                    return Task.FromResult(slots.FirstOrDefault(s => s.Id.Value == id));
                });

            var instructors = Substitute.For<IStudioInstructorRepository>();
            instructors.FindAsync(Arg.Any<StudioInstructorId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(call =>
                {
                    var id = ((StudioInstructorId)call[0]).Value;
                    return Task.FromResult((roster ?? []).FirstOrDefault(i => i.Id.Value == id));
                });

            // #9975 — the hiding filter resolves a class's leader to a linked person by id.
            instructors.GetByIdsAsync(Arg.Any<IReadOnlyList<StudioInstructorId>>(), Arg.Any<CancellationToken>())
                .Returns(call => Task.FromResult<IReadOnlyList<StudioInstructor>>(
                    [.. (roster ?? []).Where(i => ((IReadOnlyList<StudioInstructorId>)call[0]).Contains(i.Id))]));

            var practitionerProfiles = Substitute.For<IPractitionerProfileRepository>();
            practitionerProfiles.FindByActorAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
                .Returns(call =>
                {
                    var actorId = ((PlatformActorId)call[0]).Value;
                    return Task.FromResult(
                        profiles is not null && profiles.TryGetValue(actorId, out var profile) ? profile : null);
                });

            var bookings = Substitute.For<IBookingRepository>();
            bookings.CountConfirmedForSlotAsync(
                    Arg.Any<TenantId>(), Arg.Any<BookingSlotId>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(confirmed));
            bookings.CountConfirmedInPersonForSlotsAsync(Arg.Any<IReadOnlyCollection<BookingSlotId>>(), Arg.Any<CancellationToken>())
                .Returns(call => Task.FromResult<IReadOnlyDictionary<BookingSlotId, int>>(
                    ((IReadOnlyCollection<BookingSlotId>)call[0]).ToDictionary(id => id, _ => inTheHall)));

            var halls = Substitute.For<IHallRepository>();

            var services = new ServiceCollection();

            services.AddScoped<FlowOS.Modules.Scheduling.Application.Hiding.ISchedulingHiddenActors>(_ => hidden ?? new AllVisibleSchedulingHiddenActors());
            services.AddScoped<FlowOS.Modules.Practitioner.Application.Hiding.IPractitionerHiddenActors>(_ => hiddenFromCatalogue ?? new AllVisiblePractitionerHiddenActors());
            services.AddScoped(_ => tenants);
            services.AddScoped(_ => slotRepository);
            services.AddScoped(_ => instructors);
            services.AddScoped(_ => practitionerProfiles);
            services.AddScoped(_ => bookings);
            services.AddScoped(_ => halls);
            // #6772 — since #6746 a LINKED teacher's face is read from the person, so the detail read resolves
            // this client. No face on file: the instructor name/slug assertions do not depend on one.
            services.AddScoped<FlowOS.Web.Profile.IPersonAvatarClient>(_ => new FakePersonAvatarClient());

            services.AddScoped(_ => new FlowOS.Web.Booking.ActorSlotBooker(
                null!, null!, new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.BookingRouteByOwner)));

            _provider = services.BuildServiceProvider();
            Client = new PublicScheduleClient(
                _provider.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<PublicScheduleClient>.Instance);
        }

        public void Dispose() => _provider.Dispose();
    }

    // #14109 / DEC-233 — the page books the hall of a hybrid class: whoever attends online takes none of its seats.
    [Theory]
    [InlineData(ClassFormat.Hybrid, ScheduleEventType.Class, 10, 8)]
    [InlineData(ClassFormat.InPerson, ScheduleEventType.Class, 10, 0)]
    // An individual class is one person: booked online, it is taken.
    [InlineData(ClassFormat.Hybrid, ScheduleEventType.Individual, 1, 0)]
    public async Task SlotDetail_CountsTheSeatsTheBookingWouldTake(ClassFormat format, ScheduleEventType eventType, int confirmed, int available)
    {
        var tenant = ActiveTenant();
        var slot = Slot(tenant.Id, instructorId: null, format: format, eventType: eventType);

        using var harness = Build(tenant, slots: [slot], confirmed: confirmed, inTheHall: eventType == ScheduleEventType.Individual ? 0 : 2);

        Assert.Equal(available, (await DetailAsync(harness, slot)).Available);
    }

    // #8104 — seats left are the capacity less the confirmed bookings, never below zero, and none for a slot with no capacity.
    [Theory]
    [InlineData(8, 5, 3)]
    [InlineData(8, 0, 8)]
    [InlineData(8, 8, 0)]
    [InlineData(8, 9, 0)]
    [InlineData(null, 2, 0)]
    public void SeatsLeft_IsCapacityLessConfirmed_FlooredAtZero(int? capacity, int confirmed, int expected) =>
        Assert.Equal(expected, PublicScheduleClient.SeatsLeft(capacity, confirmed));
}
