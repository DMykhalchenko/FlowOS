// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Leasing.Domain;

// #4626 / DEC-098, against a real database: the migration creates the table, the grant survives a
// round-trip, and — the one that matters — the grantee's list crosses tenants while the studio's does not.
[Trait("Category", "RequiresContainer")]
[Collection(LeasingPostgresCollection.Name)]
public sealed class HostLeasePersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly Guid Hall = Guid.NewGuid();
    private static readonly DateTimeOffset From = new(2026, 9, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset To = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly TenantId _studio = TenantId.New();
    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        var databaseName = $"leasing_host_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new LeasingDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private DbContextOptions<LeasingDbContext> Options() =>
        new DbContextOptionsBuilder<LeasingDbContext>().UseNpgsql(_connectionString).Options;

    private HostLease Proposed(TenantId? studio = null, Guid? hall = null) =>
        HostLease.Propose(studio ?? _studio, Teacher, hall ?? Hall, From, To, 50_000, DateTimeOffset.UtcNow);

    [Fact]
    public async Task AProposedLease_RoundTripsWholeAndStaysProposed()
    {
        await using (var ctx = new LeasingDbContext(Options()))
        {
            ctx.HostLeases.Add(Proposed());
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new LeasingDbContext(Options()))
        {
            var stored = await ctx.HostLeases.SingleAsync();

            Assert.Equal(_studio, stored.TenantId);
            Assert.Equal(Teacher, stored.GranteeActorId);
            Assert.Equal(Hall, stored.HallId);
            Assert.Equal(From, stored.EffectiveFromUtc);
            Assert.Equal(To, stored.EffectiveToUtc);
            Assert.Equal(50_000, stored.RateKopecks);
            Assert.Equal(HostLeaseStatus.Proposed, stored.Status);
            Assert.False(stored.AuthorisesAt(From.AddDays(1), Hall));
        }
    }

    // A whole-venue grant is a null hall, not a zero Guid — those read identically in a column and mean
    // opposite things, so the round trip is worth pinning.
    [Fact]
    public async Task AWholeVenueGrant_StoresANullHall()
    {
        await using (var ctx = new LeasingDbContext(Options()))
        {
            ctx.HostLeases.Add(HostLease.Propose(_studio, Teacher, null, From, To, 0, DateTimeOffset.UtcNow));
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new LeasingDbContext(Options()))
        {
            var stored = await ctx.HostLeases.SingleAsync();
            Assert.Null(stored.HallId);
            Assert.Equal(0, stored.RateKopecks);
        }
    }

    [Fact]
    public async Task OnlyTheGrantee_CanAcceptTheGrant()
    {
        HostLeaseId id;
        await using (var ctx = new LeasingDbContext(Options()))
        {
            var lease = Proposed();
            ctx.HostLeases.Add(lease);
            await ctx.SaveChangesAsync();
            id = lease.Id;
        }

        await using (var ctx = new LeasingDbContext(Options()))
        {
            var handler = new AcceptHostLeaseHandler(new HostLeaseRepository(ctx), TimeProvider.System);

            var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                handler.HandleAsync(new AcceptHostLeaseCommand(_studio, id, PlatformActorId.New()), CancellationToken.None));

            Assert.Equal("host_lease.not_the_grantee", error.Message);
        }

        await using (var ctx = new LeasingDbContext(Options()))
        {
            var handler = new AcceptHostLeaseHandler(new HostLeaseRepository(ctx), TimeProvider.System);
            await handler.HandleAsync(new AcceptHostLeaseCommand(_studio, id, Teacher), CancellationToken.None);
        }

        await using (var ctx = new LeasingDbContext(Options()))
        {
            var stored = await ctx.HostLeases.SingleAsync();
            Assert.Equal(HostLeaseStatus.Active, stored.Status);
            Assert.NotNull(stored.AcceptedAt);
            Assert.True(stored.AuthorisesAt(From.AddDays(1), Hall));
        }
    }

    // The studio's own list is tenant-scoped; the grantee's is not, and cannot be — a teacher leasing from
    // several venues is the normal case under hoteling, and a tenant filter would hide most of their own
    // obligations from them.
    [Fact]
    public async Task TheGranteeSeesEveryVenue_WhileEachStudioSeesOnlyItsOwn()
    {
        var otherStudio = TenantId.New();

        await using (var ctx = new LeasingDbContext(Options()))
        {
            ctx.HostLeases.Add(Proposed());
            ctx.HostLeases.Add(Proposed(otherStudio, Guid.NewGuid()));
            ctx.HostLeases.Add(HostLease.Propose(
                _studio, PlatformActorId.New(), Hall, From, To, 50_000, DateTimeOffset.UtcNow));
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new LeasingDbContext(Options()))
        {
            var repository = new HostLeaseRepository(ctx);

            var mine = await repository.ListForGranteeAsync(Teacher, CancellationToken.None);
            Assert.Equal(2, mine.Count);
            Assert.Contains(mine, l => l.TenantId == _studio);
            Assert.Contains(mine, l => l.TenantId == otherStudio);

            var thisStudio = await repository.ListForStudioAsync(_studio, CancellationToken.None);
            Assert.Equal(2, thisStudio.Count);
            Assert.All(thisStudio, l => Assert.Equal(_studio, l.TenantId));
        }
    }

    // #5942 — the number on the «Оренда» ring cell: offers NOBODY HAS ANSWERED. Every other state has
    // been answered (or withdrawn), so counting the studio's whole grant list would put its lease history
    // on the cell as a digit that stands still — the raw group size #3995 declined.
    [Fact]
    public async Task ProposedCount_CountsUnansweredOffersOfThisStudioOnly()
    {
        var otherStudio = TenantId.New();

        await using (var ctx = new LeasingDbContext(Options()))
        {
            ctx.HostLeases.Add(Proposed());
            ctx.HostLeases.Add(Proposed(hall: Guid.NewGuid()));

            // Answered — accepted and declined alike. The offer is settled either way.
            var accepted = Proposed(hall: Guid.NewGuid());
            accepted.Accept(DateTimeOffset.UtcNow);
            ctx.HostLeases.Add(accepted);

            var declined = Proposed(hall: Guid.NewGuid());
            declined.Decline(DateTimeOffset.UtcNow);
            ctx.HostLeases.Add(declined);

            // The studio's own retraction — nobody is waiting on it either.
            var withdrawn = Proposed(hall: Guid.NewGuid());
            withdrawn.Withdraw(DateTimeOffset.UtcNow);
            ctx.HostLeases.Add(withdrawn);

            // Another venue's unanswered offer — the control that separates "this studio's" from "any".
            ctx.HostLeases.Add(Proposed(studio: otherStudio, hall: Guid.NewGuid()));

            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new LeasingDbContext(Options()))
        {
            var repository = new HostLeaseRepository(ctx);

            Assert.Equal(2, await repository.CountProposedForStudioAsync(_studio, CancellationToken.None));
            Assert.Equal(1, await repository.CountProposedForStudioAsync(otherStudio, CancellationToken.None));
            Assert.Equal(0, await repository.CountProposedForStudioAsync(TenantId.New(), CancellationToken.None));
        }
    }

    // #5953 — the GRANTEE's mirror of the count above: the number on the «Оренда залів» ring cell, which
    // is what THIS practitioner owes an answer to. Two properties no studio-side test can cover, and both
    // are the point of the cell: it crosses tenants (a practitioner leasing from three studios is the
    // normal case, DEC-098), and it never filters by one.
    [Fact]
    public async Task ProposedCountForGrantee_CountsUnansweredOffersToThisActor_AcrossEveryVenue()
    {
        var otherStudio = TenantId.New();
        var otherTeacher = new PlatformActorId(Guid.NewGuid());

        await using (var ctx = new LeasingDbContext(Options()))
        {
            ctx.HostLeases.Add(Proposed());
            // A SECOND VENUE's unanswered offer to the same practitioner — it counts, and this is exactly
            // what a tenant-scoped count would have dropped.
            ctx.HostLeases.Add(Proposed(studio: otherStudio, hall: Guid.NewGuid()));

            // Answered — by this practitioner, either way. Nothing is owed on a settled offer.
            var accepted = Proposed(hall: Guid.NewGuid());
            accepted.Accept(DateTimeOffset.UtcNow);
            ctx.HostLeases.Add(accepted);

            var declined = Proposed(hall: Guid.NewGuid());
            declined.Decline(DateTimeOffset.UtcNow);
            ctx.HostLeases.Add(declined);

            // Retracted by the studio before anyone answered — nobody is waiting on this practitioner.
            var withdrawn = Proposed(hall: Guid.NewGuid());
            withdrawn.Withdraw(DateTimeOffset.UtcNow);
            ctx.HostLeases.Add(withdrawn);

            // Somebody else's unanswered offer — the control that separates "mine" from "any".
            ctx.HostLeases.Add(HostLease.Propose(
                _studio, otherTeacher, Guid.NewGuid(), From, To, 50_000, DateTimeOffset.UtcNow));

            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new LeasingDbContext(Options()))
        {
            var repository = new HostLeaseRepository(ctx);

            Assert.Equal(2, await repository.CountProposedForGranteeAsync(Teacher, CancellationToken.None));
            Assert.Equal(1, await repository.CountProposedForGranteeAsync(otherTeacher, CancellationToken.None));
            Assert.Equal(0, await repository.CountProposedForGranteeAsync(new PlatformActorId(Guid.NewGuid()), CancellationToken.None));
        }
    }

    // One studio cannot reach another's lease by id, even holding the right id.
    [Fact]
    public async Task AnotherStudio_CannotFindThisStudiosLease()
    {
        HostLeaseId id;
        await using (var ctx = new LeasingDbContext(Options()))
        {
            var lease = Proposed();
            ctx.HostLeases.Add(lease);
            await ctx.SaveChangesAsync();
            id = lease.Id;
        }

        await using (var ctx = new LeasingDbContext(Options()))
        {
            var repository = new HostLeaseRepository(ctx);
            Assert.Null(await repository.FindAsync(TenantId.New(), id, CancellationToken.None));
            Assert.NotNull(await repository.FindAsync(_studio, id, CancellationToken.None));
        }
    }
}
