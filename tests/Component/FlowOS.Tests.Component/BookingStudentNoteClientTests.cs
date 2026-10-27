// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;

namespace FlowOS.Tests.Component;

// #7675 — WHO may read a class's notes is decided in the Web layer; the Booking module cannot tell a leader from
// anybody else. The two readers that must NOT see them are the point of this file.
public sealed class BookingStudentNoteClientTests
{
    private static readonly TenantId Studio = TenantId.New();

    private static (BookingStudentNoteClient Client, IBookingRepository Bookings, ScheduleSlot Slot, PlatformActorId Teacher)
        Setup()
    {
        var teacher = PlatformActorId.New();
        var start = DateTimeOffset.UtcNow.AddDays(1);
        var slot = ScheduleSlot.Create(
            Studio, "Hatha", new TimeRange(start, start.AddHours(1)), 10, "Hatha",
            hallId: null, ownedBy: SlotOwner.Practitioner(teacher));

        var bookings = Substitute.For<IBookingRepository>();
        var withNote = BookingAggregate.Create(
            Studio, BookingClientId.New(), new FlowOS.Modules.Booking.Domain.ValueObjects.SlotId(slot.Id.Value),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: start, nowUtc: DateTimeOffset.UtcNow);
        withNote.Confirm(remainingCapacity: 1, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        withNote.SetStudentNote("коліно", DateTimeOffset.UtcNow);
        bookings.GetBySlotAsync(Studio, Arg.Any<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<BookingAggregate>>([withNote]));

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<ScheduleSlot?>(slot));
        var instructors = Substitute.For<IStudioInstructorRepository>();

        var services = new ServiceCollection();
        services.AddSingleton(bookings);
        services.AddSingleton(slots);
        services.AddSingleton(instructors);
        services.AddSingleton(Substitute.For<IClientRepository>());
        services.AddScoped<FlowOS.Modules.Booking.Application.Queries.GetSlotStudentNotesHandler>();
        services.AddScoped<FlowOS.Modules.Booking.Application.Commands.SetBookingStudentNoteHandler>();
        services.AddScoped<IsActorSlotInstructorHandler>();
        var provider = services.BuildServiceProvider();
        return (new BookingStudentNoteClient(provider.GetRequiredService<IServiceScopeFactory>()), bookings, slot, teacher);
    }

    [Fact]
    public async Task TheClassesLeader_ReadsTheNotes()
    {
        var (client, _, slot, teacher) = Setup();

        var notes = await client.GetForLeaderAsync(Studio.Value, slot.Id.Value, teacher, CancellationToken.None);

        Assert.Equal("коліно", Assert.Single(notes).Note);
    }

    [Fact]
    public async Task TheStudiosHost_WhoDoesNotLeadTheClass_ReadsNothing_AndTheModuleIsNotAsked()
    {
        var (client, bookings, slot, _) = Setup();

        var notes = await client.GetForLeaderAsync(Studio.Value, slot.Id.Value, PlatformActorId.New(), CancellationToken.None);

        Assert.Empty(notes);
        await bookings.DidNotReceive().GetBySlotAsync(
            Arg.Any<TenantId>(), Arg.Any<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AStudentWithNoClientInTheStudio_CannotWriteANote()
    {
        var (client, bookings, _, _) = Setup();

        var ok = await client.SetAsync(Studio.Value, Guid.NewGuid(), PlatformActorId.New(), "коліно", CancellationToken.None);

        Assert.False(ok);
        await bookings.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
