// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Web.Attendance;
using FlowOS.Web.Leasing;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Leasing;

// #8013 — the two doors of a hall rental request behind the handler, so a caller that is not the sheet meets them too. The gate is the real one over the
// profile and host stores; the handler is the real one with every store a double, and what is pinned is that a refusal touches none of them.
public sealed class HallRentalRequesterGateTests
{
    private static readonly DateTimeOffset Start = new(2026, 10, 20, 15, 0, 0, TimeSpan.Zero);

    private readonly IPractitionerProfileRepository _profiles = Substitute.For<IPractitionerProfileRepository>();
    private readonly ITenantHostResolver _hosts = Substitute.For<ITenantHostResolver>();
    private readonly TenantId _landlord = TenantId.New();

    private HallRentalRequesterGate Gate() => new(new GetOwnPractitionerProfileHandler(_profiles), _hosts);

    private PlatformActorId APractitioner()
    {
        var actor = PlatformActorId.New();
        _profiles.FindByActorAsync(actor, Arg.Any<CancellationToken>()).Returns(PractitionerProfile.Create(actor, "Anna"));
        return actor;
    }

    [Fact]
    public async Task APractitioner_WhoIsNotAHostOfTheLandlord_MayRequest()
    {
        var teacher = APractitioner();
        _hosts.IsHostOfTenantAsync(_landlord, teacher, Arg.Any<CancellationToken>()).Returns(false);

        await Gate().EnsureMayRequestAsync(teacher, _landlord, CancellationToken.None);
    }

    [Fact]
    public async Task APersonWithNoPractitionerProfile_IsRefusedWithItsCode()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Gate().EnsureMayRequestAsync(PlatformActorId.New(), _landlord, CancellationToken.None));

        Assert.Equal("hall_search.practitioner_required", ex.Message);
    }

    [Fact]
    public async Task AHostOfTheLandlordStudio_IsRefusedForItsOwnHall()
    {
        var host = APractitioner();
        _hosts.IsHostOfTenantAsync(_landlord, host, Arg.Any<CancellationToken>()).Returns(true);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Gate().EnsureMayRequestAsync(host, _landlord, CancellationToken.None));

        Assert.Equal("hall_rental.own_hall", ex.Message);
    }

    [Fact]
    public async Task AHostOfAnotherStudio_IsNotRefusedBecauseOfIt()
    {
        var teacher = APractitioner();
        _hosts.IsHostOfTenantAsync(_landlord, teacher, Arg.Any<CancellationToken>()).Returns(false);
        _hosts.IsHostOfTenantAsync(Arg.Is<TenantId>(t => t != _landlord), teacher, Arg.Any<CancellationToken>()).Returns(true);

        await Gate().EnsureMayRequestAsync(teacher, _landlord, CancellationToken.None);
    }

    [Fact]
    public async Task TheHandler_AsksTheGateFirst_AndAFailedGateReadsAndWritesNothing()
    {
        var requests = Substitute.For<IHallRentalRequestRepository>();
        var terms = Substitute.For<IRentalTermsRepository>();
        var gate = Substitute.For<IHallRentalRequesterGate>();
        gate.EnsureMayRequestAsync(default, default, default).ReturnsForAnyArgs(Task.FromException(new InvalidOperationException("hall_rental.own_hall")));
        var handler = new RequestHallRentalHandler(
            requests, terms, Substitute.For<IHostLeaseRepository>(), Substitute.For<IHallWindowAvailability>(), Substitute.For<IStudioHallDirectory>(),
            Substitute.For<IPlanQuotaQuery>(), gate, TimeProvider.System);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new RequestHallRentalCommand(_landlord, PlatformActorId.New(), Guid.NewGuid(), Start, Start.AddHours(1)), CancellationToken.None));

        Assert.Equal("hall_rental.own_hall", ex.Message);
        await requests.DidNotReceiveWithAnyArgs().LockHallAsync(default, default, default);
        await requests.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
        await terms.DidNotReceiveWithAnyArgs().ResolveAsync(default, default, default);
    }
}
