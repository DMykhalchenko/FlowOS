using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Practitioner.Application.Taxonomy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Payments;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #2988 (epic #2986) — the first half of the money path, as a SEQUENCE on a real database.
//
// `BookingPaymentFlowResolverTests` already proves the resolver's arithmetic against three booleans.
// This proves something the unit test cannot: that those three booleans are actually WIRED to what a
// host configured. The resolver can be perfectly correct while the price it is handed comes from
// nowhere — and that is not hypothetical. On staging (2026-07-18) a studio had LiqPay connected and a
// policy set, and 551 of its 552 classes were unpriced, so no payment step ever appeared and the honest
// reading was "the integration is broken" (#2981).
//
// So each gate is exercised by CHANGING THE WORLD a host lives in — pricing a class, setting a policy,
// connecting a provider — never by passing a different boolean.
[Trait("Category", "RequiresContainer")]
[Collection(ScenarioCollection.Name)]
public sealed class HostPricesClassStudentIsOfferedPaymentScenario
{
    // ONE world for the whole assembly (ScenarioCollection). Isolation comes from each fact using
    // its own TENANT, never from a separate container — the same way one production database serves
    // every studio (ADR-0002).
    private readonly ScenarioWorld _world;

    public HostPricesClassStudentIsOfferedPaymentScenario(ScenarioWorld world) => _world = world;

    private const long PriceKopecks = 30000; // 300 ₴

    [Fact]
    public async Task AllThreeGatesSatisfied_TheStudentIsOfferedTheChoice()
    {
        var world = _world;
        var tenant = TenantId.New();

        var slotId = await HostCreatesClassAsync(world, tenant, PriceKopecks);
        await HostSetsPolicyAsync(world, tenant, PaymentTimingPolicy.Optional);
        await HostConnectsLiqPayAsync(world, tenant);

        var flow = await ResolveFlowAsStudentWouldSeeAsync(world, tenant, slotId);

        Assert.Equal(BookingPayFlow.Choice, flow);
    }

    [Fact]
    public async Task PolicyRequired_TheStudentMustPayOnline()
    {
        var world = _world;
        var tenant = TenantId.New();

        var slotId = await HostCreatesClassAsync(world, tenant, PriceKopecks);
        await HostSetsPolicyAsync(world, tenant, PaymentTimingPolicy.Required);
        await HostConnectsLiqPayAsync(world, tenant);

        Assert.Equal(BookingPayFlow.OnlineRequired, await ResolveFlowAsStudentWouldSeeAsync(world, tenant, slotId));
    }

    // The three ways the step disappears. Each is a real studio's configuration, not an edge case —
    // the first one is what actually happened in #2981, to a studio that had done everything else right.

    [Fact]
    public async Task ClassHasNoPrice_TheStepDisappears_EvenThoughTheHostConfiguredEverythingElse()
    {
        var world = _world;
        var tenant = TenantId.New();

        var slotId = await HostCreatesClassAsync(world, tenant, priceKopecks: null);
        await HostSetsPolicyAsync(world, tenant, PaymentTimingPolicy.Optional);
        await HostConnectsLiqPayAsync(world, tenant);

        Assert.Equal(BookingPayFlow.StudioOnly, await ResolveFlowAsStudentWouldSeeAsync(world, tenant, slotId));
    }

    [Fact]
    public async Task PolicyOff_TheStepDisappears_EvenOnAPricedClassWithAConnectedProvider()
    {
        var world = _world;
        var tenant = TenantId.New();

        var slotId = await HostCreatesClassAsync(world, tenant, PriceKopecks);
        await HostSetsPolicyAsync(world, tenant, PaymentTimingPolicy.Off);
        await HostConnectsLiqPayAsync(world, tenant);

        Assert.Equal(BookingPayFlow.StudioOnly, await ResolveFlowAsStudentWouldSeeAsync(world, tenant, slotId));
    }

    [Fact]
    public async Task NoProviderConnected_TheStepDisappears_BecauseNothingCouldCharge()
    {
        var world = _world;
        var tenant = TenantId.New();

        var slotId = await HostCreatesClassAsync(world, tenant, PriceKopecks);
        await HostSetsPolicyAsync(world, tenant, PaymentTimingPolicy.Optional);
        // No provider connected — the studio can price a class and want prepay, and still have nothing
        // to charge with. Collapsing to pay-at-studio is correct; doing it silently is #2981.

        Assert.Equal(BookingPayFlow.StudioOnly, await ResolveFlowAsStudentWouldSeeAsync(world, tenant, slotId));
    }

    // A class carrying an explicit ZERO is free, not "unpriced" — a distinct decision by the host, and
    // one the resolver must treat the same way: nothing to charge, so nothing to offer.
    [Fact]
    public async Task ClassPricedAtZero_IsFree_AndOffersNoPayment()
    {
        var world = _world;
        var tenant = TenantId.New();

        var slotId = await HostCreatesClassAsync(world, tenant, priceKopecks: 0);
        await HostSetsPolicyAsync(world, tenant, PaymentTimingPolicy.Required);
        await HostConnectsLiqPayAsync(world, tenant);

        Assert.Equal(BookingPayFlow.StudioOnly, await ResolveFlowAsStudentWouldSeeAsync(world, tenant, slotId));
    }

