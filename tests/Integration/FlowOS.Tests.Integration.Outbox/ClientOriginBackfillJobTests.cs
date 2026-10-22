// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using FlowOS.Web.CRM;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;

namespace FlowOS.Tests.Integration.Outbox;

// #8286 step 2b — the origin of the clients that predate `crm.clients.origin`, by facts, once. Real Postgres: the claim is about what is READ across three schemas and WRITTEN back into one.
// The job is cross-tenant by construction (every client of every studio), so these tests run in a tenant of their own and look only at the clients they made; the mark is deleted before each run
// because the table is shared by the fixture's other tests.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class ClientOriginBackfillJobTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public ClientOriginBackfillJobTests(OutboxFixture db) => _db = db;

    private CrmDbContext Crm() => new(new DbContextOptionsBuilder<CrmDbContext>().UseNpgsql(_db.ConnectionString).Options);

    private BookingDbContext BookingDb() => new(new DbContextOptionsBuilder<BookingDbContext>().UseNpgsql(_db.ConnectionString).Options);

    private MembershipsDbContext MembershipsDb() => new(new DbContextOptionsBuilder<MembershipsDbContext>().UseNpgsql(_db.ConnectionString).Options);

    private async Task ForgetTheMarkAsync()
    {
        await using var crm = Crm();
        await crm.BackfillRuns.Where(r => r.Name == ClientOriginBackfillJob.RunName).ExecuteDeleteAsync();
    }

    private async Task<ClientOriginBackfillResult?> RunAsync()
    {
        await using var crm = Crm();
        await using var booking = BookingDb();
        await using var memberships = MembershipsDb();
        return await ClientOriginBackfillJob.RunAsync(crm, booking, memberships, new ScopedTenantContextAccessor(), TimeProvider.System, NullLogger.Instance);
    }

    private async Task<Client> AddClientAsync(TenantId tenant, bool linked, ClientOrigin? origin = null)
    {
        var client = linked
            ? Client.CreateLinked(tenant, PlatformActorId.New(), $"{Guid.NewGuid():N}@example.test", origin: origin)
            : Client.Create(tenant, "Ніна", $"Д{Guid.NewGuid():N}", $"{Guid.NewGuid():N}@example.test", gdprConsentGiven: true, origin: origin);
        await using var crm = Crm();
        crm.Clients.Add(client);
        await crm.SaveChangesAsync();
        return client;
    }

    private async Task BookAsync(TenantId tenant, Client client)
    {
        var now = DateTimeOffset.UtcNow;
        var booking = Booking.Create(
            tenant, new BookingClientId(client.Id.Value), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: now.AddDays(1), nowUtc: now);
        await using var db = BookingDb();
        db.Bookings.Add(booking);
        await db.SaveChangesAsync();
    }

    private async Task BuyMembershipAsync(TenantId tenant, Client client)
    {
        var plan = MembershipPlan.Create(tenant, "Абонемент 8", 8, false, 60, 560000);
        var purchase = MembershipPurchase.Request(plan, new MembershipClientId(client.Id.Value), DateTimeOffset.UtcNow);
        await using var db = MembershipsDb();
        db.MembershipPlans.Add(plan);
        db.MembershipPurchases.Add(purchase);
        await db.SaveChangesAsync();
    }

    private async Task<ClientOrigin?> OriginOfAsync(Client client)
    {
        await using var crm = Crm();
        return await crm.Clients.Where(c => c.Id == client.Id).Select(c => c.Origin).SingleAsync();
    }

    [Fact]
    public async Task TheRuleByFacts_EachClientGetsWhatItsFactsSay_AndTheRestStaysEmpty()
    {
        await ForgetTheMarkAsync();
        var tenant = new TenantId(Guid.NewGuid());
        var booked = await AddClientAsync(tenant, linked: true);
        var bookedAndBought = await AddClientAsync(tenant, linked: true);
        var onlyBought = await AddClientAsync(tenant, linked: false);
        var nothing = await AddClientAsync(tenant, linked: true);
        var unlinkedBooked = await AddClientAsync(tenant, linked: false);
        var alreadyManual = await AddClientAsync(tenant, linked: true, origin: ClientOrigin.Manual);
        await BookAsync(tenant, booked);
        await BookAsync(tenant, bookedAndBought);
        await BuyMembershipAsync(tenant, bookedAndBought);
        await BuyMembershipAsync(tenant, onlyBought);
        await BookAsync(tenant, unlinkedBooked);
        await BookAsync(tenant, alreadyManual);

        var result = await RunAsync();

        Assert.NotNull(result);
        Assert.Equal(ClientOrigin.Booking, await OriginOfAsync(booked));
        Assert.Equal(ClientOrigin.Booking, await OriginOfAsync(bookedAndBought));   // a booking AND a purchase is «запис»
        Assert.Equal(ClientOrigin.Membership, await OriginOfAsync(onlyBought));
        Assert.Null(await OriginOfAsync(nothing));
        Assert.Null(await OriginOfAsync(unlinkedBooked));                            // a booking without an account says nothing the rule may use
        Assert.Equal(ClientOrigin.Manual, await OriginOfAsync(alreadyManual));       // a recorded origin is never touched
        Assert.True(result!.Booking >= 2 && result.Membership >= 1 && result.LeftEmpty >= 2, result.ToString());
        Assert.Equal(result.Scanned, result.Booking + result.Membership + result.LeftEmpty);
    }

    [Fact]
    public async Task ASecondRun_ChangesNothing_EvenForAClientThatNowHasTheFacts()
    {
        await ForgetTheMarkAsync();
        var tenant = new TenantId(Guid.NewGuid());
        var late = await AddClientAsync(tenant, linked: true);
        await RunAsync();
        Assert.Null(await OriginOfAsync(late));

        await BookAsync(tenant, late);   // a fact that arrives AFTER the run
        var second = await RunAsync();

        Assert.Null(second);                              // the mark stops it: nothing was read, nothing written
        Assert.Null(await OriginOfAsync(late));
    }

    [Fact]
    public async Task TheControl_WithoutTheMark_TheSameClientIsFilled()
    {
        await ForgetTheMarkAsync();
        var tenant = new TenantId(Guid.NewGuid());
        var late = await AddClientAsync(tenant, linked: true);
        await BookAsync(tenant, late);

        await RunAsync();

        Assert.Equal(ClientOrigin.Booking, await OriginOfAsync(late));   // the positive half of the test above: it is the mark, not a broken rule, that kept it empty
    }

    [Theory]
    [InlineData(true, true, true, ClientOrigin.Booking)]
    [InlineData(true, true, false, ClientOrigin.Booking)]
    [InlineData(false, false, true, ClientOrigin.Membership)]
    [InlineData(true, false, true, ClientOrigin.Membership)]
    public void TheRule_IsByFactsOnly(bool linked, bool booked, bool bought, ClientOrigin expected)
    {
        Assert.Equal(expected, ClientOriginBackfillJob.DeriveOrigin(linked, booked, bought));
    }

    [Theory]
    [InlineData(false, true, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, false, false)]
    public void TheRule_SaysNothingWhenTheFactsDoNot(bool linked, bool booked, bool bought)
    {
        Assert.Null(ClientOriginBackfillJob.DeriveOrigin(linked, booked, bought));
    }
}
