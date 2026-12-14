// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Booking.Application;

// D52-X69 (#12188) — the space's proposal to move a booked person: the held seat in the new class, the person's answers and the lapse.
public sealed class BookingTransferProposalHandlerTests
{
    private static readonly DateTimeOffset T0 = new(2030, 1, 3, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset OriginalStart = new(2030, 1, 7, 19, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset NewStart = new(2030, 1, 9, 19, 0, 0, TimeSpan.Zero);

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Rig
    {
        public FakeBookingRepository Repo { get; } = new();
        public Clock Clock { get; } = new(T0);
        public PlatformActorId Host { get; } = PlatformActorId.New();
        public PlatformActorId Person { get; } = PlatformActorId.New();
        public SlotId OriginalSlot { get; } = SlotId.New();
        public SlotId NewSlot { get; } = SlotId.New();
        public BookingId OriginalBookingId { get; private set; }

        public async Task BookOriginalAsync()
        {
            await new CreateVenuelessBookingHandler(Repo, Clock).HandleAsync(
                new CreateVenuelessBookingCommand(Person, OriginalSlot, SlotCapacity: 5, BookerIsSlotInstructor: false, OriginalStart, SlotStatusIsBookingOpen: true) { Author = BookingAuthor.Person }, CancellationToken.None);
            OriginalBookingId = (await Repo.GetBySlotIdsAsync([OriginalSlot], CancellationToken.None)).Single().Id;
        }

        public ProposeBookingTransferCommand Propose(int capacity = 5) =>
            new(Host, Person, OriginalBookingId, OriginalStart, TenantOfPlace: null, NewSlot, capacity, AnswerIsNewSlotInstructor: false, NewSlotStatusIsBookingOpen: true, NewStart);

        public Task<BookingTransferProposalDto> ProposeAsync(int capacity = 5) =>
            new ProposeBookingTransferHandler(Repo, Clock).HandleAsync(Propose(capacity), CancellationToken.None);
    }

    [Fact]
    public async Task AProposalHoldsASeatInTheNewClass_AndLeavesTheOriginalBookingAsItWas()
    {
        var rig = new Rig();
        await rig.BookOriginalAsync();

        var dto = await rig.ProposeAsync();

        Assert.Equal(OriginalStart.AddHours(-2), dto.ExpiresAtUtc);
        var original = (await rig.Repo.GetByIdsAsync([rig.OriginalBookingId], CancellationToken.None)).Single();
        Assert.Equal(BookingStatus.Confirmed, original.Status);
        Assert.Equal(1, (await rig.Repo.CountHeldInvitationsForSlotsAsync([rig.NewSlot], T0, CancellationToken.None))[rig.NewSlot]);
    }

    [Fact]
    public async Task TheHeldSeatIsTheLastSeat_SoANewClassOfOneSeatCannotBeProposedTwice()
    {
        var rig = new Rig();
        await rig.BookOriginalAsync();
        await rig.ProposeAsync(capacity: 1);

        var other = new Rig();
        var second = new ProposeBookingTransferHandler(rig.Repo, rig.Clock);
        await new CreateVenuelessBookingHandler(rig.Repo, rig.Clock).HandleAsync(
            new CreateVenuelessBookingCommand(other.Person, rig.OriginalSlot, 5, false, OriginalStart, true) { Author = BookingAuthor.Person }, CancellationToken.None);
        var secondOriginal = (await rig.Repo.GetBySlotIdsAsync([rig.OriginalSlot], CancellationToken.None)).Single(b => b.Id != rig.OriginalBookingId).Id;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => second.HandleAsync(
            new ProposeBookingTransferCommand(rig.Host, other.Person, secondOriginal, OriginalStart, null, rig.NewSlot, 1, false, true, NewStart), CancellationToken.None));

        Assert.Equal("booking.class_is_full", ex.Message);
    }

    [Fact]
    public async Task ABookingCarriesOneOpenProposalAtATime()
    {
        var rig = new Rig();
        await rig.BookOriginalAsync();
        await rig.ProposeAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => rig.ProposeAsync());

        Assert.Equal("booking.transfer_already_proposed", ex.Message);
    }

    [Fact]
    public async Task ThePersonAlreadyOnTheNewClassIsADuplicate_AndTheSameClassIsRefused()
    {
        var rig = new Rig();
        await rig.BookOriginalAsync();
        await new CreateVenuelessBookingHandler(rig.Repo, rig.Clock).HandleAsync(
            new CreateVenuelessBookingCommand(rig.Person, rig.NewSlot, 5, false, NewStart, true) { Author = BookingAuthor.Person }, CancellationToken.None);

        Assert.Equal("booking.duplicate_active_booking", (await Assert.ThrowsAsync<InvalidOperationException>(() => rig.ProposeAsync())).Message);

        var same = rig.Propose() with { NewSlotId = rig.OriginalSlot };
        Assert.Equal("booking.transfer_same_class", (await Assert.ThrowsAsync<InvalidOperationException>(
            () => new ProposeBookingTransferHandler(rig.Repo, rig.Clock).HandleAsync(same, CancellationToken.None))).Message);
    }

