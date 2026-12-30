// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Web.CRM;
using FlowOS.Web.Overview;
using FlowOS.Web.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>
/// #4690 — the overview of a space over the REAL repositories and a real database: two spaces share every table, a platform account and a rent
/// relation, and each reads only its own numbers. The component tests read fakes, so a tenant filter missing from a query is invisible to them.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class SpaceOverviewTenantIsolationTests(OutboxFixture database) : IClassFixture<OutboxFixture>
{
    // Wednesday 14 October 2026, 12:00 in Kyiv.
    private static readonly DateTimeOffset Now = new(2026, 10, 14, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ThisMonth = new(2026, 10, 5, 16, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset LastMonth = new(2026, 9, 8, 16, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task EachSpace_ReadsOnlyItsOwnNumbers()
    {
        var mine = TenantId.New();
        var theirs = TenantId.New();
        var shared = PlatformActorId.New();

        await CloseClassAsync(mine, "Хатха", ThisMonth, capacity: 10, shared, PlatformActorId.New());
        await CloseClassAsync(mine, "Хатха", LastMonth, capacity: 10, PlatformActorId.New());
        await CloseClassAsync(theirs, "Пілатес", ThisMonth, capacity: 4, shared, PlatformActorId.New(), PlatformActorId.New());
        await CloseClassAsync(theirs, "Пілатес", ThisMonth.AddDays(2), capacity: 4, shared);
        await CloseClassAsync(theirs, "Пілатес", LastMonth, capacity: 4, shared, PlatformActorId.New());

        await JoinAsync(mine, shared, ThisMonth);
        await JoinAsync(theirs, shared, ThisMonth);
        await JoinAsync(theirs, PlatformActorId.New(), ThisMonth);
        await JoinAsync(theirs, PlatformActorId.New(), LastMonth);

        await ReceiveAsync(mine, 50_000, ThisMonth);
        await ReceiveAsync(theirs, 70_000, ThisMonth);
        await ReceiveAsync(theirs, 90_000, LastMonth);

        // The spaces rent from each other: a charge belongs to the landlord, never to the space that pays it.
        await SettleRentAsync(landlord: mine, payer: theirs, 11_000, ThisMonth);
        await SettleRentAsync(landlord: theirs, payer: mine, 13_000, ThisMonth);
        await SettleRentAsync(landlord: theirs, payer: mine, 17_000, LastMonth);

        await using var services = Services();
        var client = Overview(services);

        var own = await client.GetAsync(mine, OverviewPeriod.Month, CancellationToken.None);
        Assert.Equal(new OverviewCount(2, 1), own.Attendance);
        Assert.Equal(new OverviewRatio(0.2, 0.1), own.Fill);
        Assert.Equal(new OverviewIncome(50_000, 11_000, 0), own.Income);
        Assert.Equal(new OverviewNewStudents(New: 1, Returned: 0, PreviousNew: 0), own.NewStudents);
        Assert.Equal("Хатха", Assert.Single(own.Classes!).Title);

        var other = await client.GetAsync(theirs, OverviewPeriod.Month, CancellationToken.None);
        Assert.Equal(new OverviewCount(4, 2), other.Attendance);
        Assert.Equal(new OverviewRatio(0.5, 0.5), other.Fill);
        Assert.Equal(new OverviewIncome(70_000, 13_000, 107_000), other.Income);
        Assert.Equal(new OverviewNewStudents(New: 2, Returned: 1, PreviousNew: 1), other.NewStudents);
        Assert.All(other.Classes!, row => Assert.Equal("Пілатес", row.Title));

        var empty = await client.GetAsync(TenantId.New(), OverviewPeriod.Month, CancellationToken.None);
        Assert.False(empty.HasClosedClass);
        Assert.Equal(new OverviewCount(0, 0), empty.Attendance);
        Assert.Equal(new OverviewIncome(0, 0, 0), empty.Income);
        Assert.Equal(new OverviewNewStudents(0, 0, 0), empty.NewStudents);
    }

    private async Task CloseClassAsync(TenantId tenant, string title, DateTimeOffset start, int capacity, params PlatformActorId[] came)
    {
        var slot = ScheduleSlot.CreateHistoricalFixture(tenant, title, new TimeRange(start, start.AddHours(1)), capacity, "Hatha", null);
        await using (var scheduling = new SchedulingDbContext(Options<SchedulingDbContext>()))
        {
            scheduling.ScheduleSlots.Add(slot);
            await scheduling.SaveChangesAsync();
        }

        var host = TrustSubjectRef.From(PlatformActorId.New());
        var occurrence = ActOccurrence.Open(tenant, new SlotId(slot.Id.Value), host, start.AddHours(1), discipline: "yoga");
        foreach (var actor in came)
            occurrence.RecordStudentPresent(TrustSubjectRef.From(actor), host, CommitKind.Booked);
        occurrence.SealOnTimeout(new AlwaysAssembled());
        await using var attendance = new AttendanceDbContext(Options<AttendanceDbContext>());
        attendance.ActOccurrences.Add(occurrence);
        await attendance.SaveChangesAsync();
    }

    private async Task JoinAsync(TenantId tenant, PlatformActorId actor, DateTimeOffset joined)
    {
        var client = Client.CreateLinked(tenant, actor, email: null, displayName: "Ann B");
        await using var crm = new CrmDbContext(Options<CrmDbContext>());
        crm.Clients.Add(client);
        await crm.SaveChangesAsync();
        // The factory stamps the current time; the period under test is a fixed one.
        await crm.Clients.Where(c => c.Id == client.Id).ExecuteUpdateAsync(set => set.SetProperty(c => c.RelationshipStartedAt, joined));
    }

    private async Task ReceiveAsync(TenantId tenant, long kopecks, DateTimeOffset at)
    {
        var payer = PaymentClientId.ForPlatformActor(PlatformActorId.New());
        var order = Order.Create(tenant, ConnectionOwner.Studio(tenant), payer, $"booking:{Guid.NewGuid()}", kopecks, "Class", at);
        var payment = Payment.Create(tenant, order.Id, payer, $"cash-{Guid.NewGuid():N}", kopecks, "Class", SettlementKind.Cash);
        payment.Accept("cash", at);
        await using var payments = new PaymentsDbContext(Options<PaymentsDbContext>());
        payments.Orders.Add(order);
        payments.Payments.Add(payment);
        await payments.SaveChangesAsync();
    }

    private async Task SettleRentAsync(TenantId landlord, TenantId payer, long kopecks, DateTimeOffset at)
    {
        var charge = RentCharge.Record(landlord, RentPayer.Studio(payer), HostLeaseId.New(), $"slot-{Guid.NewGuid()}", kopecks, at);
        charge.Settle(at);
        await using var leasing = new LeasingDbContext(Options<LeasingDbContext>());
        leasing.RentCharges.Add(charge);
        await leasing.SaveChangesAsync();
    }

    private DbContextOptions<TContext> Options<TContext>() where TContext : DbContext =>
        new DbContextOptionsBuilder<TContext>().UseNpgsql(database.ConnectionString).Options;

    private ServiceProvider Services()
    {
        var services = new ServiceCollection();
        services.AddDbContext<SchedulingDbContext>(o => o.UseNpgsql(database.ConnectionString));
        services.AddDbContext<AttendanceDbContext>(o => o.UseNpgsql(database.ConnectionString));
        services.AddDbContext<CrmDbContext>(o => o.UseNpgsql(database.ConnectionString));
        services.AddDbContext<PaymentsDbContext>(o => o.UseNpgsql(database.ConnectionString));
        services.AddDbContext<LeasingDbContext>(o => o.UseNpgsql(database.ConnectionString));
        services.AddScoped<IScheduleSlotRepository, ScheduleSlotRepository>();
        services.AddScoped<IStudioInstructorRepository, StudioInstructorRepository>();
        services.AddScoped<IActOccurrenceRepository, ActOccurrenceRepository>();
        services.AddScoped<IClientRepository, ClientRepository>();
        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<IRentChargeRepository, RentChargeRepository>();
        services.AddScoped<GetTenantSlotsInWindowQueryHandler>();
        services.AddScoped<GetSlotsByIdsQueryHandler>();
        services.AddScoped<CountPresentStudentsBySlotsQueryHandler>();
        services.AddScoped<GetStudentVisitsInTenantQueryHandler>();
        services.AddScoped<GetTenantClientsInWindowQueryHandler>();
        services.AddScoped<GetTenantReceivedInWindowQueryHandler>();
        services.AddScoped<SumRentSettledForLandlordHandler>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    private static SpaceOverviewClient Overview(IServiceProvider services)
    {
        var scopes = services.GetRequiredService<IServiceScopeFactory>();
        return new SpaceOverviewClient(
            scopes, new CrmAdminClient(scopes), new ClientVisitsClient(scopes),
            new StudioTime(new ConfigurationBuilder().Build()), new FixedClock(), NullLogger<SpaceOverviewClient>.Instance);
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
}
