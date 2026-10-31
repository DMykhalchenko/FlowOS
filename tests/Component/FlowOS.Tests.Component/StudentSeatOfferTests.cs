using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #7353 (board TakeSeat) — the seat OFFERED to a person: who may see it, and what «Відмовитись» does with it.
public sealed class StudentSeatOfferTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Studio = TenantId.New();
    private static readonly PlatformActorId Actor = new(Guid.NewGuid());
    private static readonly SlotId Slot = SlotId.New();
    private static readonly BookingId FreedBooking = BookingId.New();

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static WaitlistEntry Queued(ClientId client, int position) => WaitlistEntry.Join(
        Studio, client, Slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false,
        slotStatusIsBookingOpen: true, nextPosition: position, slotStartUtc: Now.AddHours(3), nowUtc: Now, bookerHasActiveBooking: false);

    private sealed class World
    {
        public required StudentWaitlistClient Client { get; init; }
        public required WaitlistEntry Mine { get; init; }
        public required WaitlistEntry Next { get; init; }
        public required IWaitlistRepository Waitlist { get; init; }
    }

    // The person holds an offer (Mine, promoted); somebody else waits behind them (Next).
    private static World Build(bool classOpen = true, TimeSpan? clockAfterPromotion = null)
    {
        var me = Client.CreateLinked(Studio, Actor, email: null, phone: "+380501112233");
        var mine = Queued(new ClientId(me.Id.Value), 1);
        var next = Queued(ClientId.New(), 2);
        mine.TryPromote(membershipValid: true, FreedBooking, Now.AddHours(3), Now);
        mine.ClearDomainEvents();

        var clients = Substitute.For<IClientRepository>();
        clients.GetByLinkedActorAcrossTenantsAsync(Actor, Arg.Any<CancellationToken>()).Returns([me]);

        var waitlist = Substitute.For<IWaitlistRepository>();
        waitlist.FindPromotedAsync(Studio, Arg.Any<BookingSubject>(), Slot, Arg.Any<CancellationToken>())
            .Returns(call => call.ArgAt<BookingSubject>(1) == BookingSubject.OfClient(new ClientId(me.Id.Value)) ? mine : null);
        waitlist.FindAsync(mine.Id, Studio, Arg.Any<CancellationToken>()).Returns(mine);
        waitlist.GetQueuedBySlotAsync(Studio, Slot, Arg.Any<CancellationToken>()).Returns(
            [.. new[] { mine, next }.Where(e => e.Status == WaitlistStatus.Queued)]);
        waitlist.TrySavePromotionAsync(Arg.Any<WaitlistEntry>(), Arg.Any<CancellationToken>()).Returns(true);

        var scheduleSlot = ScheduleSlot.CreateHistoricalFixture(Studio, "Mat Pilates", new TimeRange(Now.AddHours(3), Now.AddHours(4)), 12, "Pilates", hallId: null);
        if (classOpen)
            scheduleSlot.OpenBooking();
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(scheduleSlot);

        var bookings = Substitute.For<IBookingRepository>();
        bookings.CountConfirmedForSlotAsync(Arg.Any<TenantId>(), Arg.Any<SlotId>(), Arg.Any<CancellationToken>()).Returns(11);

        var clock = new FixedClock(Now + (clockAfterPromotion ?? TimeSpan.Zero));
        var services = new ServiceCollection()
            .AddSingleton<TimeProvider>(clock)
            .AddSingleton(clients)
            .AddSingleton(waitlist)
            .AddSingleton(bookings)
            .AddSingleton(slots)
            .AddSingleton(new GetClassAvailabilityQueryHandler(slots))
            .AddSingleton(new PromoteFromWaitlistHandler(waitlist, bookings, clock: clock))
            .AddSingleton(new DeclineWaitlistPromotionHandler(waitlist))
            .AddSingleton(new AcceptWaitlistPromotionHandler(waitlist))
            .AddSingleton<WaitlistSeatOfferer>()
            .AddLogging()
            .BuildServiceProvider();

        return new World
        {
            Client = new StudentWaitlistClient(services.GetRequiredService<IServiceScopeFactory>()),
            Mine = mine,
            Next = next,
            Waitlist = waitlist,
        };
    }

    [Fact]
    public async Task APersonOfferedTheSeat_SeesItWithItsDeadline()
    {
        var world = Build();

        var offer = await world.Client.GetOfferAsync(Actor, Slot.Value, CancellationToken.None);

        Assert.NotNull(offer);
        Assert.Equal(world.Mine.Id.Value, offer.EntryId);
        Assert.Equal(Studio.Value, offer.TenantId);
        Assert.Equal(world.Mine.PromotionExpiresAtUtc, offer.ExpiresAtUtc);
    }

    [Fact]
    public async Task AnotherPerson_SeesNoOffer()
    {
        var world = Build();

        var offer = await world.Client.GetOfferAsync(new PlatformActorId(Guid.NewGuid()), Slot.Value, CancellationToken.None);

        Assert.Null(offer);
    }

    [Fact]
    public async Task AnOfferThatHasRunOut_IsNoLongerOffered()
    {
        var world = Build(clockAfterPromotion: TimeSpan.FromHours(3));

        Assert.Null(await world.Client.GetOfferAsync(Actor, Slot.Value, CancellationToken.None));
    }

    [Fact]
    public async Task Declining_RemovesTheEntry_AndOffersTheSeatToTheNextPerson()
    {
        var world = Build();

        var declined = await world.Client.DeclineOfferAsync(Actor, Slot.Value, world.Mine.Id.Value, CancellationToken.None);

        Assert.True(declined);
        Assert.Equal(WaitlistStatus.Removed, world.Mine.Status);
        Assert.Equal("promotion_declined", world.Mine.RemovalReasonCode);
        Assert.Equal(WaitlistStatus.Promoted, world.Next.Status);
        Assert.Equal(FreedBooking, world.Next.PromotedForBookingId);
    }

    [Fact]
    public async Task Declining_AClassThatIsNoLongerOpen_OffersTheSeatToNobody()
    {
        var world = Build(classOpen: false);

        var declined = await world.Client.DeclineOfferAsync(Actor, Slot.Value, world.Mine.Id.Value, CancellationToken.None);

        Assert.True(declined);
        Assert.Equal(WaitlistStatus.Removed, world.Mine.Status);
        Assert.Equal(WaitlistStatus.Queued, world.Next.Status);
    }

    [Fact]
    public async Task AnEntryThatIsNotTheirs_IsNotDeclined()
    {
        var world = Build();

        var declined = await world.Client.DeclineOfferAsync(Actor, Slot.Value, world.Next.Id.Value, CancellationToken.None);

        Assert.False(declined);
        Assert.Equal(WaitlistStatus.Promoted, world.Mine.Status);
        Assert.Equal(WaitlistStatus.Queued, world.Next.Status);
    }

    [Fact]
    public async Task Declining_Twice_IsRefusedTheSecondTime()
    {
        var world = Build();
        await world.Client.DeclineOfferAsync(Actor, Slot.Value, world.Mine.Id.Value, CancellationToken.None);

        var again = await world.Client.DeclineOfferAsync(Actor, Slot.Value, world.Mine.Id.Value, CancellationToken.None);

        Assert.False(again);
    }

    // «Взяти місце»: the booking is made elsewhere (a promotion holds no seat); this answers the offer so the expiry job does not hand the same seat on.
    [Fact]
    public async Task Accepting_ClosesTheEntry_AndDoesNotPromoteTheNextPerson()
    {
        var world = Build();

        var accepted = await world.Client.AcceptOfferAsync(Actor, Slot.Value, world.Mine.Id.Value, CancellationToken.None);

        Assert.True(accepted);
        Assert.Equal(WaitlistStatus.Accepted, world.Mine.Status);
        Assert.Equal(WaitlistStatus.Queued, world.Next.Status);
    }

    [Fact]
    public async Task Accepting_AnEntryThatIsNotTheirs_ClosesNothing()
    {
        var world = Build();

        var accepted = await world.Client.AcceptOfferAsync(Actor, Slot.Value, world.Next.Id.Value, CancellationToken.None);

        Assert.False(accepted);
        Assert.Equal(WaitlistStatus.Promoted, world.Mine.Status);
    }

    [Fact]
    public async Task Accepting_AnOfferThatHasRunOut_IsRefused()
    {
        var world = Build(clockAfterPromotion: TimeSpan.FromHours(3));

        var accepted = await world.Client.AcceptOfferAsync(Actor, Slot.Value, world.Mine.Id.Value, CancellationToken.None);

        Assert.False(accepted);
        Assert.Equal(WaitlistStatus.Promoted, world.Mine.Status);
    }

    [Fact]
    public async Task Accepting_Twice_IsRefusedTheSecondTime()
    {
        var world = Build();
        await world.Client.AcceptOfferAsync(Actor, Slot.Value, world.Mine.Id.Value, CancellationToken.None);

        Assert.False(await world.Client.AcceptOfferAsync(Actor, Slot.Value, world.Mine.Id.Value, CancellationToken.None));
    }
}