    // ── the world's acts, each through the real handler the host's screen uses ───────────────────────

    private static async Task<Guid> HostCreatesClassAsync(ScenarioWorld world, TenantId tenant, long? priceKopecks)
    {
        await using var db = new SchedulingDbContext(world.OptionsFor<SchedulingDbContext>());
        var halls = new HallRepository(db);

        // A studio must own a space before it can hold a class — CreateScheduleSlotHandler refuses with
        // `schedule.studio_has_no_space` otherwise. That is not fixture bureaucracy: a studio IS a space
        // until its owner says otherwise (#2534), so a world without one is a studio that cannot exist.
        await halls.AddAsync(Hall.Create(tenant, "Зала", capacity: 12), CancellationToken.None);
        await halls.SaveChangesAsync(CancellationToken.None);

        var handler = new CreateScheduleSlotHandler(
            new ScheduleSlotRepository(db), halls, JsonDisciplineTaxonomyReader.FromJson(TaxonomyJson),
            new LeasedHostGrantRepository(db));

        var slot = await handler.HandleAsync(new CreateScheduleSlotCommand(
            tenant, "Хатха-йога",
            world.Clock.Tomorrow(10), world.Clock.Tomorrow(11),
            Capacity: 12, Discipline: "Йога", PriceKopecks: priceKopecks), CancellationToken.None);

        return slot.Id;
    }

    // The real taxonomy reader over a minimal taxonomy: the handler rejects any discipline outside it
    // (#2093), so a scenario that stubbed the reader would skip a rule a host really meets.
    private const string TaxonomyJson = """
        { "version": "test", "disciplines": [ { "name": "Йога", "element": "Water" } ] }
        """;

    private static async Task HostSetsPolicyAsync(ScenarioWorld world, TenantId tenant, PaymentTimingPolicy policy)
    {
        await using var db = new PaymentsDbContext(world.OptionsFor<PaymentsDbContext>());
        var handler = new SetPaymentTimingPolicyHandler(new TenantPaymentPolicyRepository(db));
        await handler.HandleAsync(new SetPaymentTimingPolicyCommand(tenant, policy), CancellationToken.None);
    }

    private static async Task HostConnectsLiqPayAsync(ScenarioWorld world, TenantId tenant)
    {
        await using var db = new PaymentsDbContext(world.OptionsFor<PaymentsDbContext>());
        var handler = new ConnectPaymentProviderHandler(
            new PaymentProviderConnectionRepository(db), new ScenarioEncryption());

        await handler.HandleAsync(new ConnectPaymentProviderCommand(
            ConnectionOwner.Studio(tenant), PaymentProvider.LiqPay, "test_private_key",
            PayoutDestination: null, ConnectedByUserId: Guid.NewGuid()), CancellationToken.None);
    }

    // Reads the three gates back out of the database exactly as the booking page does, then resolves.
    // The point of the scenario is this round trip: what the host WROTE is what the student's page READS.
    private static async Task<BookingPayFlow> ResolveFlowAsStudentWouldSeeAsync(
        ScenarioWorld world, TenantId tenant, Guid slotId)
    {
        await using var scheduling = new SchedulingDbContext(world.OptionsFor<SchedulingDbContext>());
        // Queried by the strongly-typed id: ScheduleSlotId is a value object with a conversion, so
        // `s.Id.Value == guid` cannot be translated to SQL — EF compares the converted column instead.
        var typedId = new ScheduleSlotId(slotId);
        var slot = await scheduling.ScheduleSlots.AsNoTracking().SingleAsync(s => s.Id == typedId);
        var priced = slot.PriceKopecks is > 0;

        await using var payments = new PaymentsDbContext(world.OptionsFor<PaymentsDbContext>());
        var policy = await new GetPaymentTimingPolicyQueryHandler(new TenantPaymentPolicyRepository(payments))
            .HandleAsync(new GetPaymentTimingPolicyQuery(tenant), CancellationToken.None);

        var connections = await new GetPaymentProviderConnectionsQueryHandler(new PaymentProviderConnectionRepository(payments))
            .HandleAsync(new GetPaymentProviderConnectionsQuery(ConnectionOwner.Studio(tenant)), CancellationToken.None);
        // Compared as the booking page compares them — the DTO carries both as strings (#2950).
        var connected = connections.Any(c =>
            c.Provider == PaymentProvider.LiqPay.ToString() && c.Status == "Connected");

        return BookingPaymentFlowResolver.Resolve(policy, priced, connected);
    }
}

// The scenario is about payment FLOW, not about key management: a reversible stand-in keeps the real
// ConnectPaymentProviderHandler in the path (it encrypts, stores, and reads back) without dragging a
// key vault into a test whose subject is whether a student sees a payment step.
file sealed class ScenarioEncryption : ICredentialEncryptionService
{
    public string Encrypt(string plaintext, ConnectionOwner owner) => $"enc:{plaintext}";
    public string Decrypt(string ciphertext, ConnectionOwner owner) => ciphertext.Replace("enc:", string.Empty);
}
