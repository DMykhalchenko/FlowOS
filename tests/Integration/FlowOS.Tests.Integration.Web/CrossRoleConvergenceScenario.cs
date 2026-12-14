using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #2990 (epic #2986) — the step that proves the student's money and the studio's records MEET.
//
// Everything before this can pass while the two halves of the system quietly disagree, and that is not
// hypothetical: in #2965 a student's own booking was invisible to them. Bookings store the tenant's CRM
// CLIENT id (DEC-032) and the student's feed resolved the raw ACTOR id instead. Both halves were
// individually correct. Both had tests. Nothing asserted that they converge.
//
// So every assertion here is made from the OTHER role's surface than the one that created the state. A
// scenario that checks a role's own action from that same role's view is a mirror, not a test.
[Trait("Category", "RequiresContainer")]
[Collection(ScenarioCollection.Name)]
public sealed class CrossRoleConvergenceScenario
{
    private const long PriceKopecks = 30000;

    private readonly ScenarioWorld _world;

    public CrossRoleConvergenceScenario(ScenarioWorld world) => _world = world;

    [Fact]
    public async Task TheStudentsBooking_IsVisibleToTheStudent_ThroughTheirOwnActor()
    {
        var world = _world;
        var tenant = TenantId.New();
        var actor = new PlatformActorId(Guid.NewGuid());

        var (crmClientId, _) = await StudentBooksAsync(world, tenant, actor, "dana@example.test");

        // The student's own read: actor → the tenant's CRM client → their bookings. This is the exact
        // chain #2965 broke, and the reason the resolution step exists at all.
        await using var crmDb = new CrmDbContext(world.OptionsFor<CrmDbContext>());
        var theirClients = await new ClientRepository(crmDb)
            .GetByLinkedActorAcrossTenantsAsync(actor, CancellationToken.None);
        var resolved = Assert.Single(theirClients);

        await using var bookingDb = new BookingDbContext(world.OptionsFor<BookingDbContext>());
        var mine = await new GetClientBookingsAcrossTenantsQueryHandler(new BookingRepository(bookingDb))
            .HandleAsync(new GetClientBookingsAcrossTenantsQuery(new ClientId(resolved.Id.Value)), CancellationToken.None);

        Assert.Single(mine);
        Assert.Equal(crmClientId, resolved.Id.Value);
    }

    // The defect encoded directly: reading by the RAW ACTOR id finds nothing. This assertion is what
    // makes the one above meaningful — without it, a future refactor could "simplify" the resolution
    // away and the first test would still pass for a booking that happened to be stored under the actor.
    [Fact]
    public async Task TheSameBooking_IsInvisible_WhenReadByTheRawActorId()
    {
        var world = _world;
        var tenant = TenantId.New();
        var actor = new PlatformActorId(Guid.NewGuid());

        await StudentBooksAsync(world, tenant, actor, "mira@example.test");

        await using var bookingDb = new BookingDbContext(world.OptionsFor<BookingDbContext>());
        var byActor = await new GetClientBookingsAcrossTenantsQueryHandler(new BookingRepository(bookingDb))
            .HandleAsync(new GetClientBookingsAcrossTenantsQuery(new ClientId(actor.Value)), CancellationToken.None);

        Assert.Empty(byActor);
    }

    [Fact]
    public async Task TheStudent_AppearsOnTheHostsClientRoster()
    {
        var world = _world;
        var tenant = TenantId.New();
        var actor = new PlatformActorId(Guid.NewGuid());

        await StudentBooksAsync(world, tenant, actor, "olesia@example.test");

        // The HOST's «Клієнти» cell — a different role's surface reading state the student created.
        await using var crmDb = new CrmDbContext(world.OptionsFor<CrmDbContext>());
        var roster = await new GetTenantClientsInWindowQueryHandler(new ClientRepository(crmDb))
            .HandleAsync(new GetTenantClientsInWindowQuery(
                tenant, world.Clock.Now.AddYears(-1), world.Clock.Now.AddYears(1)), CancellationToken.None);

        Assert.Single(roster, c => c.Email == "olesia@example.test");
    }

