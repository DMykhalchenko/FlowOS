// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Leasing;
using FlowOS.Web.Profile;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #4642 review — RentChargeClient's own window filter and name resolution, the layer PaymentsFeedSource
// no longer does either job in. A bUnit test with a fake IRentChargeClient cannot see this: it only
// proves the fake was called (#2520's shape), never that the real client's filter or lookup does what it
// claims.
public sealed class RentChargeClientTests
{
    private static readonly TenantId Landlord = TenantId.New();
    private static readonly DateTimeOffset To = DateTimeOffset.UtcNow;
    private static readonly DateTimeOffset From = To.AddDays(-90);

    private static IRentChargeClient BuildClient(FakeRentChargeRepository charges, FakeProfileRepository profiles, IPersonAvatarClient? avatars = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IRentChargeRepository>(charges);
        services.AddSingleton<IPractitionerProfileRepository>(profiles);
        services.AddScoped<GetPractitionerDisplayNameHandler>();
        services.AddSingleton<ITenantRepository>(new FakeTenantRepository());
        services.AddSingleton(avatars ?? new FakePersonAvatarClient());
        var provider = services.BuildServiceProvider();
        return new RentChargeClient(provider.GetRequiredService<IServiceScopeFactory>());
    }

    private static RentCharge Charge(Guid payerActorId, long amountKopecks, DateTimeOffset recordedAt) =>
        RentCharge.Record(
            Landlord, RentPayer.Practitioner(new PlatformActorId(payerActorId)), HostLeaseId.New(),
            $"slot-{Guid.NewGuid():N}", amountKopecks, recordedAt);

    // #6315 — the lease sheet's «use» block. A cancelled charge's occurrence never happened (DEC-096), so it
    // counts as neither a class nor money; another lease's charges never leak into this one's figures.
    [Fact]
    public async Task GetUseForLeaseAsync_SumsThisLeasesCharges_ByState_ExcludingCancelled()
    {
        var lease = HostLeaseId.New();
        RentCharge Under(HostLeaseId id, long kopecks) => RentCharge.Record(
            Landlord, RentPayer.Practitioner(new PlatformActorId(Guid.NewGuid())), id,
            $"slot-{Guid.NewGuid():N}", kopecks, To);

        var due = Under(lease, 10000);
        var settled = Under(lease, 20000);
        settled.Settle(To);
        var waived = Under(lease, 40000);
        waived.Waive("related_party", To);
        var cancelled = Under(lease, 80000);
        cancelled.Cancel("class_cancelled", To);
        var otherLease = Under(HostLeaseId.New(), 160000);

        var client = BuildClient(new FakeRentChargeRepository([due, settled, waived, cancelled, otherLease]), new FakeProfileRepository());

        var use = await client.GetUseForLeaseAsync(Landlord, lease, CancellationToken.None);

        Assert.Equal(new RentUseSummary(Classes: 3, BilledKopecks: 70000, SettledKopecks: 20000, DueKopecks: 10000, WaivedKopecks: 40000), use);
    }

    [Fact]
    public async Task GetForLandlordAsync_ExcludesChargesRecordedOutsideTheWindow()
    {
        var tooOld = Charge(Guid.NewGuid(), 60000, From.AddDays(-1));
        var charges = new FakeRentChargeRepository([tooOld]);
        var profiles = new FakeProfileRepository();
        var client = BuildClient(charges, profiles);

        var rows = await client.GetForLandlordAsync(Landlord, From, To, CancellationToken.None);

        Assert.Empty(rows);
    }

    [Fact]
    public async Task GetForLandlordAsync_ResolvesTheNameOnlyForRowsInsideTheWindow()
    {
        var payerId = Guid.NewGuid();
        var inWindow = Charge(payerId, 60000, To.AddDays(-1));
        var outOfWindow = Charge(Guid.NewGuid(), 60000, From.AddDays(-1));
        var charges = new FakeRentChargeRepository([inWindow, outOfWindow]);
        var profiles = new FakeProfileRepository();
        profiles.Add(payerId, "Марта Дорошенко");
        var client = BuildClient(charges, profiles);

        var rows = await client.GetForLandlordAsync(Landlord, From, To, CancellationToken.None);

        var row = Assert.Single(rows);
        Assert.Equal("Марта Дорошенко", row.PayerDisplayName);
        // The out-of-window payer was never looked up at all — proving the filter runs BEFORE resolution,
        // not merely that its row is dropped afterward.
        Assert.Equal(1, profiles.LookupCount);
    }

