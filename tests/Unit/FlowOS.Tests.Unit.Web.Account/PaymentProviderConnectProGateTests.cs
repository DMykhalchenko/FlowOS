// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;
using FlowOS.Web.Security;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #4337 — the REAL boundary for "a Free tenant may not connect a payment provider" is
// PaymentProviderConnectionsClient.ConnectAsync, not PaymentsSettingsBody's markup: the body drives this
// client over the Blazor circuit and no HTTP endpoint connects a provider, so there is no request pipeline
// to hang ProEntitlementEndpointFilter on. These tests drive the client directly, past the UI.
public sealed class PaymentProviderConnectProGateTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConnectAsync_NonProSubject_RefusesWithProRequired(bool practitionerSubject)
    {
        // canGrantTrial: false — this subject has already had (and lapsed) a subscription, so #4901's
        // trial fallback grants nothing and the refusal stands.
        var client = ClientWith(isPro: false, canGrantTrial: false);

        var result = await client.ConnectAsync(
            Subject(practitionerSubject), PaymentProvider.LiqPay, "credential", Guid.NewGuid(), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("platform.pro_required", result.ErrorCode);
    }

    // #4901 — connecting the first online provider is one of the trial's triggers: a subject that has NEVER
    // had a subscription gets one on this very attempt and passes, rather than being refused outright.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConnectAsync_NonProSubjectWithNoPriorSubscription_GrantsATrialAndPassesTheGate(bool practitionerSubject)
    {
        var client = ClientWith(isPro: false, canGrantTrial: true);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => client.ConnectAsync(
            Subject(practitionerSubject), PaymentProvider.LiqPay, "credential", Guid.NewGuid(), CancellationToken.None));

        Assert.Contains("ConnectPaymentProviderHandler", ex.Message, StringComparison.Ordinal);
    }

    // The owner's ruling narrows the gate to ONLINE rails: PrivatBank's «Термінал» is a card handed over at
    // the desk, which is the «Оплата в студії» the free plan is defined by. A non-Pro subject must therefore
    // get PAST the gate for that provider — proved the same way as the Pro leg: the fixture registers no
    // ConnectPaymentProviderHandler, so reaching its resolution is the evidence the gate did not refuse.
    [Fact]
    public async Task ConnectAsync_NonProSubject_ConnectingTheInPersonTerminal_IsNotGated()
    {
        var client = ClientWith(isPro: false);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => client.ConnectAsync(
            Subject(practitionerSubject: false), PaymentProvider.PrivatBankTerminal, "credential", Guid.NewGuid(), CancellationToken.None));

        Assert.Contains("ConnectPaymentProviderHandler", ex.Message, StringComparison.Ordinal);
    }

    // D52-X66 / DEC-433 items 5 and 7 (#12216) — with Release.Platform.ProLimits on, connecting an online provider is free for a subject without Pro,
    // and it starts no trial: the trial starts only when the person chooses it. Reaching the handler resolution is the evidence the gate let it through.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConnectAsync_ProLimitsOn_NonProSubject_ConnectsAnOnlineProvider_WithoutATrial(bool practitionerSubject)
    {
        var trials = new StubTrialGrantService(canGrant: true);
        var client = ClientWith(isPro: false, proLimitsOn: true, trials: trials);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => client.ConnectAsync(
            Subject(practitionerSubject), PaymentProvider.Monobank, "credential", Guid.NewGuid(), CancellationToken.None));

        Assert.Contains("ConnectPaymentProviderHandler", ex.Message, StringComparison.Ordinal);
        Assert.Equal(0, trials.Calls);
    }

    // The subject is not decoration: an INDEPENDENT practitioner's Pro lives on the practitioner subject, so
    // asking the tenant would refuse someone who is paying for it. The stub answers Pro for exactly one
    // subject kind, so each leg proves the client asked about the kind it was handed.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task IsProAsync_AsksAboutTheSubjectItWasGiven(bool practitionerSubject)
    {
        var client = ClientWith(isPro: true, proKindIsPractitioner: practitionerSubject);

        Assert.True(await client.IsProAsync(Subject(practitionerSubject), CancellationToken.None));
        Assert.False(await client.IsProAsync(Subject(!practitionerSubject), CancellationToken.None));
    }

    // The control the refusal above needs: without it, "refused" passes for every reason the call could
    // fail, including a gate that never ran. The service provider here registers the entitlement query and
    // NOTHING else, so a Pro tenant must get past the gate and die on the very next line — the
    // GetRequiredService<ConnectPaymentProviderHandler>() that this fixture deliberately cannot satisfy.
    // That throw IS the evidence the gate let it through; it is raised before ConnectAsync's try block, so
    // it cannot be swallowed into a Fail(...) result.
    [Fact]
    public async Task ConnectAsync_ProSubject_PassesTheGate_AndReachesTheHandlerResolution()
    {
        var client = ClientWith(isPro: true);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => client.ConnectAsync(
            Subject(practitionerSubject: false), PaymentProvider.LiqPay, "credential", Guid.NewGuid(), CancellationToken.None));

        Assert.Contains("ConnectPaymentProviderHandler", ex.Message, StringComparison.Ordinal);
    }

    private static PaymentsSubject Subject(bool practitionerSubject) => practitionerSubject
        ? PaymentsSubject.Practitioner(Guid.NewGuid())
        : PaymentsSubject.Studio(Guid.NewGuid());

    private static PaymentProviderConnectionsClient ClientWith(
        bool isPro, bool? proKindIsPractitioner = null, bool canGrantTrial = false, bool proLimitsOn = false, StubTrialGrantService? trials = null)
    {
        var services = new ServiceCollection();
        services.AddScoped<IProEntitlementQuery>(_ => new StubEntitlementQuery(isPro, proKindIsPractitioner));
        services.AddScoped<IProTrialGrantService>(_ => trials ?? new StubTrialGrantService(canGrantTrial));
        services.AddSingleton<IReleaseFlagGate>(new StubFlagGate(proLimitsOn));
        return new PaymentProviderConnectionsClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), new OwnerOfEverySpace());
    }

    // These tests are about the Pro gate, so the person is the owner and the owner gate (DEC-257) stays out of the way; SpaceOwnerClientGateTests covers it.
    private sealed class OwnerOfEverySpace : ISpaceOwnerGuard
    {
        public Task<bool> IsOwnerOfAsync(TenantId space, CancellationToken cancellationToken) => Task.FromResult(true);
    }

    // `proKindIsPractitioner` null answers the same for both subject kinds; set, it answers `isPro` for that
    // kind ONLY — which is what makes a test able to tell "asked about the practitioner" from "asked about
    // the tenant and happened to get the same answer".
    private sealed class StubEntitlementQuery(bool isPro, bool? proKindIsPractitioner) : IProEntitlementQuery
    {
        public Task<bool> IsProAsync(TenantId tenant, CancellationToken cancellationToken)
            => Task.FromResult(isPro && proKindIsPractitioner is not true);

        public Task<bool> IsProAsync(PlatformActorId actor, CancellationToken cancellationToken)
            => Task.FromResult(isPro && proKindIsPractitioner is not false);

        public Task<bool> IsAtLeastAsync(TenantId tenant, ProTier minimumTier, CancellationToken cancellationToken)
            => Task.FromResult(false);

        public Task<bool> IsAtLeastAsync(PlatformActorId actor, ProTier minimumTier, CancellationToken cancellationToken)
            => Task.FromResult(false);
    }

    // #4901 — stands in for the trial-grant fallback the gate consults before refusing. `canGrant: true`
    // simulates a subject that has never had a subscription (the trial's own idempotency lives in
    // ProTrialGrantServiceTests, not here — this only proves the CLIENT reacts correctly to either answer).
    private sealed class StubTrialGrantService(bool canGrant) : IProTrialGrantService
    {
        public int Calls { get; private set; }

        public Task<bool> EnsureTrialAsync(TenantId tenant, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(canGrant);
        }

        public Task<bool> EnsureTrialAsync(PlatformActorId actor, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(canGrant);
        }
    }

    private sealed class StubFlagGate(bool proLimitsOn) : IReleaseFlagGate
    {
        public bool IsEnabled(ReleaseFlag flag) => proLimitsOn && flag == ReleaseFlags.PlatformProLimits;
    }
}
