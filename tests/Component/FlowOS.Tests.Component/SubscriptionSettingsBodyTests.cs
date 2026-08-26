using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Web.Billing;
using FlowOS.Web.Components.Shared.Settings;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #3221 (3184a) — the read-only «Підписка» body. Guards the spec's load-bearing distinctions:
// Free (no subscription row) is a SUCCESS state, never the error state; a read FAILURE is the error
// state, never rendered as the free plan; the card shows brand + masked last-TWO with no expiry; and
// invoice history is honestly empty (backing data is #334), never a fabricated list. Assertions key on
// the invariant (English) resx values, matching the peer settings-body tests' culture.
public sealed class SubscriptionSettingsBodyTests : FlowOSTestContext
{
    private readonly FakeSubscriptionBillingClient _client = new();

    public SubscriptionSettingsBodyTests()
    {
        Services.AddSingleton<ISubscriptionBillingClient>(_client);
    }

    [Fact]
    public void Free_Renders_FreePlan_And_Unlock_Not_Error_Not_Card()
    {
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("Free plan", visible);
            Assert.Contains("Unlock Pro", visible);
            // Free is a successful read of "no subscription" — never the error state.
            Assert.DoesNotContain("Couldn't load", visible);
            // No card section for a subject with no subscription.
            Assert.DoesNotContain("sub-card", cut.Markup);
            Assert.DoesNotContain("Payment method", visible);
        });
    }

    [Fact]
    public void ClientFailure_Renders_Error_Not_FreePlan()
    {
        // The single most important distinction: a load FAILURE must not be shown as the free plan.
        _client.Throw = new InvalidOperationException("boom");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("Couldn't load", visible);
            Assert.DoesNotContain("Free plan", visible);
            Assert.DoesNotContain("Unlock Pro", visible);
        });
    }

    [Fact]
    public void Active_Renders_Card_BrandAndMaskedLastTwo()
    {
        _client.View = new SubscriptionBillingView(
            SubscriptionViewState.Active, null,
            new DateTimeOffset(2026, 8, 21, 12, 0, 0, TimeSpan.Zero), null, "Visa", "50");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("Pro active", visible);
            Assert.Contains("Visa", visible);
            // Masked last-TWO, never a fabricated four; no expiry is rendered (no source for it).
            Assert.Contains("•• 50", visible);
            Assert.Contains("Payment method", visible);
        });
    }

    [Fact]
    public void PastDue_Renders_FixPayment_Banner()
    {
        _client.View = new SubscriptionBillingView(
            SubscriptionViewState.PastDue, null,
            new DateTimeOffset(2026, 8, 21, 12, 0, 0, TimeSpan.Zero), null, "Mastercard", "18");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("Payment failed", visible);
            Assert.Contains("sub-banner", cut.Markup);
            Assert.Contains("Update your payment method", visible);
        });
    }

    [Fact]
    public void Cancelled_Renders_ActiveUntil()
    {
        _client.View = new SubscriptionBillingView(
            SubscriptionViewState.Cancelled, null,
            new DateTimeOffset(2026, 8, 21, 12, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 7, 22, 12, 0, 0, TimeSpan.Zero), null, null);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("Subscription cancelled", visible);
            Assert.Contains("Active until", visible);
        });
    }

    [Fact]
    public void Paid_State_Shows_Honest_Invoices_Empty()
    {
        _client.View = new SubscriptionBillingView(
            SubscriptionViewState.Active, null,
            new DateTimeOffset(2026, 8, 21, 12, 0, 0, TimeSpan.Zero), null, "Visa", "50");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("Invoice history will appear here later", visible);
        });
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderBody(TenantId? tenant = null)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Practitioner"),
            new Claim("platform_actor_id", Guid.NewGuid().ToString())
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<SubscriptionSettingsBody>(child => child.Add(c => c.Tenant, tenant)));
    }

    [Fact]
    public void Studio_Tenant_Uses_TenantPath_And_Renders()
    {
        _client.View = new SubscriptionBillingView(
            SubscriptionViewState.Active, null,
            new DateTimeOffset(2026, 8, 21, 12, 0, 0, TimeSpan.Zero), null, "Visa", "50");

        var cut = RenderBody(new TenantId(Guid.NewGuid()));

        cut.WaitForAssertion(() =>
        {
            // The Studio subject reads through GetForTenantAsync, never the practitioner path.
            Assert.True(_client.TenantPathUsed);
            Assert.False(_client.PractitionerPathUsed);
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("Pro active", visible);
            Assert.Contains("•• 50", visible);
        });
    }

    private sealed class FakeSubscriptionBillingClient : ISubscriptionBillingClient
    {
        public SubscriptionBillingView View { get; set; }
            = new(SubscriptionViewState.Free, null, null, null, null, null);

        public Exception? Throw { get; set; }
        public bool TenantPathUsed { get; private set; }
        public bool PractitionerPathUsed { get; private set; }

        public Task<SubscriptionBillingView> GetForPractitionerAsync(PlatformActorId actor, CancellationToken cancellationToken)
        {
            PractitionerPathUsed = true;
            return Result();
        }

        public Task<SubscriptionBillingView> GetForTenantAsync(TenantId tenant, CancellationToken cancellationToken)
        {
            TenantPathUsed = true;
            return Result();
        }

        public Task<SubscriptionPurchaseResult> StartPurchaseForTenantAsync(
            TenantId tenant, SubscriptionPlan plan, string? resultUrl, CancellationToken cancellationToken)
            => Task.FromResult(SubscriptionPurchaseResult.Fail("not_used_by_this_test"));

        private Task<SubscriptionBillingView> Result()
            => Throw is not null ? Task.FromException<SubscriptionBillingView>(Throw) : Task.FromResult(View);
    }
}
