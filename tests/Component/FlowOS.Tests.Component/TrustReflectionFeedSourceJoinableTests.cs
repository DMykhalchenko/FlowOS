using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using AttendanceSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

/// <summary>
/// #3164 — the in-app FEED door for a CONFIRMED BOOKER WHO NEVER GOT A PART. #3161 surfaced participants
/// who HOLD a part; this proves the source ALSO surfaces a booked-but-never-checked-in student (no part at
/// all), and only them — not an unconfirmed booking, not someone who already holds a part (that is #3161's
/// row), not a class whose reflection window has closed.
/// </summary>
public sealed class TrustReflectionFeedSourceJoinableTests
{
    private sealed class AlwaysAssembledStub : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }

    private static readonly IPresenceProof Assembled = new AlwaysAssembledStub();

    private static ActOccurrence ASealedClassWithoutAPartFor(
        TenantId tenant, Guid slotGuid, DateTimeOffset expectedEndAt, params TrustSubjectRef[] presentStudents)
    {
        var host = TrustSubjectRef.From(PlatformActorId.New());
        var occ = ActOccurrence.Open(tenant, new AttendanceSlotId(slotGuid), host, expectedEndAt, "Hatha");
        foreach (var student in presentStudents)
        {
            occ.ExpectPart(ActRole.Student, student);
            occ.RecordStudentPresent(student, host, CommitKind.Booked);
        }
        occ.SealOnTimeout(Assembled);
        return occ;
    }

    private static (Client Client, Booking Booking) AConfirmedBooking(TenantId tenant, PlatformActorId actor, Guid slotGuid)
    {
        var client = Client.CreateLinked(tenant, actor, "booker@example.com");
        var booking = Booking.Create(
            tenant, new BookingClientId(client.Id.Value), new BookingSlotId(slotGuid),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        return (client, booking);
    }

    private static TrustReflectionFeedSource Build(
        Client client, Booking booking, ActOccurrence? occurrenceForSlot,
        EventDetailViewModel? recap = null, IReadOnlyDictionary<Guid, string>? faces = null,
        IReadOnlyList<Booking>? rentedBookings = null)
    {
        var occurrences = Substitute.For<IActOccurrenceRepository>();
        // The pending (#3161) path finds nobody here — this suite isolates the JOIN path.
        occurrences.FindSealedWithinReflectionWindowForSubjectAsync(Arg.Any<TrustSubjectRef>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns<IReadOnlyList<ActOccurrence>>(_ => []);
        occurrences.FindBySlotAsync(Arg.Any<AttendanceSlotId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(occurrenceForSlot);

        var clients = Substitute.For<IClientRepository>();
        clients.GetByLinkedActorAcrossTenantsAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns<IReadOnlyList<Client>>(_ => [client]);

        var bookings = Substitute.For<IBookingRepository>();
        bookings.GetByClientAcrossTenantsAsync(Arg.Any<BookingClientId>(), Arg.Any<CancellationToken>())
            .Returns<IReadOnlyList<Booking>>(_ => [booking]);
        bookings.FindByActorSubjectAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns<IReadOnlyList<Booking>>(_ => rentedBookings ?? []);

        var events = Substitute.For<IEventDetailClient>();
        events.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(recap);

        var services = new ServiceCollection();
        services.AddSingleton(occurrences);
        services.AddSingleton(clients);
        services.AddSingleton(bookings);
        services.AddScoped<GetPendingReflectionsForSubjectQueryHandler>();
        var provider = services.BuildServiceProvider();

        return new TrustReflectionFeedSource(provider.GetRequiredService<IServiceScopeFactory>(), events, new FakePersonAvatarClient(faces));
    }

    private static EventDetailViewModel Recap(Guid slotId, string title, string studioName, Guid tenantId, Guid? instructorActorId) =>
        new(slotId, title, DateTimeOffset.UtcNow.AddHours(-2), DateTimeOffset.UtcNow.AddHours(-1),
            studioName, tenantId, InstructorDisplayName: "Маргарита", instructorActorId, Capacity: 10, Booked: 5,
            Status: "Sealed", HallName: null, PriceKopecks: null);

    private static Task<IReadOnlyList<IEventFeedItem>> Load(TrustReflectionFeedSource source, PlatformActorId actor)
        => source.GetAsync(actor, DateTimeOffset.UtcNow.AddDays(-7), DateTimeOffset.UtcNow.AddDays(1));

    [Fact]
    public async Task SurfacesAJoinableClosing_ForANoPartConfirmedBooker()
    {
        var actor = PlatformActorId.New();
        var tenant = TenantId.New();
        var slot = Guid.NewGuid();
        var (client, booking) = AConfirmedBooking(tenant, actor, slot);
        // Sealed with a DIFFERENT student present — the booker themselves holds no part.
        var occ = ASealedClassWithoutAPartFor(tenant, slot, DateTimeOffset.UtcNow, TrustSubjectRef.From(PlatformActorId.New()));

        var items = await Load(Build(client, booking, occ), actor);

        var item = Assert.Single(items.OfType<TrustReflectionFeedItem>());
        Assert.Equal(occ.Id.Value, item.OccurrenceId);

        // #13699 — «Ні» to «Ви були на занятті?» leaves no part behind, so the finished reflection is what closes this door.
        occ.FinishReflection(TrustSubjectRef.From(actor), occ.ExpectedEndAt);
        Assert.Empty((await Load(Build(client, booking, occ), actor)).OfType<TrustReflectionFeedItem>());
    }

    // #7480 — a class a practitioner gave in a rented hall is booked by the person's own actor under the hall's
    // tenant: there is no studio Client for them, and the door must still open.
    [Fact]
    public async Task SurfacesAJoinableClosing_ForARentedHallBooking_ByTheActorSubject()
    {
        var actor = PlatformActorId.New();
        var tenant = TenantId.New();
        var slot = Guid.NewGuid();
        var (otherClient, otherBooking) = AConfirmedBooking(tenant, PlatformActorId.New(), Guid.NewGuid());
        var rented = Booking.CreateForActorOnTenantSlot(
            actor, tenant, new BookingSlotId(slot), slotOwnerIsPractitioner: true, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: new DateTimeOffset(2030, 1, 7, 10, 0, 0, TimeSpan.Zero), nowUtc: new DateTimeOffset(2030, 1, 7, 9, 0, 0, TimeSpan.Zero));
        rented.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        var occ = ASealedClassWithoutAPartFor(tenant, slot, new DateTimeOffset(2030, 1, 7, 9, 0, 0, TimeSpan.Zero), TrustSubjectRef.From(PlatformActorId.New()));

        var source = Build(otherClient, otherBooking, occ, rentedBookings: [rented]);
        var items = await Load(source, actor);

        Assert.Contains(items.OfType<TrustReflectionFeedItem>(), i => i.OccurrenceId == occ.Id.Value);
    }

    // #13889 — a class of the last evening of a month, closed when the next month had begun: the calendar of the month it was held in shows it, the next month's does not,
    // and the feed, whose axis is the moment of closing, reads it the other way round.
    [Fact]
    public async Task AWindowOfTheCalendar_IsReadByTheClassesOwnHour_AndTheFeedsByTheMomentOfClosing()
    {
        var actor = PlatformActorId.New();
        var tenant = TenantId.New();
        var slot = Guid.NewGuid();
        var (client, booking) = AConfirmedBooking(tenant, actor, slot);
        var occ = ASealedClassWithoutAPartFor(tenant, slot, new DateTimeOffset(2099, 1, 7, 9, 0, 0, TimeSpan.Zero), TrustSubjectRef.From(PlatformActorId.New()));
        var closed = occ.SealedAt!.Value;
        var (start, end, monthEnd) = (closed.AddHours(-3), closed.AddHours(-2), closed.AddHours(-1));
        var recap = Recap(slot, "Hatha", "Studio", tenant.Value, instructorActorId: null) with { StartUtc = start, EndUtc = end };
        var source = Build(client, booking, occ, recap);

        var item = Assert.IsAssignableFrom<IEventFeedItem>(Assert.Single(await source.GetByClassTimeAsync(actor, monthEnd.AddDays(-30), monthEnd)));
        Assert.Equal((start, end, closed), (item.StartUtc, item.EndUtc, item.FeedTime));
        Assert.Empty(await source.GetByClassTimeAsync(actor, monthEnd, monthEnd.AddDays(30)));

        Assert.Empty(await source.GetAsync(actor, monthEnd.AddDays(-30), monthEnd));
        Assert.Single(await source.GetAsync(actor, monthEnd, monthEnd.AddDays(30)));
    }

    // #5698 — the trust question is about the person who TAUGHT the class; their face resolves alongside
    // the recap.
    [Fact]
    public async Task SurfacesAJoinableClosing_WithTheInstructorsFace()
    {
        var actor = PlatformActorId.New();
        var tenant = TenantId.New();
        var slot = Guid.NewGuid();
        var instructorActorId = Guid.NewGuid();
        var (client, booking) = AConfirmedBooking(tenant, actor, slot);
        var occ = ASealedClassWithoutAPartFor(tenant, slot, DateTimeOffset.UtcNow, TrustSubjectRef.From(PlatformActorId.New()));
        var recap = Recap(slot, "Ранкова Hatha", "Studio", tenant.Value, instructorActorId);

        var source = Build(client, booking, occ, recap, faces: new Dictionary<Guid, string> { [instructorActorId] = "media/instructor.jpg" });
        var item = Assert.Single((await Load(source, actor)).OfType<TrustReflectionFeedItem>());

        Assert.Equal("media/instructor.jpg", ((IEventFeedItem)item).InstructorPhotoUrl);
    }

    // #5698 — the negative control: no instructor actor on the recap, no face to resolve.
    [Fact]
    public async Task SurfacesAJoinableClosing_WithNoInstructorActor_HasNoFace()
    {
        var actor = PlatformActorId.New();
        var tenant = TenantId.New();
        var slot = Guid.NewGuid();
        var (client, booking) = AConfirmedBooking(tenant, actor, slot);
        var occ = ASealedClassWithoutAPartFor(tenant, slot, DateTimeOffset.UtcNow, TrustSubjectRef.From(PlatformActorId.New()));
        var recap = Recap(slot, "Ранкова Hatha", "Studio", tenant.Value, instructorActorId: null);

        var source = Build(client, booking, occ, recap);
        var item = Assert.Single((await Load(source, actor)).OfType<TrustReflectionFeedItem>());

        Assert.Null(((IEventFeedItem)item).InstructorPhotoUrl);
    }

    [Fact]
    public async Task DoesNotSurface_WhenTheBookingIsNotConfirmed()
    {
        var actor = PlatformActorId.New();
        var tenant = TenantId.New();
        var slot = Guid.NewGuid();
        var client = Client.CreateLinked(tenant, actor, "booker@example.com");
        var requested = Booking.Create(
            tenant, new BookingClientId(client.Id.Value), new BookingSlotId(slot),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow); // never Confirmed
        var occ = ASealedClassWithoutAPartFor(tenant, slot, DateTimeOffset.UtcNow, TrustSubjectRef.From(PlatformActorId.New()));

        var items = await Load(Build(client, requested, occ), actor);

        Assert.Empty(items);
    }

    [Fact]
    public async Task DoesNotSurface_WhenTheBookerAlreadyHoldsAPart()
    {
        // They are present, so they hold a part — #3161 owns that row (as a settled/self-attestable
        // reflection), and the join door must NOT double it.
        var actor = PlatformActorId.New();
        var tenant = TenantId.New();
        var slot = Guid.NewGuid();
        var (client, booking) = AConfirmedBooking(tenant, actor, slot);
        var occ = ASealedClassWithoutAPartFor(tenant, slot, DateTimeOffset.UtcNow, TrustSubjectRef.From(actor));

        var items = await Load(Build(client, booking, occ), actor);

        Assert.Empty(items.OfType<TrustReflectionFeedItem>());
    }

    // #6854 — nobody else was Present, so /me/close is the «nothing to process» page (#6849): no door to it.
    [Fact]
    public async Task DoesNotSurface_WhenNobodyElseWasPresent()
    {
        var actor = PlatformActorId.New();
        var tenant = TenantId.New();
        var slot = Guid.NewGuid();
        var (client, booking) = AConfirmedBooking(tenant, actor, slot);
        // An on-schedule open leaves the host Pending, and the timeout seal records them NotFulfilled — so
        // nobody at all is Present.
        var occ = ActOccurrence.OpenOnSchedule(
            tenant, new AttendanceSlotId(slot), TrustSubjectRef.From(PlatformActorId.New()), DateTimeOffset.UtcNow, "Hatha");
        occ.ResolvePendingPartsAsNotFulfilled();
        occ.SealOnTimeout(Assembled);

        var items = await Load(Build(client, booking, occ), actor);

        Assert.Empty(items.OfType<TrustReflectionFeedItem>());
    }

    [Fact]
    public async Task DoesNotSurface_OnceTheReflectionWindowHasClosed()
    {
        var actor = PlatformActorId.New();
        var tenant = TenantId.New();
        var slot = Guid.NewGuid();
        var (client, booking) = AConfirmedBooking(tenant, actor, slot);
        // Ended well beyond the 48h reflection window — the join would be refused, so the door must be gone.
        var ended = DateTimeOffset.UtcNow - ActOccurrence.ReflectionWindow - TimeSpan.FromHours(1);
        var occ = ASealedClassWithoutAPartFor(tenant, slot, ended, TrustSubjectRef.From(PlatformActorId.New()));

        var items = await Load(Build(client, booking, occ), actor);

        Assert.Empty(items.OfType<TrustReflectionFeedItem>());
    }
}