    [Fact]
    public async Task GetForLandlordAsync_UnresolvableName_FallsBackToEmpty_NotNull()
    {
        var payerId = Guid.NewGuid();
        var charge = Charge(payerId, 60000, To.AddDays(-1));
        var charges = new FakeRentChargeRepository([charge]);
        var profiles = new FakeProfileRepository(); // no profile registered for payerId
        var client = BuildClient(charges, profiles);

        var rows = await client.GetForLandlordAsync(Landlord, From, To, CancellationToken.None);

        Assert.Equal(string.Empty, Assert.Single(rows).PayerDisplayName);
    }

    // #5698 — a Practitioner payer's face resolves alongside their name.
    [Fact]
    public async Task GetForLandlordAsync_APractitionerPayerWithAFace_ResolvesIt()
    {
        var payerId = Guid.NewGuid();
        var charge = Charge(payerId, 60000, To.AddDays(-1));
        var charges = new FakeRentChargeRepository([charge]);
        var client = BuildClient(charges, new FakeProfileRepository(), new FakePersonAvatarClient(new Dictionary<Guid, string> { [payerId] = "media/face.jpg" }));

        var rows = await client.GetForLandlordAsync(Landlord, From, To, CancellationToken.None);

        Assert.Equal("media/face.jpg", Assert.Single(rows).PayerFaceRef);
    }

    // #5698 — the negative control: a payer nobody uploaded a photo for stays null, not a fabricated ref.
    [Fact]
    public async Task GetForLandlordAsync_APractitionerPayerWithNoFace_StaysNull()
    {
        var payerId = Guid.NewGuid();
        var charge = Charge(payerId, 60000, To.AddDays(-1));
        var charges = new FakeRentChargeRepository([charge]);
        var client = BuildClient(charges, new FakeProfileRepository());

        var rows = await client.GetForLandlordAsync(Landlord, From, To, CancellationToken.None);

        Assert.Null(Assert.Single(rows).PayerFaceRef);
    }

