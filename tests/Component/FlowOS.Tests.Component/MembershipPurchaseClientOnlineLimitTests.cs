using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Memberships;
using FlowOS.Web.Payments;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// D52-X66b (#12216) — what the membership page is told about the space's online-payment limit, read through the real MembershipPurchaseClient:
// where the buyer has a choice, a used-up limit drops the card way; where the space takes only a card, the limit is not even asked, since that
// buyer has no on-site way and the payment goes through past it.
public sealed class MembershipPurchaseClientOnlineLimitTests
{
    [Theory]
    [InlineData(PaymentTimingPolicy.Optional, true, true, true)]
    [InlineData(PaymentTimingPolicy.Optional, false, true, false)]
    [InlineData(PaymentTimingPolicy.Required, true, false, false)]
    public async Task TheContext_CarriesTheLimit_OnlyWhereTheBuyerMayPayOnSite(
        PaymentTimingPolicy policy, bool limitReached, bool acceptsOnSite, bool expectedLimit)
    {
        var tenant = Tenant.Create(TenantId.New(), "Простір", "prostir");
        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindBySlugAsync("prostir", Arg.Any<CancellationToken>()).Returns(tenant);
        var plans = Substitute.For<IMembershipPlanRepository>();
        var payments = Substitute.For<IPaymentProviderConnectionsClient>();
        payments.GetPaymentTimingPolicyAsync(tenant.Id.Value, Arg.Any<CancellationToken>()).Returns(policy);
        payments.IsOnlineLimitReachedAsync(PaymentsSubject.Studio(tenant.Id.Value), Arg.Any<CancellationToken>()).Returns(limitReached);

        var services = new ServiceCollection();
        services.AddScoped(_ => tenants);
        services.AddScoped(_ => plans);
        services.AddScoped(_ => payments);
        services.AddScoped(_ => Substitute.For<IWithheldTenants>());
        await using var provider = services.BuildServiceProvider();
        var client = new MembershipPurchaseClient(provider.GetRequiredService<IServiceScopeFactory>());

        var context = await client.GetPurchaseContextAsync("prostir", Guid.NewGuid(), viewer: null, CancellationToken.None);

        Assert.NotNull(context);
        Assert.Equal((acceptsOnSite, expectedLimit), (context.AcceptsOnSite, context.OnlineLimitReached));
        if (policy == PaymentTimingPolicy.Required)
            await payments.DidNotReceive().IsOnlineLimitReachedAsync(Arg.Any<PaymentsSubject>(), Arg.Any<CancellationToken>());
    }
}
