// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Leasing;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #10828 layer 4e — RentChargeClient.GetFactsAsync: the hall, the window and the hourly rate under a rental charge's amount (boards RentChargeDetail / DeskRentChargeDetail).
// The detail sheet's bUnit tests use a double of the client and so cannot see this half: that the rental behind the charge is found by its own occurrence key, in the landlord's
// own tenant, and that a charge for a class — or a key that only looks like a rental — answers nothing.
public sealed class RentChargeFactsTests
{
    private static readonly TenantId Landlord = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = new(2026, 11, 30, 16, 0, 0, TimeSpan.Zero);

    private static (IRentChargeClient Client, IHallRentalRequestRepository Requests) Build(Hall? hall)
    {
        var requests = Substitute.For<IHallRentalRequestRepository>();
        var halls = Substitute.For<IHallRepository>();
        halls.FindAsync(Arg.Any<HallId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(hall is not null && call.Arg<HallId>() == hall.Id && call.Arg<TenantId>() == Landlord ? hall : null));

        var services = new ServiceCollection();
        services.AddSingleton(requests);
        services.AddSingleton(halls);
        var provider = services.BuildServiceProvider();
        return (new RentChargeClient(provider.GetRequiredService<IServiceScopeFactory>()), requests);
    }

    private static HallRentalRequest Confirmed(Hall hall, int hours, long priceKopecks)
    {
        var request = HallRentalRequest.Request(Landlord, new PlatformActorId(Guid.NewGuid()), hall.Id.Value, Start, Start.AddHours(hours), 24, Now);
        request.Confirm(priceKopecks, HostLeaseId.New(), Now);
        return request;
    }

    [Fact]
    public async Task ARentalCharge_AnswersTheHallName_TheWindow_AndThePricePerHour()
    {
        var hall = Hall.Create(Landlord, "Світлий зал", 12);
        var (client, requests) = Build(hall);
        var request = Confirmed(hall, hours: 2, priceKopecks: 60000);
        requests.FindAsync(Landlord, request.Id, Arg.Any<CancellationToken>()).Returns(request);

        var facts = await client.GetFactsAsync(Landlord, RentCharge.RentalOccurrenceRef(request.Id.Value), CancellationToken.None);

        Assert.NotNull(facts);
        Assert.Equal("Світлий зал", facts.HallName);
        Assert.Equal(Start, facts.StartUtc);
        Assert.Equal(Start.AddHours(2), facts.EndUtc);
        Assert.Equal(30000, facts.RatePerHourKopecks);
    }

    [Fact]
    public async Task AHallThatIsGone_AnswersAnEmptyName_ButStillTheWindow()
    {
        var hall = Hall.Create(Landlord, "Світлий зал", 12);
        var (client, requests) = Build(hall: null);
        var request = Confirmed(hall, hours: 1, priceKopecks: 30000);
        requests.FindAsync(Landlord, request.Id, Arg.Any<CancellationToken>()).Returns(request);

        var facts = await client.GetFactsAsync(Landlord, RentCharge.RentalOccurrenceRef(request.Id.Value), CancellationToken.None);

        Assert.NotNull(facts);
        Assert.Equal(string.Empty, facts.HallName);
        Assert.Equal(30000, facts.RatePerHourKopecks);
    }

    [Fact]
    public async Task ARentalOfAnotherStudio_AnswersNothing()
    {
        var hall = Hall.Create(Landlord, "Світлий зал", 12);
        var (client, requests) = Build(hall);
        var request = Confirmed(hall, hours: 2, priceKopecks: 60000);
        requests.FindAsync(Landlord, request.Id, Arg.Any<CancellationToken>()).Returns(request);

        var facts = await client.GetFactsAsync(TenantId.New(), RentCharge.RentalOccurrenceRef(request.Id.Value), CancellationToken.None);

        Assert.Null(facts);
    }

    [Theory]
    [InlineData("slot-0b6f1c0a2c2d4a8e9f3b5d7a1c3e5f70")]
    [InlineData("rental-not-a-guid")]
    [InlineData("rental-")]
    [InlineData("")]
    public async Task AnOccurrenceThatIsNotARentalKey_AnswersNothing_AndReadsNothing(string occurrenceRef)
    {
        var (client, requests) = Build(hall: null);

        var facts = await client.GetFactsAsync(Landlord, occurrenceRef, CancellationToken.None);

        Assert.Null(facts);
        await requests.DidNotReceiveWithAnyArgs().FindAsync(default, default, default);
    }
}