    [Fact]
    public async Task ThePayment_AppearsOnTheHostsPaymentsCell_WithTheAmountCharged()
    {
        var world = _world;
        var tenant = TenantId.New();
        var actor = new PlatformActorId(Guid.NewGuid());

        var (crmClientId, _) = await StudentBooksAsync(world, tenant, actor, "yulia@example.test");
        await StudentPaysAsync(world, tenant, crmClientId);

        // The HOST's «Оплати» cell.
        await using var paymentsDb = new PaymentsDbContext(world.OptionsFor<PaymentsDbContext>());
        var window = await new GetTenantPaymentsInWindowQueryHandler(new PaymentRepository(paymentsDb))
            .HandleAsync(new GetTenantPaymentsInWindowQuery(
                tenant, world.Clock.Now.AddYears(-1), world.Clock.Now.AddYears(1)), CancellationToken.None);

        var payment = Assert.Single(window);
        Assert.Equal(PriceKopecks, payment.AmountKopecks);
    }

    // One studio must never see another's client or payment, however the state was created.
    [Fact]
    public async Task AnotherStudio_SeesNeitherTheClientNorThePayment()
    {
        var world = _world;
        var tenant = TenantId.New();
        var otherStudio = TenantId.New();
        var actor = new PlatformActorId(Guid.NewGuid());

        var (crmClientId, _) = await StudentBooksAsync(world, tenant, actor, "nadia@example.test");
        await StudentPaysAsync(world, tenant, crmClientId);

        await using var crmDb = new CrmDbContext(world.OptionsFor<CrmDbContext>());
        var otherRoster = await new GetTenantClientsInWindowQueryHandler(new ClientRepository(crmDb))
            .HandleAsync(new GetTenantClientsInWindowQuery(
                otherStudio, world.Clock.Now.AddYears(-1), world.Clock.Now.AddYears(1)), CancellationToken.None);

        await using var paymentsDb = new PaymentsDbContext(world.OptionsFor<PaymentsDbContext>());
        var otherPayments = await new GetTenantPaymentsInWindowQueryHandler(new PaymentRepository(paymentsDb))
            .HandleAsync(new GetTenantPaymentsInWindowQuery(
                otherStudio, world.Clock.Now.AddYears(-1), world.Clock.Now.AddYears(1)), CancellationToken.None);

        Assert.Empty(otherRoster);
        Assert.Empty(otherPayments);
    }

    // ── the student's act, through the real handlers the booking page uses ───────────────────────────

    private static async Task<(Guid CrmClientId, Guid BookingId)> StudentBooksAsync(
        ScenarioWorld world, TenantId tenant, PlatformActorId actor, string email)
    {
        // DEC-032/#2965 — the booking is stored under the tenant's CRM client id resolved from this
        // actor, never the raw actor id. This single line is the convergence point the whole file is
        // about, so it runs through the real handler rather than being simulated.
        await using var crmDb = new CrmDbContext(world.OptionsFor<CrmDbContext>());
        var crmClientId = await new ResolveOrCreateLinkedClientHandler(new ClientRepository(crmDb))
            .HandleAsync(new ResolveOrCreateLinkedClientCommand(tenant, actor, email), CancellationToken.None);

        await using var bookingDb = new BookingDbContext(world.OptionsFor<BookingDbContext>());
        var booking = await new CreateBookingHandler(new BookingRepository(bookingDb))
            .HandleAsync(new CreateBookingCommand(
                tenant, new ClientId(crmClientId.Value), new SlotId(Guid.NewGuid()),
                SlotCapacity: 12, TenantSuspended: false, BookerIsSlotInstructor: false,
                SlotStatusIsBookingOpen: true,
                SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1))
            { Author = BookingAuthor.Person }, CancellationToken.None);

        return (crmClientId.Value, booking.Id);
    }

    private static async Task StudentPaysAsync(ScenarioWorld world, TenantId tenant, Guid crmClientId)
    {
        await using var db = new PaymentsDbContext(world.OptionsFor<PaymentsDbContext>());
        var subjectRef = "booking-" + Guid.NewGuid();
        var clientId = PaymentClientId.ForCrmClient(crmClientId);
        var order = await new OrderProvisioner(new OrderRepository(db))
            .EnsureAsync(tenant, ConnectionOwner.Studio(tenant), clientId, subjectRef, PriceKopecks, "Хатха-йога", CancellationToken.None);

        var payment = Payment.Create(tenant, order.Id, clientId, subjectRef, PriceKopecks, "Хатха-йога");
        payment.MarkCompleted("{}", world.Clock.Now);

        var repository = new PaymentRepository(db);
        await repository.AddAsync(payment, CancellationToken.None);
        await repository.SaveChangesAsync(CancellationToken.None);
    }
}
