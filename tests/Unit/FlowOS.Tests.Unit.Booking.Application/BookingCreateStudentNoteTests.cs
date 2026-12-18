// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Application;

// #7789 — the note typed on the booking form is written by each of the three create commands; a too-long one takes no seat.
public sealed class BookingCreateStudentNoteTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Start = new(2099, 1, 7, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeBookingRepository _repo = new();
    private readonly PlatformActorId _actor = PlatformActorId.New();

    private Task Book(string route, string? note) => route switch
    {
        "studio" => new CreateBookingHandler(_repo).HandleAsync(
            new CreateBookingCommand(Tenant, new ClientId(_actor.Value), SlotId.New(), 10, false, false, Start, true, StudentNote: note) { Author = BookingAuthor.Person }, CancellationToken.None),
        "venueless" => new CreateVenuelessBookingHandler(_repo).HandleAsync(
            new CreateVenuelessBookingCommand(_actor, SlotId.New(), 5, false, Start, true, StudentNote: note) { Author = BookingAuthor.Person }, CancellationToken.None),
        _ => new CreateBookingForActorOnTenantSlotHandler(_repo).HandleAsync(
            new CreateBookingForActorOnTenantSlotCommand(_actor, Tenant, SlotId.New(), 5, true, false, Start, true, StudentNote: note) { Author = BookingAuthor.Person }, CancellationToken.None),
    };

    private async Task<IReadOnlyList<BookingAggregate>> StoredAsync(string route) => route == "studio"
        ? await _repo.GetByClientAsync(Tenant, new ClientId(_actor.Value), 0, 10, CancellationToken.None)
        : await _repo.FindByActorSubjectAsync(_actor, CancellationToken.None);

    [Theory]
    [InlineData("studio")]
    [InlineData("venueless")]
    [InlineData("hall")]
    public async Task TheNoteIsOnTheBooking(string route)
    {
        await Book(route, "  Болить коліно ");

        Assert.Equal("Болить коліно", Assert.Single(await StoredAsync(route)).StudentNote);
    }

    [Theory]
    [InlineData("studio")]
    [InlineData("venueless")]
    [InlineData("hall")]
    public async Task ATooLongNote_TakesNoSeat(string route)
    {
        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => Book(route, new string('а', BookingAggregate.MaxStudentNoteLength + 1)));

        Assert.Equal("booking.student_note_too_long", refusal.Message);
        Assert.Empty(await StoredAsync(route));
    }
}
