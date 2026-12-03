// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Platform.Domain.Events;
using FlowOS.Web.Booking;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #12078 — the account merge's Booking step moves the person's bookings AND, after them, their queue places in halls. The payload is the real event
// serialized, so a rename of its fields breaks this and not only the live drain.
public sealed class PlatformAccountsMergedBookingSubjectHandlerTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task TheRetiredAccountsBookingsAndQueuePlaces_AreBothAskedFor_BookingsFirst()
    {
        var survivor = PlatformActorId.New();
        var retired = PlatformActorId.New();
        var bookings = Substitute.For<IBookingRepository>();
        bookings.FindByActorSubjectAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns([]);
        var waitlist = Substitute.For<IWaitlistRepository>();
        waitlist.GetAllByActorAcrossTenantsAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns([]);
        var handler = new PlatformAccountsMergedBookingSubjectHandler(
            new MoveBookingSubjectsOnMergeHandler(bookings, TimeProvider.System),
            new MoveWaitlistEntriesOnMergeHandler(waitlist, bookings, TimeProvider.System));
        var message = OutboxMessage.For(
            null,
            typeof(PlatformAccountsMerged).FullName!,
            JsonSerializer.Serialize(new PlatformAccountsMerged(survivor.Value, retired.Value, Guid.NewGuid(), PlatformActorId.New(), At)),
            At);

        await handler.HandleAsync(message, CancellationToken.None);

        await waitlist.Received(1).GetAllByActorAcrossTenantsAsync(retired, Arg.Any<CancellationToken>());
        Received.InOrder(() =>
        {
            bookings.FindByActorSubjectAsync(retired, Arg.Any<CancellationToken>());
            waitlist.GetAllByActorAcrossTenantsAsync(retired, Arg.Any<CancellationToken>());
        });
    }
}
