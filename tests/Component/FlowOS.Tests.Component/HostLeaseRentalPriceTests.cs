// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Leasing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #11645 — a lease made by a confirmed hall rental carries a zero rate by design, so its row said «безкоштовно» while a charge of the window's price was recorded. The price is on the request that made the lease: the client reads it
// from the requests it already lists and the row says it; a lease from a proposal keeps reading its own rate.
public sealed class HostLeaseRentalPriceTests
{
    private static readonly TenantId Landlord = TenantId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = new(2026, 12, 10, 8, 0, 0, TimeSpan.Zero);

    private static HostLeaseDto Dto(long rate, long? rentalPrice) => new(
        Guid.NewGuid(), Landlord.Value, "Простір", Teacher.Value, string.Empty, Guid.NewGuid(), "Зал", Start, Start.AddHours(2), rate, "Active", Now, Now, null, null, RentalPriceKopecks: rentalPrice);

    [Fact]
    public void ARentalLease_SaysThePriceOfTheWindow_NotTheZeroRateItCarries()
    {
        var rental = Dto(rate: 0, rentalPrice: 52_500);
        var free = AdminFree();

        Assert.Contains("525", HostLeaseStateFormatter.Rate(rental));
        Assert.NotEqual(free, HostLeaseStateFormatter.Rate(rental));
        Assert.Contains("525", HostLeaseStateFormatter.RateWithUnit(rental));
        Assert.Contains("window", HostLeaseStateFormatter.RateWithUnit(rental), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AProposedLease_KeepsReadingItsOwnRate_AndAFreeOneStaysFree()
    {
        var proposed = Dto(rate: 40_000, rentalPrice: null);
        var free = Dto(rate: 0, rentalPrice: null);

        Assert.Contains("400", HostLeaseStateFormatter.Rate(proposed));
        Assert.Contains("per class", HostLeaseStateFormatter.RateWithUnit(proposed), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(AdminFree(), HostLeaseStateFormatter.Rate(free));
    }

    [Fact]
    public async Task TheClient_AttachesTheConfirmedRequestsPrice_ToTheLeaseItCreated_ForTheTeacher_AndNotToAnotherLease()
    {
        var rentalLease = HostLease.GrantForRental(Landlord, Teacher, Guid.NewGuid(), Start, Start.AddMinutes(90), Now);
        var proposedLease = HostLease.Propose(Landlord, Teacher, null, Start.AddDays(1), Start.AddDays(10), 40_000, Now);
        var request = HallRentalRequest.Request(Landlord, Teacher, rentalLease.HallId!.Value, Start, Start.AddMinutes(90), 24, Now);
        request.Confirm(52_500, rentalLease.Id, Now);

        var leases = Substitute.For<IHostLeaseRepository>();
        leases.ListForGranteeAsync(Teacher, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<HostLease>>([rentalLease, proposedLease]));
        var requests = Substitute.For<IHallRentalRequestRepository>();
        requests.ListForRequesterAsync(Teacher, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<HallRentalRequest>>([request]));
        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindAsync(Landlord, Arg.Any<CancellationToken>()).Returns(Tenant.Create(Landlord, "Простір", "prostir"));
        var halls = Substitute.For<IHallRepository>();
        halls.GetByTenantAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<FlowOS.Modules.Scheduling.Domain.Entities.Hall>>([]));

        var services = new ServiceCollection().AddSingleton(leases).AddSingleton(requests).AddSingleton(tenants).AddSingleton(halls).AddScoped<GetHallsHandler>();
        var client = new HostLeaseClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), new FlowOS.Web.Scheduling.StudioTime(new ConfigurationBuilder().Build()));

        var rows = await client.GetForGranteeAsync(Teacher, CancellationToken.None);

        Assert.Equal(52_500, rows.Single(r => r.Id == rentalLease.Id.Value).RentalPriceKopecks);
        Assert.Null(rows.Single(r => r.Id == proposedLease.Id.Value).RentalPriceKopecks);
    }

    // The row the caller re-renders in place after «Завершити» is read back by its own path: it must keep the price too, or «525 ₴» turns back into «безкоштовно» the moment the lease is ended.
    [Fact]
    public async Task TheRowReadBackAfterEnding_KeepsThePriceOfItsRental_ForTheStudio()
    {
        var lease = HostLease.GrantForRental(Landlord, Teacher, Guid.NewGuid(), Start, Start.AddMinutes(90), Now);
        var request = HallRentalRequest.Request(Landlord, Teacher, lease.HallId!.Value, Start, Start.AddMinutes(90), 24, Now);
        request.Confirm(52_500, lease.Id, Now);

        var leases = Substitute.For<IHostLeaseRepository>();
        leases.FindAsync(Landlord, lease.Id, Arg.Any<CancellationToken>()).Returns(lease);
        var requests = Substitute.For<IHallRentalRequestRepository>();
        requests.ListForLandlordAsync(Landlord, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<HallRentalRequest>>([request]));
        var halls = Substitute.For<IHallRepository>();
        halls.GetByTenantAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<FlowOS.Modules.Scheduling.Domain.Entities.Hall>>([]));
        var profiles = Substitute.For<IPractitionerProfileRepository>();

        var services = new ServiceCollection().AddSingleton(leases).AddSingleton(requests).AddSingleton(halls).AddSingleton(profiles)
            .AddSingleton<TimeProvider>(new FixedClock(Now.AddHours(1))).AddScoped<GetHallsHandler>().AddScoped<EndHostLeaseHandler>();
        var client = new HostLeaseClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), new FlowOS.Web.Scheduling.StudioTime(new ConfigurationBuilder().Build()));

        var ended = await client.EndAsync(Landlord, lease.Id, "ended_by_studio", CancellationToken.None);

        Assert.Equal(52_500, ended.RentalPriceKopecks);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static string AdminFree() => FlowOS.Web.Localization.AdminText.Get("State.HostLease.Free");
}
