using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Web.Booking;
using FlowOS.Web.CRM;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

/// <summary>
/// #3120 — the resolution half of consumption at seal.
///
/// <para>The handler tests prove the seal HANDS the right people to the port. This proves the port then
/// draws on the right membership, and on nobody else's. That is where the money decision actually lives:
/// the handler only knows subjects, and every judgement about which booking admitted whom, whose
/// membership is spent, and who cannot be charged at all is made here.</para>
/// </summary>
public sealed class SealedVisitConsumptionAdapterTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private sealed record ConsumedCall(Guid MembershipId, Guid AttendanceId, Guid BookingId);

    private sealed class RecordingConsume : IMembershipConsumePort
    {
        public List<ConsumedCall> Calls { get; } = [];

        /// <summary>Memberships whose draw blows up — for the partial-failure case.</summary>
        public HashSet<Guid> Failing { get; } = [];

        public Task ConsumeVisitAsync(TenantId tenantId, Guid membershipId, Guid attendanceId, Guid bookingId, CancellationToken ct)
        {
            if (Failing.Contains(membershipId))
                throw new InvalidOperationException("membership.consume_exploded");

            Calls.Add(new ConsumedCall(membershipId, attendanceId, bookingId));
            return Task.CompletedTask;
        }
    }

    // NSubstitute rather than hand-written stubs: IBookingAdminClient and ICrmAdminClient are broad
    // surfaces and this exercises two methods of them. A hand-rolled fake would be forty lines of
    // NotImplementedException whose only real effect is to break every time an unrelated method is added.
    private static (ISealedVisitConsumptionPort Port, RecordingConsume Consumed) BuildWith(
        IReadOnlyList<BookingDto> slotBookings, IReadOnlyDictionary<Guid, ClientDto?> clients)
    {
        var bookings = Substitute.For<IBookingAdminClient>();
        bookings.GetSlotBookingsAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(slotBookings);

        var crm = Substitute.For<ICrmAdminClient>();
        crm.GetClientAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult(clients.TryGetValue(ci.ArgAt<Guid>(1), out var c) ? c : null));

        return Build(bookings, crm);
    }

    private static (ISealedVisitConsumptionPort Port, RecordingConsume Consumed) Build(IBookingAdminClient bookings, ICrmAdminClient crm)
    {
        var consumed = new RecordingConsume();
        var services = new ServiceCollection();
        services.AddSingleton<IBookingAdminClient>(bookings);
        services.AddSingleton<ICrmAdminClient>(crm);
        services.AddSingleton<IMembershipConsumePort>(consumed);
        var provider = services.BuildServiceProvider();

        var adapter = (ISealedVisitConsumptionPort)Activator.CreateInstance(
            typeof(FlowOS.Web.Adapters.SealedVisitConsumptionAdapter),
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<FlowOS.Web.Adapters.SealedVisitConsumptionAdapter>.Instance)!;

        return (adapter, consumed);
    }

    private static BookingDto AConfirmedBooking(Guid clientId, Guid? membershipId) => new(
        Guid.NewGuid(), clientId, Guid.NewGuid(), "Confirmed",
        DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null, membershipId);

    private static ClientDto AClient(Guid id, Guid? actorId, bool erased = false) =>
        new(id, "A", "Client", "a@example.com", null, "Active", GdprConsentGiven: true, IsErased: erased,
            PrivateNote: null, LinkedActorId: actorId);

    private static ClientDto ALinkedClient(Guid id, Guid actorId) => AClient(id, actorId);

    [Fact]
    public async Task ItDrawsOnTheMembershipTheBookingRecorded()
    {
        var actor = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var membershipId = Guid.NewGuid();
        var booking = AConfirmedBooking(clientId, membershipId);

        var (port, consumed) = BuildWith([booking], new Dictionary<Guid, ClientDto?> { [clientId] = ALinkedClient(clientId, actor) });
        var attendanceId = Guid.NewGuid();

        await port.ConsumeAsync(Tenant, booking.SlotId,
            [new SealedPresence(attendanceId, TrustSubjectRef.From(new PlatformActorId(actor)))],
            CancellationToken.None);

        var call = Assert.Single(consumed.Calls);
        Assert.Equal(membershipId, call.MembershipId);
        Assert.Equal(attendanceId, call.AttendanceId);
        Assert.Equal(booking.Id, call.BookingId);
    }

    [Fact]
    public async Task APayPerClassBooking_DrawsNothing()
    {
        // Null MembershipId is "they paid another way", not a failure (#3096).
        var actor = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var booking = AConfirmedBooking(clientId, membershipId: null);

        var (port, consumed) = BuildWith([booking], new Dictionary<Guid, ClientDto?> { [clientId] = ALinkedClient(clientId, actor) });

        await port.ConsumeAsync(Tenant, booking.SlotId,
            [new SealedPresence(Guid.NewGuid(), TrustSubjectRef.From(new PlatformActorId(actor)))],
            CancellationToken.None);

        Assert.Empty(consumed.Calls);
    }

    [Fact]
    public async Task ItNeverSpendsSomebodyElsesMembership()
    {
        // The failure that matters most, and the reason #3104 refused to re-resolve: two clients on one
        // slot, each with their own membership. A match by anything looser than the exact subject would
        // spend the wrong person's visit — and nothing in the product would show it had happened.
        var presentActor = Guid.NewGuid();
        var otherActor = Guid.NewGuid();
        var presentClient = Guid.NewGuid();
        var otherClient = Guid.NewGuid();
        var presentMembership = Guid.NewGuid();
        var otherMembership = Guid.NewGuid();

        var presentBooking = AConfirmedBooking(presentClient, presentMembership);
        var (port, consumed) = BuildWith(
            [presentBooking, AConfirmedBooking(otherClient, otherMembership)],
            new Dictionary<Guid, ClientDto?>
            {
                [presentClient] = ALinkedClient(presentClient, presentActor),
                [otherClient] = ALinkedClient(otherClient, otherActor),
            });

        // Only ONE of the two was actually marked present.
        await port.ConsumeAsync(Tenant, presentBooking.SlotId,
            [new SealedPresence(Guid.NewGuid(), TrustSubjectRef.From(new PlatformActorId(presentActor)))],
            CancellationToken.None);

        var call = Assert.Single(consumed.Calls);
        Assert.Equal(presentMembership, call.MembershipId);
        Assert.NotEqual(otherMembership, call.MembershipId);
    }

    [Fact]
    public async Task AnUnlinkedClient_IsNeverCharged()
    {
        // DEC-057: no platform identity, so no TrustSubjectRef, so no part and no match. They hold a
        // membership all the same. This asserts the KNOWN gap rather than leaving it to be discovered —
        // the adapter warns about exactly this case, and the roster surfacing is tracked separately.
        var clientId = Guid.NewGuid();
        var booking = AConfirmedBooking(clientId, Guid.NewGuid());

        var (port, consumed) = BuildWith(
            [booking],
            new Dictionary<Guid, ClientDto?> { [clientId] = AClient(clientId, actorId: null) });

        await port.ConsumeAsync(Tenant, booking.SlotId,
            [new SealedPresence(Guid.NewGuid(), TrustSubjectRef.From(new PlatformActorId(Guid.NewGuid())))],
            CancellationToken.None);

        Assert.Empty(consumed.Calls);
    }

    [Fact]
    public async Task OneStudentsFailure_DoesNotAbandonTheRest()
    {
        // #3125 review. Nothing retries consumption: the seal is already durable, the host path refuses a
        // second Seal, and the timeout sweep only ever selects OPEN occurrences. So an exception escaping
        // mid-loop would leave every later student permanently uncharged — a half-paid class with no
        // record of where it stopped — and would propagate into the sweep, stopping other occurrences
        // being sealed at all. Each draw is therefore independent.
        var firstActor = Guid.NewGuid();
        var secondActor = Guid.NewGuid();
        var firstClient = Guid.NewGuid();
        var secondClient = Guid.NewGuid();
        var explodingMembership = Guid.NewGuid();
        var goodMembership = Guid.NewGuid();

        var firstBooking = AConfirmedBooking(firstClient, explodingMembership);
        var (port, consumed) = BuildWith(
            [firstBooking, AConfirmedBooking(secondClient, goodMembership)],
            new Dictionary<Guid, ClientDto?>
            {
                [firstClient] = ALinkedClient(firstClient, firstActor),
                [secondClient] = ALinkedClient(secondClient, secondActor),
            });
        consumed.Failing.Add(explodingMembership);

        await port.ConsumeAsync(Tenant, firstBooking.SlotId,
            [
                new SealedPresence(Guid.NewGuid(), TrustSubjectRef.From(new PlatformActorId(firstActor))),
                new SealedPresence(Guid.NewGuid(), TrustSubjectRef.From(new PlatformActorId(secondActor))),
            ],
            CancellationToken.None);

        // The second student is still charged, and the failure did not escape into the seal caller.
        var call = Assert.Single(consumed.Calls);
        Assert.Equal(goodMembership, call.MembershipId);
    }

    [Fact]
    public async Task TwoConfirmedBookingsForOneClient_DrawOnTheFirstDeterministically()
    {
        // Should be impossible — Booking.Confirm throws booking.duplicate_active_booking — but that guard
        // is a check-then-act on a caller-supplied flag, not a database constraint, so a race can land
        // two. Indexer assignment would pick whichever was enumerated last, charging an arbitrary
        // booking's membership with nothing recording that a choice was made.
        var actor = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var firstMembership = Guid.NewGuid();
        var secondMembership = Guid.NewGuid();

        var first = AConfirmedBooking(clientId, firstMembership);
        var second = AConfirmedBooking(clientId, secondMembership);
        var (port, consumed) = BuildWith(
            [first, second],
            new Dictionary<Guid, ClientDto?> { [clientId] = ALinkedClient(clientId, actor) });

        await port.ConsumeAsync(Tenant, first.SlotId,
            [new SealedPresence(Guid.NewGuid(), TrustSubjectRef.From(new PlatformActorId(actor)))],
            CancellationToken.None);

        var call = Assert.Single(consumed.Calls);
        Assert.Equal(firstMembership, call.MembershipId);
        Assert.Equal(first.Id, call.BookingId);
    }
}