    [Fact]
    public async Task OnlyAConfirmedBookingCanBeMoved()
    {
        var rig = new Rig();
        await rig.BookOriginalAsync();
        var proposalDto = await rig.ProposeAsync();
        var proposal = proposalDto.BookingId;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new ProposeBookingTransferHandler(rig.Repo, rig.Clock).HandleAsync(
            rig.Propose() with { FromBookingId = new BookingId(proposal), NewSlotId = SlotId.New() }, CancellationToken.None));

        Assert.Equal("booking.transfer_requires_confirmed_booking", ex.Message);
    }

    [Fact]
    public async Task ThePersonAgreeing_ConfirmsTheHeldSeat_AndOnlyTheNamedAccountMay()
    {
        var rig = new Rig();
        await rig.BookOriginalAsync();
        var dto = await rig.ProposeAsync();
        var accept = new AcceptBookingTransferHandler(rig.Repo, rig.Clock);

        var stranger = await Assert.ThrowsAsync<InvalidOperationException>(() => accept.HandleAsync(
            new AcceptBookingTransferCommand(PlatformActorId.New(), new BookingId(dto.BookingId), SlotCapacity: 5), CancellationToken.None));
        Assert.Equal("booking.transfer_not_found", stranger.Message);

        await accept.HandleAsync(new AcceptBookingTransferCommand(rig.Person, new BookingId(dto.BookingId), SlotCapacity: 5), CancellationToken.None);

        var confirmed = (await rig.Repo.FindTransferProposalAsync(new BookingId(dto.BookingId), CancellationToken.None))!;
        Assert.Equal(BookingStatus.Confirmed, confirmed.Status);
    }

    [Fact]
    public async Task DecliningWithdrawingAndTheSweep_EachFreeTheSeat_AndTheHostAloneWithdraws()
    {
        var rig = new Rig();
        await rig.BookOriginalAsync();
        var dto = await rig.ProposeAsync();
        var id = new BookingId(dto.BookingId);

        var notHost = await Assert.ThrowsAsync<InvalidOperationException>(() => new WithdrawBookingTransferHandler(rig.Repo, rig.Clock)
            .HandleAsync(new WithdrawBookingTransferCommand(PlatformActorId.New(), id), CancellationToken.None));
        Assert.Equal("booking.transfer_not_found", notHost.Message);

        await new WithdrawBookingTransferHandler(rig.Repo, rig.Clock).HandleAsync(new WithdrawBookingTransferCommand(rig.Host, id), CancellationToken.None);
        Assert.Equal("transfer_withdrawn", (await rig.Repo.FindTransferProposalAsync(id, CancellationToken.None))!.CancellationReasonCode);
        Assert.Empty(await rig.Repo.CountHeldInvitationsForSlotsAsync([rig.NewSlot], T0, CancellationToken.None));

        var second = await rig.ProposeAsync();
        await new DeclineBookingTransferHandler(rig.Repo, rig.Clock).HandleAsync(new DeclineBookingTransferCommand(rig.Person, new BookingId(second.BookingId)), CancellationToken.None);
        Assert.Equal("transfer_declined", (await rig.Repo.FindTransferProposalAsync(new BookingId(second.BookingId), CancellationToken.None))!.CancellationReasonCode);

        var third = await rig.ProposeAsync();
        rig.Clock.Now = OriginalStart.AddHours(-2);
        var lapsed = await new ExpireBookingInvitationsHandler(rig.Repo, rig.Clock).HandleAsync(new ExpireBookingInvitationsCommand(), CancellationToken.None);
        Assert.Equal(1, lapsed);
        Assert.Equal("transfer_expired", (await rig.Repo.FindTransferProposalAsync(new BookingId(third.BookingId), CancellationToken.None))!.CancellationReasonCode);
    }

    [Fact]
    public async Task AProposalIsNeverReadAsAnInvitationOfATeacher()
    {
        var rig = new Rig();
        await rig.BookOriginalAsync();
        var dto = await rig.ProposeAsync();

        Assert.Null(await rig.Repo.FindInvitationAsync(new BookingId(dto.BookingId), CancellationToken.None));
        Assert.Empty(await rig.Repo.GetOpenInvitationsForStudentAsync(rig.Person, T0, CancellationToken.None));
        Assert.Empty(await rig.Repo.GetOpenInvitationsByTeacherAsync(rig.Host, rig.Person, T0, CancellationToken.None));
    }
}
