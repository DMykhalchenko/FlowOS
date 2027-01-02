using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.CRM;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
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
    private static readonly DateTimeOffset ClassEndedAt = new(2026, 10, 20, 18, 0, 0, TimeSpan.Zero);

    private sealed record ConsumedCall(Guid MembershipId, Guid AttendanceId, Guid BookingId, DateTimeOffset ClassEndedAt);

    private sealed class CapturingLogger : ILogger<FlowOS.Web.Adapters.SealedVisitConsumptionAdapter>
    {
        public List<LogLevel> Levels { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Levels.Add(logLevel);
    }

    private sealed class RecordingConsume : IMembershipConsumePort
    {
        public List<ConsumedCall> Calls { get; } = [];

        /// <summary>Memberships whose draw blows up — for the partial-failure case.</summary>
        public HashSet<Guid> Failing { get; } = [];

        /// <summary>Memberships whose draw is refused by the unique index — the visit was already drawn (AUD-MEMB-008).</summary>
        public HashSet<Guid> AlreadyDrawn { get; } = [];

        /// <summary>Memberships that refuse the draw with their own business answer (#14054).</summary>
        public Dictionary<Guid, string> Refusing { get; } = [];

        public Task ConsumeVisitAsync(TenantId tenantId, Guid membershipId, Guid attendanceId, Guid bookingId, Guid? clientId, DateTimeOffset classEndedAt, CancellationToken ct)
        {
            if (Refusing.TryGetValue(membershipId, out var refusal))
                throw new InvalidOperationException(refusal);

            if (Failing.Contains(membershipId))
                throw new InvalidOperationException("membership.consume_exploded");

            if (AlreadyDrawn.Contains(membershipId))
                throw new DbUpdateException("duplicate", new PostgresException("duplicate key", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation));

            Calls.Add(new ConsumedCall(membershipId, attendanceId, bookingId, classEndedAt));
            return Task.CompletedTask;
        }
    }

    // NSubstitute rather than hand-written stubs: IBookingAdminClient and ICrmAdminClient are broad
    // surfaces and this exercises two methods of them. A hand-rolled fake would be forty lines of
    // NotImplementedException whose only real effect is to break every time an unrelated method is added.
    private static (ISealedVisitConsumptionPort Port, RecordingConsume Consumed) BuildWith(
        IReadOnlyList<BookingDto> slotBookings, IReadOnlyDictionary<Guid, ClientDto?> clients,
        ILogger<FlowOS.Web.Adapters.SealedVisitConsumptionAdapter>? logger = null, IMembershipRepository? memberships = null)
    {
        var bookings = Substitute.For<IBookingAdminClient>();
        bookings.GetSlotBookingsAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(slotBookings);

        var crm = Substitute.For<ICrmAdminClient>();
        crm.GetClientAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult(clients.TryGetValue(ci.ArgAt<Guid>(1), out var c) ? c : null));

        return Build(bookings, crm, logger, memberships);
    }

    private static (ISealedVisitConsumptionPort Port, RecordingConsume Consumed) Build(
        IBookingAdminClient bookings, ICrmAdminClient crm, ILogger<FlowOS.Web.Adapters.SealedVisitConsumptionAdapter>? logger = null,
        IMembershipRepository? memberships = null)
    {
        var consumed = new RecordingConsume();
        var services = new ServiceCollection();
        services.AddSingleton<IBookingAdminClient>(bookings);
        services.AddSingleton<ICrmAdminClient>(crm);
        services.AddSingleton<IMembershipConsumePort>(consumed);
        services.AddSingleton(memberships ?? Substitute.For<IMembershipRepository>());
        var provider = services.BuildServiceProvider();

        var adapter = (ISealedVisitConsumptionPort)Activator.CreateInstance(
            typeof(FlowOS.Web.Adapters.SealedVisitConsumptionAdapter),
            provider.GetRequiredService<IServiceScopeFactory>(),
            logger ?? NullLogger<FlowOS.Web.Adapters.SealedVisitConsumptionAdapter>.Instance,
            TimeProvider.System,
            NoTeacherDraw(provider))!;

        return (adapter, consumed);
    }

    private static FlowOS.Web.Adapters.TeacherVisitRedemption NoTeacherDraw(IServiceProvider provider) => new(
        provider.GetRequiredService<IServiceScopeFactory>(), new OffReleaseFlagGate(),
        new FlowOS.Web.Scheduling.StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build()),
        NullLogger<FlowOS.Web.Adapters.TeacherVisitRedemption>.Instance, TimeProvider.System);

    private static BookingDto AConfirmedBooking(Guid clientId, Guid? membershipId) => new(
        Guid.NewGuid(), FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind.Client, clientId, Guid.NewGuid(), "Confirmed",
        DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null, membershipId);

    private static ClientDto AClient(Guid id, Guid? actorId, bool erased = false) =>
        new(id, "A", "Client", "a@example.com", null, "Active", GdprConsentGiven: true, IsErased: erased,
            PrivateNote: null, LinkedActorId: actorId);

    private static ClientDto ALinkedClient(Guid id, Guid actorId) => AClient(id, actorId);

    // #12681 — a teacher's class in a rented hall holds a student's own booking beside the studio's clients; it is skipped, not read as a client.
    [Fact]
    public async Task AStudentsOwnBooking_IsSkipped_AndTheStudioClientIsStillDrawn()
    {
        var actor = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var membershipId = Guid.NewGuid();
        var booking = AConfirmedBooking(clientId, membershipId);
        var ownBooking = booking with { Id = Guid.NewGuid(), SubjectKind = FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind.PlatformActor, SubjectId = Guid.NewGuid(), MembershipId = null };

        var (port, consumed) = BuildWith([ownBooking, booking], new Dictionary<Guid, ClientDto?> { [clientId] = ALinkedClient(clientId, actor) });

        await port.ConsumeAsync(Tenant, booking.SlotId, ClassEndedAt,
            [new SealedPresence(Guid.NewGuid(), TrustSubjectRef.From(new PlatformActorId(actor)))],
            CancellationToken.None);

        Assert.Equal(membershipId, Assert.Single(consumed.Calls).MembershipId);
    }

    [Fact]
    public async Task ItDrawsOnTheMembershipTheBookingRecorded()
    {
        var actor = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var membershipId = Guid.NewGuid();
        var booking = AConfirmedBooking(clientId, membershipId);

        var (port, consumed) = BuildWith([booking], new Dictionary<Guid, ClientDto?> { [clientId] = ALinkedClient(clientId, actor) });
        var attendanceId = Guid.NewGuid();

        await port.ConsumeAsync(Tenant, booking.SlotId, ClassEndedAt,
            [new SealedPresence(attendanceId, TrustSubjectRef.From(new PlatformActorId(actor)))],
            CancellationToken.None);

        var call = Assert.Single(consumed.Calls);
        Assert.Equal(membershipId, call.MembershipId);
        Assert.Equal(attendanceId, call.AttendanceId);
        Assert.Equal(booking.Id, call.BookingId);
    }

    // #13667, DEC-451 — a child on the family's membership has no account; their surrogate presence draws the visit. The same client who is not a child on it draws nothing.
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task AChildOfTheMembershipWithNoAccount_IsDrawnOn_AndAnyOtherClientWithoutOneIsNot(bool isChild, int draws)
    {
        var clientId = Guid.NewGuid();
        var membership = Membership.Create(Tenant, MembershipClientId.New(), "Family", 8, ClassEndedAt.AddDays(-5), ClassEndedAt.AddDays(30), purchasedAt: ClassEndedAt.AddDays(-5), seats: 4, allowsChildren: true);
        membership.AddMember(new MembershipClientId(clientId), isChild, ClassEndedAt.AddDays(-4));
        var memberships = Substitute.For<IMembershipRepository>();
        memberships.FindAsync(membership.Id, Tenant, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Membership?>(membership));
        var booking = AConfirmedBooking(clientId, membership.Id.Value);

        var (port, consumed) = BuildWith([booking], new Dictionary<Guid, ClientDto?> { [clientId] = AClient(clientId, actorId: null) }, memberships: memberships);

        await port.ConsumeAsync(Tenant, booking.SlotId, ClassEndedAt,
            [new SealedPresence(Guid.NewGuid(), TrustSubjectRef.From(Tenant, new FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId(clientId)))],
            CancellationToken.None);

        Assert.Equal(draws, consumed.Calls.Count);
    }

    // #7919 / #7385 — «a booking cancelled as moved_online gives the visit back». The visit is drawn when the occurrence SEALS (#3120, owner
    // ruling 2026-07-20) and only for a confirmed booking, never when the booking is made, so a booking cancelled before the class has drawn nothing
    // and there is nothing to restore. This pins that: of two membership holders on one slot, the one whose booking was cancelled is not drawn on,
    // even if they are in the room, and the confirmed one — the control — is, so the zero is the rule and not an adapter that draws on nobody.
    [Fact]
    public async Task ABookingCancelledBeforeTheClass_NeverDrawsTheMembership_ButTheConfirmedOneBesideItDoes()
    {
        var slotId = Guid.NewGuid();
        var cancelledActor = Guid.NewGuid();
        var confirmedActor = Guid.NewGuid();
        var cancelledClient = Guid.NewGuid();
        var confirmedClient = Guid.NewGuid();
        var cancelledMembership = Guid.NewGuid();
        var confirmedMembership = Guid.NewGuid();
        var cancelled = new BookingDto(
            Guid.NewGuid(), FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind.Client, cancelledClient, slotId, "Cancelled", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null, cancelledMembership);
        var confirmed = new BookingDto(
            Guid.NewGuid(), FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind.Client, confirmedClient, slotId, "Confirmed", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null, confirmedMembership);

        var (port, consumed) = BuildWith(
            [cancelled, confirmed],
            new Dictionary<Guid, ClientDto?>
            {
                [cancelledClient] = ALinkedClient(cancelledClient, cancelledActor),
                [confirmedClient] = ALinkedClient(confirmedClient, confirmedActor),
            });

        await port.ConsumeAsync(Tenant, slotId, ClassEndedAt,
            [
                new SealedPresence(Guid.NewGuid(), TrustSubjectRef.From(new PlatformActorId(cancelledActor))),
                new SealedPresence(Guid.NewGuid(), TrustSubjectRef.From(new PlatformActorId(confirmedActor))),
            ],
            CancellationToken.None);

        var call = Assert.Single(consumed.Calls);
        Assert.Equal(confirmedMembership, call.MembershipId);
        Assert.DoesNotContain(consumed.Calls, c => c.MembershipId == cancelledMembership);
    }

    [Fact]
    public async Task APayPerClassBooking_DrawsNothing()
    {
        // Null MembershipId is "they paid another way", not a failure (#3096).
        var actor = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var booking = AConfirmedBooking(clientId, membershipId: null);

        var (port, consumed) = BuildWith([booking], new Dictionary<Guid, ClientDto?> { [clientId] = ALinkedClient(clientId, actor) });

        await port.ConsumeAsync(Tenant, booking.SlotId, ClassEndedAt,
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
        await port.ConsumeAsync(Tenant, presentBooking.SlotId, ClassEndedAt,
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

        await port.ConsumeAsync(Tenant, booking.SlotId, ClassEndedAt,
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

        await port.ConsumeAsync(Tenant, firstBooking.SlotId, ClassEndedAt,
            [
                new SealedPresence(Guid.NewGuid(), TrustSubjectRef.From(new PlatformActorId(firstActor))),
                new SealedPresence(Guid.NewGuid(), TrustSubjectRef.From(new PlatformActorId(secondActor))),
            ],
            CancellationToken.None);

        // The second student is still charged, and the failure did not escape into the seal caller.
        var call = Assert.Single(consumed.Calls);
        Assert.Equal(goodMembership, call.MembershipId);
    }

    // #12392 — one draw is one unit of work. This port stands for a scoped DbContext whose failed save leaves its changes tracked:
    // after a failure the same instance fails every later call. A draw that shares it takes the rest of the class down with it.
    private sealed class PoisonedAfterFailure(Guid failing, List<Guid> drawn) : IMembershipConsumePort
    {
        private bool _poisoned;

        public Task ConsumeVisitAsync(TenantId tenantId, Guid membershipId, Guid attendanceId, Guid bookingId, Guid? clientId, DateTimeOffset classEndedAt, CancellationToken ct)
        {
            if (_poisoned || membershipId == failing)
            {
                _poisoned = true;
                throw new DbUpdateException("save failed");
            }

            drawn.Add(membershipId);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task AFailedSave_IsNotCarriedIntoTheNextDraw()
    {
        var failingMembership = Guid.NewGuid();
        var goodMembership = Guid.NewGuid();
        var drawn = new List<Guid>();

        var bookings = Substitute.For<IBookingAdminClient>();
        bookings.GetSlotBookingsAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Array.Empty<BookingDto>());
        var services = new ServiceCollection();
        services.AddSingleton(bookings);
        services.AddSingleton(Substitute.For<ICrmAdminClient>());
        services.AddScoped<IMembershipConsumePort>(_ => new PoisonedAfterFailure(failingMembership, drawn));
        await using var provider = services.BuildServiceProvider();
        var port = new FlowOS.Web.Adapters.SealedVisitConsumptionAdapter(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<FlowOS.Web.Adapters.SealedVisitConsumptionAdapter>.Instance,
            TimeProvider.System,
            NoTeacherDraw(provider));

        var failed = await port.ConsumeAsync(Tenant, Guid.NewGuid(), ClassEndedAt,
            [
                new SealedPresence(Guid.NewGuid(), TrustSubjectRef.From(new PlatformActorId(Guid.NewGuid())), failingMembership),
                new SealedPresence(Guid.NewGuid(), TrustSubjectRef.From(new PlatformActorId(Guid.NewGuid())), goodMembership),
            ],
            CancellationToken.None);

        Assert.Equal(goodMembership, Assert.Single(drawn));
        Assert.Equal(failingMembership, Assert.Single(failed).MembershipId);
    }

    // #8656 — the class's date, not the seal's, is what the membership is drawn against; the adapter's only job is to hand it on.
    [Fact]
    public async Task ItHandsTheClassEndToTheDraw_SoTheVisitIsDatedByTheClass()
    {
        var actor = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var booking = AConfirmedBooking(clientId, Guid.NewGuid());
        var (port, consumed) = BuildWith([booking], new Dictionary<Guid, ClientDto?> { [clientId] = ALinkedClient(clientId, actor) });

        await port.ConsumeAsync(Tenant, booking.SlotId, ClassEndedAt,
            [new SealedPresence(Guid.NewGuid(), TrustSubjectRef.From(new PlatformActorId(actor)))],
            CancellationToken.None);

        Assert.Equal(ClassEndedAt, Assert.Single(consumed.Calls).ClassEndedAt);
    }

    // AUD-MEMB-008 — a unique-index refusal means the visit was already drawn. It must not read as «FAILED to draw … Manual repair
    // required»; a genuine failure beside it still must, so the quiet one is the rule and not a logger that stays silent about everything.
    [Fact]
    public async Task ADuplicateDraw_IsNotLoggedAsAFailure_ButARealFailureIs()
    {
        var duplicateActor = Guid.NewGuid();
        var failingActor = Guid.NewGuid();
        var duplicateClient = Guid.NewGuid();
        var failingClient = Guid.NewGuid();
        var duplicateMembership = Guid.NewGuid();
        var failingMembership = Guid.NewGuid();
        var duplicateBooking = AConfirmedBooking(duplicateClient, duplicateMembership);
        var failingBooking = AConfirmedBooking(failingClient, failingMembership);
        var logger = new CapturingLogger();
        var (port, consumed) = BuildWith(
            [duplicateBooking, failingBooking],
            new Dictionary<Guid, ClientDto?>
            {
                [duplicateClient] = ALinkedClient(duplicateClient, duplicateActor),
                [failingClient] = ALinkedClient(failingClient, failingActor),
            },
            logger);
        consumed.AlreadyDrawn.Add(duplicateMembership);

        await port.ConsumeAsync(Tenant, duplicateBooking.SlotId, ClassEndedAt,
            [new SealedPresence(Guid.NewGuid(), TrustSubjectRef.From(new PlatformActorId(duplicateActor)))],
            CancellationToken.None);

        Assert.DoesNotContain(LogLevel.Error, logger.Levels);

        consumed.Failing.Add(failingMembership);
        await port.ConsumeAsync(Tenant, failingBooking.SlotId, ClassEndedAt,
            [new SealedPresence(Guid.NewGuid(), TrustSubjectRef.From(new PlatformActorId(failingActor)))],
            CancellationToken.None);

        Assert.Contains(LogLevel.Error, logger.Levels);
    }

    // #14054 — a membership's own refusal is recorded and told to the studio like any failed draw, and raises no incident.
    [Theory]
    [InlineData("membership.visits_exhausted")]
    [InlineData("membership.expired")]
    [InlineData("membership.not_yet_valid")]
    [InlineData("membership.frozen")]
    [InlineData("membership.not_a_member")]
    public async Task AMembershipsOwnRefusal_IsAWarning_AndIsStillReturned(string refusal)
    {
        var actor = Guid.NewGuid();
        var client = Guid.NewGuid();
        var membership = Guid.NewGuid();
        var booking = AConfirmedBooking(client, membership);
        var logger = new CapturingLogger();
        var (port, consumed) = BuildWith(
            [booking], new Dictionary<Guid, ClientDto?> { [client] = ALinkedClient(client, actor) }, logger);
        consumed.Refusing.Add(membership, refusal);

        var failed = await port.ConsumeAsync(Tenant, booking.SlotId, ClassEndedAt,
            [new SealedPresence(Guid.NewGuid(), TrustSubjectRef.From(new PlatformActorId(actor)))],
            CancellationToken.None);

        Assert.Equal(refusal, Assert.Single(failed).ReasonCode);
        Assert.Contains(LogLevel.Warning, logger.Levels);
        Assert.DoesNotContain(LogLevel.Error, logger.Levels);
    }

    // #8656 — a draw that failed is handed back to the seal handler, with the reason, so the studio can be told; a duplicate is not a failure.
    [Fact]
    public async Task AFailedDraw_IsReturnedWithItsReason_AndADuplicateIsNot()
    {
        var failingActor = Guid.NewGuid();
        var duplicateActor = Guid.NewGuid();
        var failingClient = Guid.NewGuid();
        var duplicateClient = Guid.NewGuid();
        var failingMembership = Guid.NewGuid();
        var duplicateMembership = Guid.NewGuid();
        var failingBooking = AConfirmedBooking(failingClient, failingMembership);
        var duplicateBooking = AConfirmedBooking(duplicateClient, duplicateMembership);
        var (port, consumed) = BuildWith(
            [failingBooking, duplicateBooking],
            new Dictionary<Guid, ClientDto?>
            {
                [failingClient] = ALinkedClient(failingClient, failingActor),
                [duplicateClient] = ALinkedClient(duplicateClient, duplicateActor),
            });
        consumed.Failing.Add(failingMembership);
        consumed.AlreadyDrawn.Add(duplicateMembership);
        var failingAttendance = Guid.NewGuid();

        var failed = await port.ConsumeAsync(Tenant, failingBooking.SlotId, ClassEndedAt,
            [
                new SealedPresence(failingAttendance, TrustSubjectRef.From(new PlatformActorId(failingActor))),
                new SealedPresence(Guid.NewGuid(), TrustSubjectRef.From(new PlatformActorId(duplicateActor))),
            ],
            CancellationToken.None);

        var one = Assert.Single(failed);
        Assert.Equal(failingAttendance, one.AttendanceId);
        Assert.Equal(failingMembership, one.MembershipId);
        Assert.Equal("membership.consume_exploded", one.ReasonCode);
    }

    // #6398 — a walk-in with no confirmed booking, whose part recorded a membership at admission
    // (AttachConfirmedWalkIn, phone door S7). No booking claims the subject, so the port falls through to
    // the part's own recorded membership rather than logging "no confirmed booking — no visit consumed".
    [Fact]
    public async Task ACoveredWalkInWithNoBooking_DrawsOnItsRecordedMembership()
    {
        var actor = Guid.NewGuid();
        var membershipId = Guid.NewGuid();
        var attendanceId = Guid.NewGuid();

        var (port, consumed) = BuildWith([], new Dictionary<Guid, ClientDto?>());

        await port.ConsumeAsync(Tenant, Guid.NewGuid(), ClassEndedAt,
            [new SealedPresence(attendanceId, TrustSubjectRef.From(new PlatformActorId(actor)), membershipId)],
            CancellationToken.None);

        var call = Assert.Single(consumed.Calls);
        Assert.Equal(membershipId, call.MembershipId);
        Assert.Equal(attendanceId, call.AttendanceId);
    }

    // Pay-per-class walk-in (or one added with nothing covering them) — no booking, no recorded membership.
    // Nothing to draw on; the "no confirmed booking" path, not a failure.
    [Fact]
    public async Task AnUncoveredWalkInWithNoBooking_DrawsNothing()
    {
        var actor = Guid.NewGuid();

        var (port, consumed) = BuildWith([], new Dictionary<Guid, ClientDto?>());

        await port.ConsumeAsync(Tenant, Guid.NewGuid(), ClassEndedAt,
            [new SealedPresence(Guid.NewGuid(), TrustSubjectRef.From(new PlatformActorId(actor)))],
            CancellationToken.None);

        Assert.Empty(consumed.Calls);
    }

    // #6398 review — a confirmed booking always wins over a walk-in's own recorded membership, so the same
    // person is never drawn on twice: the booking path is checked first, and the walk-in fallback is only
    // reached when no booking claims the subject at all (structurally, one ParticipantPart per subject means
    // these never both apply for the same person in production — this proves the PRECEDENCE the port itself
    // enforces, not a state the domain can produce).
    [Fact]
    public async Task AConfirmedBooking_TakesPrecedenceOverAWalkInsRecordedMembership()
    {
        var actor = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var bookingMembership = Guid.NewGuid();
        var walkInMembership = Guid.NewGuid();
        var booking = AConfirmedBooking(clientId, bookingMembership);

        var (port, consumed) = BuildWith([booking], new Dictionary<Guid, ClientDto?> { [clientId] = ALinkedClient(clientId, actor) });

        await port.ConsumeAsync(Tenant, booking.SlotId, ClassEndedAt,
            [new SealedPresence(Guid.NewGuid(), TrustSubjectRef.From(new PlatformActorId(actor)), walkInMembership)],
            CancellationToken.None);

        var call = Assert.Single(consumed.Calls);
        Assert.Equal(bookingMembership, call.MembershipId);
        Assert.NotEqual(walkInMembership, call.MembershipId);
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

        await port.ConsumeAsync(Tenant, first.SlotId, ClassEndedAt,
            [new SealedPresence(Guid.NewGuid(), TrustSubjectRef.From(new PlatformActorId(actor)))],
            CancellationToken.None);

        var call = Assert.Single(consumed.Calls);
        Assert.Equal(firstMembership, call.MembershipId);
        Assert.Equal(first.Id, call.BookingId);
    }
}
