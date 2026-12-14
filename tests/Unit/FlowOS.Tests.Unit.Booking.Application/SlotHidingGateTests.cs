// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Hiding;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Booking.Application;

// #10012, DEC-139 — the booking WRITE asks the same question the lists do: a class of a person hidden everywhere (a locked account) cannot be booked, even by a stale page or a direct call. Each refusal is read beside its
// control on the SAME handler and slot, so a handler that refused everything — or the gate wired to the wrong slot — could not pass.
public sealed class SlotHidingGateTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Start = new(2099, 1, 2, 9, 0, 0, TimeSpan.Zero);

    // Any call at all is a failure: the point is that the queue is never reached.
    private class UntouchableProxy : System.Reflection.DispatchProxy
    {
        public int Calls { get; private set; }

        protected override object? Invoke(System.Reflection.MethodInfo? targetMethod, object?[]? args)
        {
            Calls++;
            throw new InvalidOperationException("the waitlist must not be touched for a hidden class");
        }
    }

    private sealed class FixedGate(params SlotId[] hidden) : ISlotHidingGate
    {
        public Task<bool> IsHiddenAsync(SlotId slotId, CancellationToken cancellationToken) => Task.FromResult(hidden.Contains(slotId));
    }

    [Fact]
    public async Task CreateBooking_IsRefusedAsSlotNotFound_ForAHiddenClass_AndStoresNothing_WhileTheOtherSlotBooks()
    {
        var hiddenSlot = SlotId.New();
        var openSlot = SlotId.New();
        var repo = new FakeBookingRepository();
        var handler = new CreateBookingHandler(repo, hidingGate: new FixedGate(hiddenSlot));

        CreateBookingCommand For(SlotId slot) => new(Tenant, new ClientId(Guid.NewGuid()), slot, 10, false, false, Start, true) { Author = BookingAuthor.Person };

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(For(hiddenSlot), CancellationToken.None));
        Assert.Equal("booking.slot_not_found", ex.Message);
        Assert.Empty(await repo.GetBySlotAsync(Tenant, hiddenSlot, CancellationToken.None));

        var booked = await handler.HandleAsync(For(openSlot), CancellationToken.None);
        Assert.Equal("Confirmed", booked.Status);
    }

    [Fact]
    public async Task CreateBooking_WithNoGateRegistered_BooksAsBefore()
    {
        var repo = new FakeBookingRepository();

        var booked = await new CreateBookingHandler(repo).HandleAsync(
            new CreateBookingCommand(Tenant, new ClientId(Guid.NewGuid()), SlotId.New(), 10, false, false, Start, true) { Author = BookingAuthor.Person }, CancellationToken.None);

        Assert.Equal("Confirmed", booked.Status);
    }

    [Fact]
    public async Task BookingAPractitionersClassInAHall_IsRefusedForAHiddenClass_WhileTheOtherSlotBooks()
    {
        var hiddenSlot = SlotId.New();
        var openSlot = SlotId.New();
        var repo = new FakeBookingRepository();
        var handler = new CreateBookingForActorOnTenantSlotHandler(repo, hidingGate: new FixedGate(hiddenSlot));

        CreateBookingForActorOnTenantSlotCommand For(SlotId slot) => new(PlatformActorId.New(), Tenant, slot, 5, true, false, Start, true) { Author = BookingAuthor.Person };

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(For(hiddenSlot), CancellationToken.None));
        Assert.Equal("booking.slot_not_found", ex.Message);
        Assert.Empty(await repo.GetBySlotAsync(Tenant, hiddenSlot, CancellationToken.None));

        Assert.NotNull(await handler.HandleAsync(For(openSlot), CancellationToken.None));
    }

    [Fact]
    public async Task BookingAVenuelessClass_IsRefusedForAHiddenClass_WhileTheOtherSlotBooks()
    {
        var hiddenSlot = SlotId.New();
        var openSlot = SlotId.New();
        var handler = new CreateVenuelessBookingHandler(new FakeBookingRepository(), hidingGate: new FixedGate(hiddenSlot));

        CreateVenuelessBookingCommand For(SlotId slot) => new(PlatformActorId.New(), slot, 5, false, Start, true) { Author = BookingAuthor.Person };

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(For(hiddenSlot), CancellationToken.None));
        Assert.Equal("booking.slot_not_found", ex.Message);

        Assert.NotNull(await handler.HandleAsync(For(openSlot), CancellationToken.None));
    }

    [Fact]
    public async Task JoiningTheWaitlistOfAHiddenClass_IsRefused_BeforeTheQueueIsTouched()
    {
        var hiddenSlot = SlotId.New();
        var waitlist = System.Reflection.DispatchProxy.Create<IWaitlistRepository, UntouchableProxy>();
        var handler = new JoinWaitlistHandler(waitlist, new FakeBookingRepository(), hidingGate: new FixedGate(hiddenSlot));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new JoinWaitlistCommand(Tenant, new ClientId(Guid.NewGuid()), hiddenSlot, 5, Start, true, false), CancellationToken.None));

        Assert.Equal("booking.slot_not_found", ex.Message);
        Assert.Equal(0, ((UntouchableProxy)(object)waitlist).Calls);
    }
}