    // #7354 (D18-H4) — the ledger composes TWO reads of the landlord's own charges: every Due one (whenever it arose) and the month's rows, the month taken on the studio's clock. The names
    // are resolved once for both lists; the month's list carries no Due row (it stands in the first list); the figures are the query's own, not a sum of the page.
    [Fact]
    public async Task GetLedgerAsync_ReadsDueAndTheMonth_ResolvesNames_AndCarriesTheQuerysFigures()
    {
        var payer = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 11, 4, 9, 0, 0, TimeSpan.Zero);
        RentChargeRowDto Row(RentChargeStatus status, long kopecks, DateTimeOffset about, DateTimeOffset? late = null) =>
            new(RentChargeId.New(), RentPayer.Practitioner(new PlatformActorId(payer)), "occ", kopecks, status, about, about, late, null, null);
        var due = Row(RentChargeStatus.Due, 50_000, now.AddDays(-40));
        var settled = Row(RentChargeStatus.Settled, 60_000, now.AddDays(-2), late: now.AddDays(-3));
        var monthDue = Row(RentChargeStatus.Due, 10_000, now.AddDays(-1));
        var repo = new LedgerRepository(
            due: new RentChargeListPage([due], 1, DueTotalKopecks: 60_000, SettledInMonthKopecks: 0),
            month: new RentChargeListPage([settled, monthDue], 2, DueTotalKopecks: 60_000, SettledInMonthKopecks: 60_000));
        var profiles = new FakeProfileRepository();
        profiles.Add(payer, "Ірина К.");
        var services = new ServiceCollection();
        services.AddSingleton<IRentChargeRepository>(repo);
        services.AddSingleton<IPractitionerProfileRepository>(profiles);
        services.AddScoped<GetPractitionerDisplayNameHandler>();
        services.AddScoped<ListRentChargesForLandlordHandler>();
        services.AddSingleton<TimeProvider>(new FixedNow(now));
        services.AddSingleton(new FlowOS.Web.Scheduling.StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), new FixedNow(now)));
        var client = new RentChargeClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());

        var ledger = await client.GetLedgerAsync(Landlord, CancellationToken.None);

        Assert.Equal(60_000, ledger.DueTotalKopecks);
        Assert.Equal(60_000, ledger.SettledInMonthKopecks);
        Assert.Equal((2026, 11), (ledger.Year, ledger.MonthNumber));
        Assert.Equal([50_000L], ledger.Due.Select(c => c.AmountKopecks));
        Assert.Equal("Ірина К.", Assert.Single(ledger.Due).PayerDisplayName);
        var history = Assert.Single(ledger.Month);
        Assert.Equal("Settled", history.Status);
        Assert.True(history.IsLateCancelled);
        Assert.Equal(settled.AboutAt, history.SettledAt);
        // November starts at 00:00 on the studio clock (Kyiv, UTC+2 in winter), which is 22:00 on 31 October in UTC.
        Assert.Equal(new DateTimeOffset(2026, 10, 31, 22, 0, 0, TimeSpan.Zero), repo.MonthFromUtc);
    }

    private sealed class FixedNow(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class LedgerRepository(RentChargeListPage due, RentChargeListPage month) : IRentChargeRepository
    {
        public DateTimeOffset? MonthFromUtc { get; private set; }

        public Task<RentChargeListPage> QueryForLandlordAsync(
            TenantId landlordTenantId, RentChargeStatus? status, DateTimeOffset? monthFromUtc, DateTimeOffset? monthToUtc, int skip, int take,
            CancellationToken cancellationToken)
        {
            MonthFromUtc = monthFromUtc ?? MonthFromUtc;
            return Task.FromResult(status == RentChargeStatus.Due ? due : month);
        }

        public Task<RentCharge?> FindAsync(TenantId landlordTenantId, RentChargeId id, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<RentCharge?> FindByOccurrenceAsync(TenantId landlordTenantId, string occurrenceRef, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<RentCharge>> ListForLandlordAsync(TenantId landlordTenantId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<RentCharge>> ListForPayerAsync(RentPayer payer, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<RentCharge>> ListForLeaseAsync(TenantId landlordTenantId, HostLeaseId leaseId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task AddAsync(RentCharge charge, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeRentChargeRepository(IReadOnlyList<RentCharge> charges) : IRentChargeRepository
    {

        public Task<RentCharge?> FindAsync(TenantId landlordTenantId, RentChargeId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<RentCharge?> FindByOccurrenceAsync(TenantId landlordTenantId, string occurrenceRef, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<RentCharge>> ListForLandlordAsync(TenantId landlordTenantId, CancellationToken cancellationToken)
            => Task.FromResult(charges);

        public Task<IReadOnlyList<RentCharge>> ListForPayerAsync(RentPayer payer, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<RentChargeListPage> QueryForLandlordAsync(
            TenantId landlordTenantId, RentChargeStatus? status, DateTimeOffset? monthFromUtc, DateTimeOffset? monthToUtc, int skip, int take,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<RentCharge>> ListForLeaseAsync(TenantId landlordTenantId, HostLeaseId leaseId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<RentCharge>>(
                [.. charges.Where(c => c.TenantId == landlordTenantId && c.LeaseId == leaseId)]);

        public Task AddAsync(RentCharge charge, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeProfileRepository : IPractitionerProfileRepository
    {
        private readonly Dictionary<Guid, PractitionerProfile> _byActor = [];

        public int LookupCount { get; private set; }

        public void Add(Guid actorId, string displayName) =>
            _byActor[actorId] = PractitionerProfile.Create(new PlatformActorId(actorId), displayName);

        public Task<PractitionerProfile?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        {
            LookupCount++;
            return Task.FromResult(_byActor.GetValueOrDefault(actorId.Value));
        }

        public Task<PractitionerProfile?> FindAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfile?> FindBySlugAsync(PractitionerSlug slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<PractitionerProfile>> GetByDisciplineAsync(string disciplineName, int skip, int take, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<PractitionerProfile>> SearchAsync(
            IReadOnlyList<string>? disciplineNames, string? elementCluster, int skip, int take,
            CancellationToken cancellationToken, IReadOnlyList<FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId>? profileIdAllowList = null, string? nameContains = null)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<PractitionerProfile>> GetByActorIdsAsync(IReadOnlyList<PlatformActorId> actorIds, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<FlowOS.Modules.Practitioner.Application.Queries.PublicPractitionerRef>> ListPublicProfilesAsync(CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task AddAsync(PractitionerProfile profile, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeTenantRepository : ITenantRepository
    {
        public Task<Tenant?> FindAsync(TenantId id, CancellationToken cancellationToken) => Task.FromResult<Tenant?>(null);
        public Task<Tenant?> FindBySlugAsync(string slug, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<(IReadOnlyList<Tenant> Items, int TotalCount)> ListActiveAsync(
            int skip, int take, CancellationToken cancellationToken, string? addressLocality = null)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<Tenant>> ListActiveWithCoordinatesAsync(CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task AddAsync(Tenant tenant, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
