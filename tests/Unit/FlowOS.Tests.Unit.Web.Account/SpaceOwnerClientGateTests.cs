// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Access;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Web.Billing;
using FlowOS.Web.Payments;
using FlowOS.Web.Security;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// DEC-257 / #7435 — the tariff and the payment providers are the owner's. A client runs inside the circuit with no HTTP pipeline in front of it, so the
// refusal is the method's own. The scope factory is EMPTY: the refusal must come before any handler is even resolved, so a missing service would throw
// instead and the test would fail rather than pass for the wrong reason.
public class SpaceOwnerClientGateTests
{
    private sealed class Guard(bool isOwner) : ISpaceOwnerGuard
    {
        public Task<bool> IsOwnerOfAsync(TenantId space, CancellationToken cancellationToken) => Task.FromResult(isOwner);
    }

    private static IServiceScopeFactory EmptyScopes() => new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();

    private static PaymentProviderConnectionsClient Payments(bool isOwner) => new(EmptyScopes(), new Guard(isOwner));

    private static SubscriptionBillingClient Billing(bool isOwner) => new(EmptyScopes(), new Guard(isOwner));

    [Fact]
    public async Task AnAdministrator_CannotConnectRotateUpdateOrDisconnectAStudiosProvider()
    {
        var client = Payments(isOwner: false);
        var studio = PaymentsSubject.Studio(Guid.NewGuid());

        var results = new[]
        {
            await client.ConnectAsync(studio, PaymentProvider.LiqPay, "credential", Guid.NewGuid(), default),
            await client.RotateAsync(studio, PaymentProvider.LiqPay, "credential", default),
            await client.ConnectMonobankTerminalAsync(studio, "token", Guid.NewGuid(), default),
            await client.RotateMonobankTerminalAsync(studio, "token", default),
            await client.UpdatePayoutAsync(studio, PaymentProvider.LiqPay, "UA00", "name", default),
            await client.DisconnectAsync(studio, PaymentProvider.LiqPay, default),
        };

        Assert.All(results, r =>
        {
            Assert.False(r.Success);
            Assert.Equal(SpaceAccessErrors.OwnerOnly, r.ErrorCode);
        });
    }

    [Fact]
    public async Task AnAdministrator_CannotBuyCancelOrSetTheSignerOfTheStudiosTariff()
    {
        var client = Billing(isOwner: false);
        var studio = TenantId.New();

        var purchase = await client.StartPurchaseForTenantAsync(studio, PlatformActorId.New(), BillingPeriod.Month, null, [], default);
        var cancel = await client.RequestCancellationForTenantAsync(studio, default);
        var signer = await client.SetSignerIdentityForTenantAsync(studio, "Name", SignerRole.AccountHolder, null, default);

        Assert.Equal(SpaceAccessErrors.OwnerOnly, purchase.ErrorCode);
        Assert.Equal(SpaceAccessErrors.OwnerOnly, cancel.ErrorCode);
        Assert.Equal(SpaceAccessErrors.OwnerOnly, signer.ErrorCode);
    }

    private sealed class CountingGuard : ISpaceOwnerGuard
    {
        public int Asked { get; private set; }

        public Task<bool> IsOwnerOfAsync(TenantId space, CancellationToken cancellationToken)
        {
            Asked++;
            return Task.FromResult(false);
        }
    }

    [Fact]
    public async Task APractitionersOwnProvider_IsNotAskedAboutAnOwner()
    {
        var guard = new CountingGuard();
        var client = new PaymentProviderConnectionsClient(EmptyScopes(), guard);

        // Past the gate there is no handler in the empty container, so the call throws — what matters is that the owner question was never put.
        await Assert.ThrowsAnyAsync<Exception>(() => client.DisconnectAsync(
            PaymentsSubject.Practitioner(Guid.NewGuid()), PaymentProvider.LiqPay, default));

        Assert.Equal(0, guard.Asked);
    }
}
