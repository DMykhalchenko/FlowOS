// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using ScheduleSlotId = FlowOS.Modules.Scheduling.Domain.ValueObjects.ScheduleSlotId;

namespace FlowOS.Tests.Component;

// DEC-282 (#8781) / D27-G2 — a practitioner's class in a studio's hall has a queue of ACTORS. The studio that owns the hall sees a number (the feed's «+N»)
// and never the people; the teacher whose class it is reads the same queue by name. Both views run on the real client over real handlers.
public sealed class WaitlistClientActorEntriesTests
{
    private static readonly DateTimeOffset Start = new(2099, 1, 2, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Joined = Start.AddDays(-2);
    private static readonly TenantId Hall = TenantId.New();
    private static readonly BookingSlotId Slot = BookingSlotId.New();

    private static WaitlistEntry ActorEntry(PlatformActorId actor, int position) =>
        WaitlistEntry.Join(
            Hall, BookingSubject.OfActor(actor), Slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false,
            slotStatusIsBookingOpen: true, nextPosition: position, slotStartUtc: Start, nowUtc: Joined, bookerHasActiveBooking: false);

    private static WaitlistEntry ClientEntry(ClientId client, int position) =>
        WaitlistEntry.Join(
            Hall, client, Slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false,
            slotStatusIsBookingOpen: true, nextPosition: position, slotStartUtc: Start, nowUtc: Joined, bookerHasActiveBooking: false);

    private static WaitlistClient Build(IReadOnlyList<WaitlistEntry> entries, IReadOnlyList<Client> clients, string? actorName, ScheduleSlot? teacherSlot = null)
    {
        var waitlist = Substitute.For<IWaitlistRepository>();
        waitlist.GetInWindowAsync(Arg.Any<TenantId>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<WaitlistEntry>>(entries));
        waitlist.GetBySlotIdsAsync(Arg.Any<IReadOnlyCollection<BookingSlotId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<WaitlistEntry>>(entries));

        var crm = Substitute.For<IClientRepository>();
        crm.GetByIdsAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<FlowOS.Modules.CRM.Domain.ValueObjects.ClientId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<Client>>(clients));

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetByIdsAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<ScheduleSlotId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ScheduleSlot>>(teacherSlot is null ? [] : [teacherSlot]));
        slots.GetOwnedOrLedInWindowAsync(
                Arg.Any<PlatformActorId>(), Arg.Any<IReadOnlyList<StudioInstructorId>>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ScheduleSlot>>(teacherSlot is null ? [] : [teacherSlot]));
        var instructors = Substitute.For<IStudioInstructorRepository>();
        instructors.GetByLinkedActorIdsAsync(Arg.Any<IReadOnlyList<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<StudioInstructor>>([]));

        var students = Substitute.For<IStudentClient>();
        students.GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(actorName is null
                ? Task.FromResult<StudentProfileDto?>(null)
                : Task.FromResult<StudentProfileDto?>(new StudentProfileDto(
                    Guid.NewGuid(), Guid.NewGuid(), actorName, "Active", [], false, null, Joined)));
        var practitioners = Substitute.For<IPractitionerClient>();

        var services = new ServiceCollection();
        services.AddScoped(_ => new GetTenantWaitlistInWindowQueryHandler(waitlist));
        services.AddScoped(_ => new GetWaitlistForSlotsQueryHandler(waitlist));
        services.AddScoped(_ => new GetClientsByIdsQueryHandler(crm));
        services.AddScoped(_ => new GetSlotsByIdsQueryHandler(slots));
        services.AddScoped(_ => new GetTeacherSlotsInWindowQueryHandler(slots, instructors));
        services.AddScoped(_ => students);
        services.AddScoped(_ => practitioners);
        return new WaitlistClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }

    // The host's window: the client's row is there with their name; the actor's entry is NOT — no row, no name, no actor id, no face.
    [Fact]
    public async Task TheHostsWindow_NamesTheClient_AndShowsNothingOfTheActor()
    {
        var crmClient = Client.Create(Hall, "Ніна", "Клієнт", "nina@example.com", gdprConsentGiven: true);
        var actor = PlatformActorId.New();
        var entries = new[] { ClientEntry(new ClientId(crmClient.Id.Value), 1), ActorEntry(actor, 2) };
        var client = Build(entries, [crmClient], actorName: "Марія Учениця");

        var rows = await client.GetInWindowAsync(Hall, Start.AddDays(-3), Start.AddDays(1), CancellationToken.None);

        var row = Assert.Single(rows);
        Assert.Equal("Ніна Клієнт", row.ClientName);
        Assert.DoesNotContain(rows, r => r.ClientId == actor.Value || r.ClientActorId == actor.Value || r.ClientName == "Марія Учениця");
    }

    // The teacher whose class it is reads the same queue by name: the actor's entry is a row, named by their profile, with their id for the face;
    // no CRM client is looked up for them.
    [Fact]
    public async Task TheTeachersWindow_NamesTheActorFromTheirProfile()
    {
        var actor = PlatformActorId.New();
        var slot = ScheduleSlot.Create(Hall, "Hatha", new TimeRange(Start, Start.AddHours(1)), 10, "Hatha", HallId.New());
        var entry = WaitlistEntry.Join(
            Hall, BookingSubject.OfActor(actor), new BookingSlotId(slot.Id.Value), bookerIsSlotInstructor: false, slotAtCapacity: true,
            duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: Start, nowUtc: Joined, bookerHasActiveBooking: false);
        var client = Build([entry], [], actorName: "Марія Учениця", teacherSlot: slot);

        var rows = await client.GetForTeacherInWindowAsync(PlatformActorId.New(), Start.AddDays(-1), Start.AddDays(1), CancellationToken.None);

        var row = Assert.Single(rows);
        Assert.Equal("Марія Учениця", row.ClientName);
        Assert.Equal(actor.Value, row.ClientActorId);
        Assert.Equal(1, row.Position);
        Assert.Equal(Hall.Value, row.TenantId);
    }
}
