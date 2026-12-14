// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// D52-X69 (#12188) — a proposal to move a booked person, through the real handlers, repository and migration: it is stored with its two facts, holds a seat in the
// new class without touching the original booking, is invisible to the invitation readers, is answered by the named account alone and lapses two hours before the
// original class. The aggregate's own rules have unit coverage (BookingTransferProposalTests); this is what only a database can say.
[Trait("Category", "RequiresContainer")]
[Collection(ScenarioCollection.Name)]
public sealed class SpaceProposesToMoveABookedPersonScenario
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static readonly DateTimeOffset T0 = new(2099, 6, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset OriginalStart = T0.AddDays(5);
    private static readonly DateTimeOffset NewStart = T0.AddDays(7);

    private readonly ScenarioWorld _world;

    public SpaceProposesToMoveABookedPersonScenario(ScenarioWorld world) => _world = world;

    private BookingRepository Repo(BookingDbContext db) => new(db);

    private async Task<(BookingId Original, BookingTransferProposalDto Proposal)> BookAndProposeAsync(
        BookingDbContext db, Clock clock, PlatformActorId host, PlatformActorId person, SlotId originalSlot, SlotId newSlot, int newCapacity)
    {
        var repo = Repo(db);
        await new CreateVenuelessBookingHandler(repo, clock).HandleAsync(
            new CreateVenuelessBookingCommand(person, originalSlot, SlotCapacity: 5, BookerIsSlotInstructor: false, OriginalStart, SlotStatusIsBookingOpen: true) { Author = BookingAuthor.Person }, CancellationToken.None);
        var original = (await repo.GetBySlotIdsAsync([originalSlot], CancellationToken.None)).Single().Id;
        var proposal = await new ProposeBookingTransferHandler(repo, clock).HandleAsync(
            new ProposeBookingTransferCommand(host, person, original, OriginalStart, TenantOfPlace: null, newSlot, newCapacity, AnswerIsNewSlotInstructor: false, NewSlotStatusIsBookingOpen: true, NewStart),
            CancellationToken.None);
        return (original, proposal);
    }

    [Fact]
    public async Task AProposalIsStoredWithItsFacts_HoldsASeat_LeavesTheOriginalBooking_AndIsNotAnInvitation()
    {
        var clock = new Clock(T0);
        var host = PlatformActorId.New();
        var person = PlatformActorId.New();
        var originalSlot = SlotId.New();
        var newSlot = SlotId.New();

        await using var db = new BookingDbContext(_world.OptionsFor<BookingDbContext>());
        var (original, proposal) = await BookAndProposeAsync(db, clock, host, person, originalSlot, newSlot, newCapacity: 1);

        await using var read = new BookingDbContext(_world.OptionsFor<BookingDbContext>());
        var stored = await read.Bookings.SingleAsync(b => b.Id == new BookingId(proposal.BookingId));
        Assert.Equal(BookingStatus.Requested, stored.Status);
        Assert.Equal(original.Value, stored.TransferFromBookingId);
        Assert.Equal(person.Value, stored.TransferAnswerActorId);
        Assert.Equal(host.Value, stored.InvitedByActorId);
        Assert.Equal(OriginalStart.AddHours(-2), stored.InviteExpiresAtUtc);

        Assert.Equal(BookingStatus.Confirmed, (await read.Bookings.SingleAsync(b => b.Id == original)).Status);
        Assert.Equal(1, (await Repo(read).CountHeldInvitationsForSlotsAsync([newSlot], clock.Now, CancellationToken.None))[newSlot]);

        var found = await Repo(read).FindOpenTransferProposalForBookingAsync(original, clock.Now, CancellationToken.None);
        Assert.Equal(proposal.BookingId, found!.Id.Value);
        Assert.Null(await Repo(read).FindInvitationAsync(new BookingId(proposal.BookingId), CancellationToken.None));
        Assert.Empty(await Repo(read).GetOpenInvitationsForStudentAsync(person, clock.Now, CancellationToken.None));
        Assert.Empty(await Repo(read).GetOpenInvitationsByTeacherAsync(host, person, clock.Now, CancellationToken.None));
    }

    [Fact]
    public async Task OnlyTheNamedAccountAgrees_AndTheHeldSeatBecomesAConfirmedBooking()
    {
        var clock = new Clock(T0);
        var host = PlatformActorId.New();
        var person = PlatformActorId.New();

        await using var db = new BookingDbContext(_world.OptionsFor<BookingDbContext>());
        var (_, proposal) = await BookAndProposeAsync(db, clock, host, person, SlotId.New(), SlotId.New(), newCapacity: 1);
        var accept = new AcceptBookingTransferHandler(Repo(db), clock);

        var stranger = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            accept.HandleAsync(new AcceptBookingTransferCommand(PlatformActorId.New(), new BookingId(proposal.BookingId), SlotCapacity: 1), CancellationToken.None));
        Assert.Equal("booking.transfer_not_found", stranger.Message);

        clock.Now = T0.AddHours(3);
        await accept.HandleAsync(new AcceptBookingTransferCommand(person, new BookingId(proposal.BookingId), SlotCapacity: 1), CancellationToken.None);

        await using var read = new BookingDbContext(_world.OptionsFor<BookingDbContext>());
        Assert.Equal(BookingStatus.Confirmed, (await read.Bookings.SingleAsync(b => b.Id == new BookingId(proposal.BookingId))).Status);
    }

    [Fact]
    public async Task AnUnansweredProposalLapsesTwoHoursBeforeTheOriginalClass_AndTheSeatIsFreeAgain()
    {
        var clock = new Clock(T0);
        var newSlot = SlotId.New();

        await using var db = new BookingDbContext(_world.OptionsFor<BookingDbContext>());
        var repo = Repo(db);
        var (_, proposal) = await BookAndProposeAsync(db, clock, PlatformActorId.New(), PlatformActorId.New(), SlotId.New(), newSlot, newCapacity: 1);

        Assert.DoesNotContain(await repo.GetDueInvitationsAsync(clock.Now, 100, CancellationToken.None), b => b.Id.Value == proposal.BookingId);

        clock.Now = OriginalStart.AddHours(-2);
        Assert.Contains(await repo.GetDueInvitationsAsync(clock.Now, 100, CancellationToken.None), b => b.Id.Value == proposal.BookingId);
        await new ExpireBookingInvitationsHandler(repo, clock).HandleAsync(new ExpireBookingInvitationsCommand(), CancellationToken.None);

        await using var read = new BookingDbContext(_world.OptionsFor<BookingDbContext>());
        var lapsed = await read.Bookings.SingleAsync(b => b.Id == new BookingId(proposal.BookingId));
        Assert.Equal(BookingStatus.Cancelled, lapsed.Status);
        Assert.Equal("transfer_expired", lapsed.CancellationReasonCode);
        Assert.False((await Repo(read).CountHeldInvitationsForSlotsAsync([newSlot], clock.Now, CancellationToken.None)).ContainsKey(newSlot));
    }
}
