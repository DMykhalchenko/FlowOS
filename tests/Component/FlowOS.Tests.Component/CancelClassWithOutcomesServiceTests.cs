// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using NSubstitute;

namespace FlowOS.Tests.Component;

// DEC-405 / #10302 — a caller who cannot see the class writes nothing: no choices, no cancellation.
public sealed class CancelClassWithOutcomesServiceTests
{
    [Fact]
    public async Task ASlotTheCallerCannotSee_RefusesBeforeAnyChoiceIsWritten()
    {
        var slots = Substitute.For<IScheduleSlotRepository>();
        var bookings = Substitute.For<IBookingRepository>();
        var service = new CancelClassWithOutcomesService(
            new GetSlotForEditHandler(slots), new ChooseClassCancelOutcomesHandler(bookings), new CancelSlotHandler(slots));
        var outcomes = new Dictionary<BookingId, ClassCancelOutcome> { [BookingId.New()] = ClassCancelOutcome.Move };

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => service.CancelAsync(
            TenantId.New(), new ScheduleSlotId(Guid.NewGuid()), "host_cancelled", null, outcomes, CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", error.Message);
        await bookings.DidNotReceiveWithAnyArgs().GetBySlotIdsAsync(default!, default);
        await bookings.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }
}
