// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Payments.Application.Quotas;
using FlowOS.Web.Admin;
using FlowOS.Web.Components;
using FlowOS.Web.Payments;
using FlowOS.Web.SEO;
using FlowOS.Web.Security;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// D52-X66c (#12216, board ActualProLimit80) — «80% · 16 з 20 онлайн-оплат · Тариф» in «Потребує дії»: one row per payee of the person, from 80 % of the limit.
public sealed class OnlinePaymentLimitReminderClientTests
{
    private static readonly PlatformActorId Actor = new(Guid.Parse("11111111-2222-4333-8444-555555555555"));
    private static readonly Guid Tenant = Guid.Parse("66666666-7777-4888-8999-aaaaaaaaaaaa");
    private static readonly DateTimeOffset MonthEnds = new(2026, 12, 31, 22, 0, 0, TimeSpan.Zero);

    private readonly IClientPermissionCheck _permissions = Substitute.For<IClientPermissionCheck>();
    private readonly IPaymentProviderConnectionsClient _payments = Substitute.For<IPaymentProviderConnectionsClient>();

    private OnlinePaymentLimitReminderClient Client => new(new ActiveFacetRoles(_permissions), _payments, NullLogger<OnlinePaymentLimitReminderClient>.Instance);

    private static ClaimsPrincipal User() =>
        new(new ClaimsIdentity([new Claim(FlowClaimTypes.PlatformActorId, Actor.Value.ToString()), new Claim(FlowClaimTypes.TenantIdSnakeCase, Tenant.ToString())], "test"));

    private void Holds(string policy) => _permissions.IsAuthorizedAsync(Arg.Any<ClaimsPrincipal>(), policy).Returns(true);

    private void Quota(PaymentsSubject subject, int? limit, int used) =>
        _payments.GetOnlinePaymentQuotaAsync(subject, Arg.Any<CancellationToken>()).Returns(new OnlinePaymentQuotaReading(limit, used, MonthEnds));

    [Fact]
    public async Task ASpaceAt80Percent_HasOneRow_ToItsTariff()
    {
        Holds(AuthorizationPolicies.StudioStaff);
        Quota(PaymentsSubject.Studio(Tenant), 20, 16);

        var row = Assert.Single(await Client.GetAsync(User(), Actor, CancellationToken.None));

        Assert.Equal((16, 20, 80, false), (row.Used, row.Limit, row.Percent, row.IsReached));
        Assert.Equal(FlowOS.Web.Components.Shared.Settings.PlanComparisonBody.SpaceRoute, row.Href);
    }

    [Fact]
    public async Task ASpaceBelow80Percent_HasNoRow()
    {
        Holds(AuthorizationPolicies.StudioStaff);
        Quota(PaymentsSubject.Studio(Tenant), 20, 15);

        Assert.Empty(await Client.GetAsync(User(), Actor, CancellationToken.None));
    }

    [Fact]
    public async Task ASpaceAtTheLimit_ReadsReached_AndTheRingStopsAt100EvenWhenPastIt()
    {
        Holds(AuthorizationPolicies.StudioStaff);
        Quota(PaymentsSubject.Studio(Tenant), 20, 22);

        var row = Assert.Single(await Client.GetAsync(User(), Actor, CancellationToken.None));

        Assert.True(row.IsReached);
        Assert.Equal((22, 100), (row.Used, row.Percent));
    }

    [Fact]
    public async Task APayeeWithoutALimit_HasNoRow_ProOrTheFlagOffReadAsNoLimit()
    {
        Holds(AuthorizationPolicies.StudioStaff);
        Quota(PaymentsSubject.Studio(Tenant), null, 500);

        Assert.Empty(await Client.GetAsync(User(), Actor, CancellationToken.None));
    }

    [Fact]
    public async Task AnIndependentTeacher_HasHerOwnRow_ToTheTeachersTariff()
    {
        Holds(AuthorizationPolicies.Practitioner);
        Quota(PaymentsSubject.Practitioner(Actor.Value), 20, 20);

        var row = Assert.Single(await Client.GetAsync(User(), Actor, CancellationToken.None));

        Assert.Equal(PaymentsSubject.Practitioner(Actor.Value), row.Subject);
        Assert.Equal(FlowOS.Web.Components.Shared.Settings.PlanComparisonBody.PractitionerRoute, row.Href);
    }

    [Fact]
    public async Task APersonWhoIsOnlyAStudent_IsNeverAsked_AndHasNoRow()
    {
        Quota(PaymentsSubject.Studio(Tenant), 20, 20);

        Assert.Empty(await Client.GetAsync(User(), Actor, CancellationToken.None));
        await _payments.DidNotReceiveWithAnyArgs().GetOnlinePaymentQuotaAsync(default, default);
    }

    [Fact]
    public async Task AFailedRead_HasNoRow_TheFeedKeepsItsOtherRows()
    {
        Holds(AuthorizationPolicies.StudioStaff);
        _payments.GetOnlinePaymentQuotaAsync(Arg.Any<PaymentsSubject>(), Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("boom"));

        Assert.Empty(await Client.GetAsync(User(), Actor, CancellationToken.None));
    }
}
