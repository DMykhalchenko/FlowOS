// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #11449 against a real database: the lists the feed sorts by ONE key — a class's start, a client's first day, a membership's expiry, a lease's proposal, an order's or a payment's creation — have the
// id after it. FeedPage sorts stably, so rows equal on a key keep the order their SOURCE returned; the source answering in the order of the heap (what an ORDER BY with ties does) made two
// classes at one start, two clients of one import, two memberships of one expiry day swap places between two reads.
// Each case makes four rows tie on the key, saves them one by one with the highest id first by PostgreSQL's order of a uuid (its text — a single SaveChanges sorts its inserts by key, and .NET's
// Guid order is not the database's), and expects the rows in the database's own order of ids.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class FeedSourceOrderTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public FeedSourceOrderTests(OutboxFixture db) => _db = db;

    private SchedulingDbContext Scheduling() => new(new DbContextOptionsBuilder<SchedulingDbContext>().UseNpgsql(_db.ConnectionString).Options);

    private CrmDbContext Crm() => new(new DbContextOptionsBuilder<CrmDbContext>().UseNpgsql(_db.ConnectionString).Options);

    private MembershipsDbContext Memberships() => new(new DbContextOptionsBuilder<MembershipsDbContext>().UseNpgsql(_db.ConnectionString).Options);

    private LeasingDbContext Leasing() => new(new DbContextOptionsBuilder<LeasingDbContext>().UseNpgsql(_db.ConnectionString).Options);

    private RelationshipsDbContext Relationships() => new(new DbContextOptionsBuilder<RelationshipsDbContext>().UseNpgsql(_db.ConnectionString).Options);

    private PaymentsDbContext Payments() => new(new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_db.ConnectionString).Options);

    // A different start for every run, so rows left in the shared database by an earlier test never fall into the window of this one.
    private static int Distinct(int range) => 1 + (int)((uint)Guid.NewGuid().GetHashCode() % (uint)range);

    private static async Task SaveEachAsync<T>(IEnumerable<T> rows, Func<T, Guid> id, Func<T, Task> save)
    {
        foreach (var row in rows.OrderByDescending(r => id(r).ToString(), StringComparer.Ordinal))
            await save(row);
    }

    [Fact]
    public async Task ClassesOfOneStart_ReadTheIdAfterTheStart_InEveryWindowRead()
    {
        var tenant = TenantId.New();
        var start = new DateTimeOffset(2099, 3, 2, 18, 0, 0, TimeSpan.Zero).AddMinutes(Distinct(500_000));
        var slots = Enumerable.Range(0, 4).Select(i =>
        {
            var slot = ScheduleSlot.Create(tenant, $"Клас {i}", new TimeRange(start, start.AddHours(1)), 8, "yoga", null);
            slot.OpenBooking(nowUtc: start.AddDays(-30));
            return slot;
        }).ToList();
        await SaveEachAsync(slots, s => s.Id.Value, async s =>
        {
            await using var write = Scheduling();
            write.ScheduleSlots.Add(s);
            await write.SaveChangesAsync();
        });

        await using var db = Scheduling();
        var repository = new ScheduleSlotRepository(db);
        var byTheDatabase = await db.ScheduleSlots.Where(s => s.TenantId == tenant).OrderBy(s => s.Id).Select(s => s.Id).ToListAsync();
        var window = (From: start.AddMinutes(-1), To: start.AddMinutes(1));

        Assert.Equal(byTheDatabase, (await repository.GetInWindowAsync(tenant, window.From, window.To, CancellationToken.None)).Select(s => s.Id));
        Assert.Equal(byTheDatabase, (await repository.GetBookingOpenByDateRangeAsync(tenant, window.From, window.To, CancellationToken.None)).Select(s => s.Id));
        Assert.Equal(byTheDatabase, (await repository.GetActiveByTenantAndDateRangeAsync(tenant, window.From, window.To, CancellationToken.None)).Select(s => s.Id));
        Assert.Equal(byTheDatabase, (await repository.GetAllBookingOpenByDateRangeAsync(start, start.AddMinutes(1), CancellationToken.None)).Select(s => s.Id));
    }

    [Fact]
    public async Task ClientsOfOneImport_ReadTheIdAfterTheirFirstDay()
    {
        var tenant = TenantId.New();
        var firstDay = new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);
        var clients = Enumerable.Range(0, 4).Select(i => Client.Create(tenant, $"Клієнт{i}", "Імпорт", $"c{i}-{Guid.NewGuid():N}@example.com", gdprConsentGiven: true)).ToList();
        await SaveEachAsync(clients, c => c.Id.Value, async c =>
        {
            await using var write = Crm();
            write.Clients.Add(c);
            await write.SaveChangesAsync();
        });
        await using (var stamp = Crm())
            await stamp.Clients.Where(c => c.TenantId == tenant).ExecuteUpdateAsync(s => s.SetProperty(c => c.RelationshipStartedAt, firstDay));

        await using var crm = Crm();
        var byTheDatabase = await crm.Clients.Where(c => c.TenantId == tenant).OrderBy(c => c.Id).Select(c => c.Id).ToListAsync();
        var found = await new ClientRepository(crm).GetJoinedInWindowAsync(tenant, firstDay.AddHours(-1), firstDay.AddHours(1), CancellationToken.None);

        Assert.Equal(byTheDatabase, found.Select(c => c.Id));
    }

    [Fact]
    public async Task MembershipsOfOneExpiryDay_ReadTheIdAfterTheExpiry()
    {
        var tenant = TenantId.New();
        var until = new DateTimeOffset(2099, 6, 1, 0, 0, 0, TimeSpan.Zero).AddDays(Distinct(3_000));
        var memberships = Enumerable.Range(0, 4).Select(_ => Membership.Create(tenant, new MembershipClientId(Guid.NewGuid()), "m", 8, until.AddDays(-30), until)).ToList();
        await SaveEachAsync(memberships, m => m.Id.Value, async m =>
        {
            await using var write = Memberships();
            write.Memberships.Add(m);
            await write.SaveChangesAsync();
        });

        await using var db = Memberships();
        var byTheDatabase = await db.Memberships.Where(m => m.TenantId == tenant).OrderBy(m => m.Id).Select(m => m.Id).ToListAsync();
        var found = await new MembershipRepository(db).GetExpiringInWindowAsync(tenant, until.AddHours(-1), until.AddHours(1), CancellationToken.None);

        Assert.Equal(byTheDatabase, found.Select(m => m.Id));
    }

    [Fact]
    public async Task TheMembershipsWindow_AlsoListsAnActiveMembershipThatEndsAfterIt_AndNotAnEndedOneBeforeIt()
    {
        var tenant = TenantId.New();
        var now = new DateTimeOffset(2099, 6, 1, 0, 0, 0, TimeSpan.Zero).AddDays(Distinct(3_000));
        var inside = Membership.Create(tenant, new MembershipClientId(Guid.NewGuid()), "inside", 8, now.AddDays(-30), now.AddDays(10));
        var farAhead = Membership.Create(tenant, new MembershipClientId(Guid.NewGuid()), "unlimited", 0, now.AddDays(-30), now.AddYears(30), isUnlimited: true);
        var before = Membership.Create(tenant, new MembershipClientId(Guid.NewGuid()), "ended", 8, now.AddDays(-400), now.AddDays(-200));
        await SaveEachAsync([inside, farAhead, before], m => m.Id.Value, async m =>
        {
            await using var write = Memberships();
            write.Memberships.Add(m);
            await write.SaveChangesAsync();
        });

        await using var db = Memberships();
        var found = await new MembershipRepository(db).GetExpiringInWindowAsync(tenant, now.AddDays(-90), now.AddDays(90), CancellationToken.None);

        Assert.Equal([inside.Id, farAhead.Id], found.Select(m => m.Id));
    }

    [Fact]
    public async Task LeasesProposedAtOneInstant_ReadTheIdAfterTheProposal_ForTheStudioAndForTheGrantee()
    {
        var studio = TenantId.New();
        var teacher = PlatformActorId.New();
        var proposedAt = new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);
        var from = proposedAt.AddDays(7);
        var leases = Enumerable.Range(0, 4).Select(_ => HostLease.Propose(studio, teacher, Guid.NewGuid(), from, from.AddDays(30), 50_000, proposedAt)).ToList();
        await SaveEachAsync(leases, l => l.Id.Value, async l =>
        {
            await using var write = Leasing();
            write.HostLeases.Add(l);
            await write.SaveChangesAsync();
        });

        await using var db = Leasing();
        var repository = new HostLeaseRepository(db);
        var byTheDatabase = await db.HostLeases.Where(l => l.TenantId == studio).OrderBy(l => l.Id).Select(l => l.Id).ToListAsync();

        Assert.Equal(byTheDatabase, (await repository.ListForStudioAsync(studio, CancellationToken.None)).Select(l => l.Id));
        Assert.Equal(byTheDatabase, (await repository.ListForGranteeAsync(teacher, CancellationToken.None)).Select(l => l.Id));
    }

    [Fact]
    public async Task OrdersAndPaymentsOfOneInstant_ReadTheIdAfterTheirCreation()
    {
        var tenant = TenantId.New();
        var at = new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);
        var client = PaymentClientId.ForPlatformActor(PlatformActorId.New());
        var orders = Enumerable.Range(0, 4).Select(i => Order.Create(tenant, ConnectionOwner.Studio(tenant), client, "test", 1000, $"subject-{i}", at)).ToList();
        await SaveEachAsync(orders, o => o.Id.Value, async o =>
        {
            await using var write = Payments();
            write.Orders.Add(o);
            await write.SaveChangesAsync();
        });
        var payments = orders.Select(o => Payment.Create(tenant, o.Id, client, $"ref-{Guid.NewGuid():N}", 1000, "class")).ToList();
        await SaveEachAsync(payments, p => p.Id.Value, async p =>
        {
            await using var write = Payments();
            write.Payments.Add(p);
            await write.SaveChangesAsync();
        });
        await using (var stamp = Payments())
            await stamp.Payments.Where(p => p.TenantId == tenant).ExecuteUpdateAsync(s => s.SetProperty(p => p.CreatedAt, at));

        await using var db = Payments();
        var orderIds = await db.Orders.Where(o => o.TenantId == tenant).OrderBy(o => o.Id).Select(o => o.Id).ToListAsync();
        var paymentIds = await db.Payments.Where(p => p.TenantId == tenant).OrderBy(p => p.Id).Select(p => p.Id).ToListAsync();
        var orderRepository = new OrderRepository(db);
        var paymentRepository = new PaymentRepository(db);

        Assert.Equal(orderIds, (await orderRepository.GetByTenantInWindowAsync(tenant, at.AddHours(-1), at.AddHours(1), CancellationToken.None)).Select(o => o.Id));
        Assert.Equal(orderIds, (await orderRepository.GetByTenantAsync(tenant, CancellationToken.None)).Select(o => o.Id));
        Assert.Equal(paymentIds, (await paymentRepository.GetByTenantInWindowAsync(tenant, at.AddHours(-1), at.AddHours(1), CancellationToken.None)).Select(p => p.Id));
    }
    [Fact]
    public async Task InstructorsOfOneName_ReadTheIdAfterTheName()
    {
        var tenant = TenantId.New();
        var instructors = Enumerable.Range(0, 4).Select(_ => StudioInstructor.Create(tenant, "Олена")).ToList();
        await SaveEachAsync(instructors, i => i.Id.Value, async i =>
        {
            await using var write = Scheduling();
            write.StudioInstructors.Add(i);
            await write.SaveChangesAsync();
        });

        await using var db = Scheduling();
        var byTheDatabase = await db.StudioInstructors.Where(i => i.TenantId == tenant).OrderBy(i => i.Id).Select(i => i.Id).ToListAsync();
        var found = await new StudioInstructorRepository(db).GetByTenantAsync(tenant, CancellationToken.None);

        Assert.Equal(byTheDatabase, found.Select(i => i.Id));
    }

    [Fact]
    public async Task ThePeopleAFollowerFollows_ComeBackInTheOrderOfTheirId_WhateverOrderTheyWereFollowedIn()
    {
        var follower = PlatformActorId.New();
        var followed = Enumerable.Range(0, 4).Select(_ => PlatformActorId.New()).OrderByDescending(a => a.Value.ToString(), StringComparer.Ordinal).ToList();
        foreach (var actor in followed)
        {
            await using var write = Relationships();
            write.FollowEdges.Add(FollowEdge.Open(follower, actor));
            await write.SaveChangesAsync();
        }

        await using var db = Relationships();
        var byTheDatabase = await db.FollowEdges.Where(e => e.FollowerId == follower).OrderBy(e => e.FollowedId).Select(e => e.FollowedId).ToListAsync();
        var found = await new EfEdgeRepository(db).GetFollowedActorsAsync(follower, CancellationToken.None);

        Assert.Equal(byTheDatabase, found.Select(a => a.Value));
    }
    // One open request per student, practitioner and window (a unique index): the practitioner's list ties on its window with four students, the student's on its request time with four practitioners.
    [Fact]
    public async Task InterestRequestsOfOneWindow_ReadTheIdAfterTheWindow_ForThePractitioner()
    {
        var practitioner = PlatformActorId.New();
        var now = new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);
        var window = new RequestedWindow(now.AddDays(5));
        var requests = Enumerable.Range(0, 4)
            .Select(_ => SessionInterestRequest.Request(PlatformActorId.New(), practitioner, window, new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), SessionFormat.Individual, null, null, now))
            .ToList();
        await SaveEachAsync(requests, r => r.Id.Value, async r =>
        {
            await using var write = Relationships();
            write.SessionInterestRequests.Add(r);
            await write.SaveChangesAsync();
        });

        await using var db = Relationships();
        var byTheDatabase = await db.SessionInterestRequests.Where(r => r.PractitionerId == practitioner).OrderBy(r => r.Id).Select(r => r.Id).ToListAsync();
        var found = await new EfSessionInterestRequestRepository(db).GetOpenForPractitionerAsync(practitioner, CancellationToken.None);

        Assert.Equal(byTheDatabase, found.Select(r => r.Id));
    }

    [Fact]
    public async Task InterestRequestsOfOneInstant_ReadTheIdAfterTheRequestTime_ForTheStudent()
    {
        var student = PlatformActorId.New();
        var now = new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);
        var window = new RequestedWindow(now.AddDays(5));
        var requests = Enumerable.Range(0, 4)
            .Select(_ => SessionInterestRequest.Request(student, PlatformActorId.New(), window, new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), SessionFormat.Individual, null, null, now))
            .ToList();
        await SaveEachAsync(requests, r => r.Id.Value, async r =>
        {
            await using var write = Relationships();
            write.SessionInterestRequests.Add(r);
            await write.SaveChangesAsync();
        });

        await using var db = Relationships();
        var byTheDatabase = await db.SessionInterestRequests.Where(r => r.StudentId == student).OrderBy(r => r.Id).Select(r => r.Id).ToListAsync();
        var found = await new EfSessionInterestRequestRepository(db).GetForStudentAsync(student, CancellationToken.None);

        Assert.Equal(byTheDatabase, found.Select(r => r.Id));
    }

    [Fact]
    public async Task GrantsOfOneStart_ReadTheirLeaseIdAfterTheStart_ForTheGranteeAndForTheHall()
    {
        var studio = TenantId.New();
        var grantee = PlatformActorId.New();
        var hall = new FlowOS.Modules.Scheduling.Domain.ValueObjects.HallId(Guid.NewGuid());
        var from = new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);
        var grants = Enumerable.Range(0, 4)
            .Select(_ => FlowOS.Modules.Scheduling.Domain.Entities.LeasedHostGrant.Project(Guid.NewGuid(), studio, grantee, hall, 50_000, from, from.AddDays(30), from))
            .ToList();
        await SaveEachAsync(grants, g => g.HostLeaseId, async g =>
        {
            await using var write = Scheduling();
            write.LeasedHostGrants.Add(g);
            await write.SaveChangesAsync();
        });

        await using var db = Scheduling();
        var byTheDatabase = await db.LeasedHostGrants.Where(g => g.TenantId == studio).OrderBy(g => g.HostLeaseId).Select(g => g.HostLeaseId).ToListAsync();
        var repository = new LeasedHostGrantRepository(db);

        Assert.Equal(byTheDatabase, (await repository.ListForActorAsync(studio, grantee, from.AddDays(1), CancellationToken.None)).Select(g => g.HostLeaseId));
        Assert.Equal(byTheDatabase, (await repository.ListForHallAsync(studio, hall, from, from.AddDays(2), CancellationToken.None)).Select(g => g.HostLeaseId));
    }
}
