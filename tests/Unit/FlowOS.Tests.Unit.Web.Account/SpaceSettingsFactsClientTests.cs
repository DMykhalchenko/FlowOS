// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Access;
using FlowOS.Web.Admin;
using FlowOS.Web.Billing;
using FlowOS.Web.Booking;
using FlowOS.Web.Leasing;
using FlowOS.Web.Memberships;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Settings;
using FlowOS.Web.Telegram;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

public sealed class SpaceSettingsFactsClientTests
{
    private readonly IStudioSettingsClient _studio = Substitute.For<IStudioSettingsClient>();
    private readonly IBookingAdminClient _booking = Substitute.For<IBookingAdminClient>();
    private readonly IMembershipAdminClient _memberships = Substitute.For<IMembershipAdminClient>();
    private readonly ISpaceHallsClient _halls = Substitute.For<ISpaceHallsClient>();
    private readonly IStudioInstructorClient _instructors = Substitute.For<IStudioInstructorClient>();
    private readonly IPaymentProviderConnectionsClient _payments = Substitute.For<IPaymentProviderConnectionsClient>();
    private readonly ITelegramConnectClient _telegram = Substitute.For<ITelegramConnectClient>();
    private readonly ISpaceAccessClient _access = Substitute.For<ISpaceAccessClient>();
    private readonly ISubscriptionBillingClient _billing = Substitute.For<ISubscriptionBillingClient>();

    private SpaceSettingsFactsClient Sut() =>
        new(_studio, _booking, _memberships, _halls, _instructors, _payments, _telegram, _access, _billing, NullLogger<SpaceSettingsFactsClient>.Instance);

    [Fact]
    public async Task AReadThatFails_LeavesOnlyItsOwnFactUnknown()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var viewer = new PlatformActorId(Guid.NewGuid());
        _studio.GetSlugAsync(tenant, Arg.Any<CancellationToken>()).Returns("dykhannia");
        _studio.GetDisciplinesWelcomedAsync(tenant, Arg.Any<CancellationToken>()).Returns(Task.FromException<IReadOnlyList<string>>(new InvalidOperationException("boom")));
        _halls.CountHallsAsync(tenant, Arg.Any<CancellationToken>()).Returns(2);

        var facts = await Sut().GetAsync(tenant, viewer, viewerIsOwner: false, CancellationToken.None);

        Assert.Equal("dykhannia", facts.Slug);
        Assert.Null(facts.Disciplines);
        Assert.Equal(2, facts.Halls);
    }

    [Fact]
    public async Task ForAnAdministrator_ThePaymentsAndTheTariffAreNotRead()
    {
        var tenant = new TenantId(Guid.NewGuid());

        var facts = await Sut().GetAsync(tenant, new PlatformActorId(Guid.NewGuid()), viewerIsOwner: false, CancellationToken.None);

        Assert.Null(facts.PaymentsConnected);
        Assert.Null(facts.Tariff);
        await _payments.DidNotReceiveWithAnyArgs().GetConnectionsAsync(default, default);
        await _billing.DidNotReceiveWithAnyArgs().GetForTenantAsync(default, default);
    }
}
