// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Wallet;
using NSubstitute;
using Xunit;
using BuildingBlocksActor = FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId;
using ClassBooking = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Component.Wallet;

// #10876 — the passes of a class are marked when what they show changes; a redelivery changes nothing.
public sealed class WalletPassChangeHandlersTests
{
    private static readonly DateTimeOffset Now = new(2030, 1, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Later = Now.AddHours(3);
    private static readonly DateTimeOffset Start = new(2030, 1, 10, 8, 0, 0, TimeSpan.Zero);

    private readonly Guid _slot = Guid.NewGuid();
    private readonly IWalletPassRepository _passes = Substitute.For<IWalletPassRepository>();
    private readonly IBookingRepository _bookings = Substitute.For<IBookingRepository>();

    private ClassBooking Booking() =>
        ClassBooking.CreateForVenuelessEvent(BuildingBlocksActor.New(), new SlotId(_slot), false, true, Start, Now);

    private WalletPass PassFor(ClassBooking booking)
    {
        var pass = WalletPass.Issue(booking.Id.Value, Now);
        _passes.FindByBookingAsync(booking.Id.Value, Arg.Any<CancellationToken>()).Returns(pass);
        return pass;
    }

    private void ClassHolds(params ClassBooking[] bookings) =>
        _bookings.GetBySlotIdsAsync(Arg.Is<IReadOnlyCollection<SlotId>>(ids => ids.Single().Value == _slot), Arg.Any<CancellationToken>())
            .Returns(bookings);

    private WalletPassChanges Changes => new(_passes, _bookings);

    private static OutboxMessage Message<T>(T domainEvent) =>
        OutboxMessage.For(null, typeof(T).FullName!, JsonSerializer.Serialize(domainEvent), Later);

    [Fact]
    public async Task ACancelledBooking_MarksItsPass_AndARedeliveryKeepsTheSameMark()
    {
        var booking = Booking();
        var pass = PassFor(booking);
        booking.Cancel(Later, Start, TimeSpan.FromHours(2), "booking.cancelled_by_student");
        var message = Message(booking.DomainEvents.OfType<FlowOS.Modules.Booking.Domain.Events.BookingCancelled>().Single());
        var handler = new WalletPassOnBookingCancelledHandler(Changes);

        await handler.HandleAsync(message, CancellationToken.None);
        await handler.HandleAsync(message, CancellationToken.None);

        Assert.Equal(Later, pass.ChangedAtUtc);
    }

    [Fact]
    public async Task AnUpdatedClass_MarksEveryPassOfIt_AndSkipsABookingWithout()
    {
        var withPass = Booking();
        var pass = PassFor(withPass);
        ClassHolds(withPass, Booking());

        await new WalletPassOnScheduleUpdatedHandler(Changes).HandleAsync(
            Message(new ScheduleUpdated(null, new ScheduleSlotId(_slot), Later, "Хатха", Start, Start.AddHours(1), "", SlotOwnerFor(), default)),
            CancellationToken.None);

        Assert.Equal(Later, pass.ChangedAtUtc);
        await _passes.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ANewWhatToBring_MarksThePasses()
    {
        var booking = Booking();
        var pass = PassFor(booking);
        ClassHolds(booking);

        await new WalletPassOnWhatToBringChangedHandler(Changes).HandleAsync(
            Message(new SlotWhatToBringChanged(null, new ScheduleSlotId(_slot), Later)),
            CancellationToken.None);

        Assert.Equal(Later, pass.ChangedAtUtc);
    }

    [Fact]
    public async Task ANewLeader_MarksThePasses()
    {
        var booking = Booking();
        var pass = PassFor(booking);
        ClassHolds(booking);

        await new WalletPassOnSlotInstructorAssignedHandler(Changes).HandleAsync(
            Message(new SlotInstructorAssigned(null, new ScheduleSlotId(_slot), new StudioInstructorId(Guid.NewGuid()), Later)),
            CancellationToken.None);

        Assert.Equal(Later, pass.ChangedAtUtc);
    }

    [Fact]
    public async Task AClassWithNoPasses_SavesNothing()
    {
        ClassHolds(Booking());

        await Changes.MarkClassAsync(_slot, Later, CancellationToken.None);

        await _passes.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private static SlotOwner SlotOwnerFor() => SlotOwner.Practitioner(BuildingBlocksActor.New());
}
