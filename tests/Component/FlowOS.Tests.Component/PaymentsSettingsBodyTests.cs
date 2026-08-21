using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Admin;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Payments;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2141/#2347 — PaymentsSettingsBody rides the flat/line canon (component-canon §1.3/§2/§4a):
// tonal-hairline sections + key/value status line-rows + a FlowLineField credential field, the twin of
// TelegramSettingsBody. Never renders CredentialRef/plaintext or a raw IBAN/PAN (INV-PAY-010/015) — the
// DTO the body reads from has no field for either.
public sealed class PaymentsSettingsBodyTests : FlowOSTestContext
{
    [Fact]
    public void NoConnections_RendersConnectFieldsForBothProviders_NoStatusRows()
    {
        var cut = RenderWith(new FakePaymentProviderConnectionsClient([]));

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll("section.ps-grp"));
            Assert.Empty(cut.FindAll(".flow-panel"));
            // Five credential fields: Monobank one, LiqPay two (private + public key, #3392),
            // PrivatBank Terminal two (clid + key, #2870).
            Assert.Equal(5, cut.FindAll(".ps-grp .lf input.lf-input").Count);
            Assert.Empty(cut.FindAll(".ps-rows .ps-row"));
        });
    }

    [Fact]
    public void MonobankConnected_RendersStatusLineRows_AndMaskedPayoutOnly()
    {
        var connection = new PaymentProviderConnectionDto(
            Guid.NewGuid(), "Monobank", "Connected", 1,
            "IBAN •• 4821", "ФОП Іванов",
            Guid.NewGuid(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null);

        var cut = RenderWith(new FakePaymentProviderConnectionsClient([connection]));

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".ps-rows .ps-row"));
            // Masked payout display renders; no raw IBAN/PAN or credential ever appears in markup.
            Assert.Contains("IBAN •• 4821", cut.Markup);
            Assert.DoesNotContain("CipherText", cut.Markup);
            // The still-not-connected providers show their connect fields: LiqPay (2) + PrivatBank Terminal (2).
            Assert.Equal(4, cut.FindAll(".ps-grp .lf input.lf-input").Count);
        });
    }

    [Fact]
    public async Task Connect_Success_ReloadsAndShowsConnectedRow()
    {
        var client = new FakePaymentProviderConnectionsClient([]);
        var cut = RenderWith(client);

        cut.WaitForAssertion(() => Assert.Equal(5, cut.FindAll(".ps-grp .lf input.lf-input").Count));

        var input = cut.FindAll(".ps-grp .lf input.lf-input")[0];
        await cut.InvokeAsync(() => input.Change("secret-token"));

        var connectButton = cut.FindAll("button").First(b => b.TextContent.Contains("Connect", StringComparison.Ordinal));
        await cut.InvokeAsync(() => connectButton.Click());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ps-rows .ps-row")));
        Assert.True(client.ConnectCalled);
    }

    // #2870 — PrivatBank Terminal is the only provider with a two-part secret. Its group renders TWO
    // credential fields (clid + signing key), and Connect encodes the pair into the ONE opaque credential
    // the connection stores — so the connect/rotate/status shape stays identical to the single-secret
    // providers. Guards both the render and the encoding.
    [Fact]
    public async Task PrivatBankTerminal_RendersTwoFields_AndConnectEncodesThePair()
    {
        var client = new FakePaymentProviderConnectionsClient([]);
        var cut = RenderWith(client);

        cut.WaitForAssertion(() => Assert.Equal(5, cut.FindAll(".ps-grp .lf input.lf-input").Count));

        // The PrivatBank Terminal group is last (Providers order: Monobank, LiqPay, PrivatBankTerminal),
        // and has two fields. Re-find fresh after each change so no handler goes stale across re-renders.
        Assert.Equal(2, cut.FindAll("section.ps-grp")[2].QuerySelectorAll("input.lf-input").Length);
        await cut.InvokeAsync(() => cut.FindAll("section.ps-grp")[2].QuerySelectorAll("input.lf-input")[0].Change("4444555566"));    // clid
        await cut.InvokeAsync(() => cut.FindAll("section.ps-grp")[2].QuerySelectorAll("input.lf-input")[1].Change("sk_live_abc123")); // signing key

        var connectButton = cut.FindAll("section.ps-grp")[2].QuerySelectorAll("button")
            .First(b => b.TextContent.Contains("Connect", StringComparison.Ordinal));
        await cut.InvokeAsync(() => connectButton.Click());

        cut.WaitForAssertion(() => Assert.Equal(PaymentProvider.PrivatBankTerminal, client.LastProvider));
        // Both parts survived as the one encoded credential the connection persists.
        var decoded = PrivatBankTerminalCredential.Decode(client.LastCredential!);
        Assert.Equal("4444555566", decoded.Clid);
        Assert.Equal("sk_live_abc123", decoded.SigningKey);
    }

    // #3392 — LiqPay is a two-part credential too: the private key (already existed) plus the public key
    // GenerateLiqPayCheckoutHandler needs in every checkout payload. Connect encodes the pair into the ONE
    // opaque credential the connection stores, same trick as PrivatBank Terminal above.
    [Fact]
    public async Task LiqPay_RendersTwoFields_AndConnectEncodesThePair()
    {
        var client = new FakePaymentProviderConnectionsClient([]);
        var cut = RenderWith(client);

        cut.WaitForAssertion(() => Assert.Equal(5, cut.FindAll(".ps-grp .lf input.lf-input").Count));

        // Providers order: Monobank, LiqPay, PrivatBankTerminal — LiqPay's group is index 1, two fields.
        Assert.Equal(2, cut.FindAll("section.ps-grp")[1].QuerySelectorAll("input.lf-input").Length);
        await cut.InvokeAsync(() => cut.FindAll("section.ps-grp")[1].QuerySelectorAll("input.lf-input")[0].Change("sandbox_private_abc"));   // private key
        await cut.InvokeAsync(() => cut.FindAll("section.ps-grp")[1].QuerySelectorAll("input.lf-input")[1].Change("sandbox_i00000000"));    // public key

        var connectButton = cut.FindAll("section.ps-grp")[1].QuerySelectorAll("button")
            .First(b => b.TextContent.Contains("Connect", StringComparison.Ordinal));
        await cut.InvokeAsync(() => connectButton.Click());

        cut.WaitForAssertion(() => Assert.Equal(PaymentProvider.LiqPay, client.LastProvider));
        var decoded = LiqPayCredential.Decode(client.LastCredential!);
        Assert.Equal("sandbox_private_abc", decoded.PrivateKey);
        Assert.Equal("sandbox_i00000000", decoded.PublicKey);
    }

    [Fact]
    public async Task Rotate_Success_ClearsFieldAndHidesEditor()
    {
        var connection = new PaymentProviderConnectionDto(
            Guid.NewGuid(), "Monobank", "Connected", 1,
            null, null, Guid.NewGuid(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null);

        var client = new FakePaymentProviderConnectionsClient([connection]);
        var cut = RenderWith(client);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ps-rows .ps-row")));

        var rotateToggle = cut.FindAll("button.ps-row-action").First(b => b.TextContent.Contains("credential", StringComparison.OrdinalIgnoreCase));
        await cut.InvokeAsync(() => rotateToggle.Click());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ps-rotate-editor .lf input.lf-input")));

        var rotateInput = cut.Find(".ps-rotate-editor .lf input.lf-input");
        await cut.InvokeAsync(() => rotateInput.Change("new-secret-token"));

        var confirmButton = cut.FindAll(".ps-rotate-editor button").First(b => b.TextContent.Contains("Update", StringComparison.Ordinal));
        await cut.InvokeAsync(() => confirmButton.Click());

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".ps-rotate-editor")));
        Assert.True(client.RotateCalled);
    }

    [Fact]
    public async Task Disconnect_BlockedByPendingPayments_ShowsInlineError()
    {
        var connection = new PaymentProviderConnectionDto(
            Guid.NewGuid(), "Monobank", "Connected", 1,
            null, null, Guid.NewGuid(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null);

        var client = new FakePaymentProviderConnectionsClient([connection])
        {
            DisconnectResult = PaymentsAdminResult.Fail("payment.provider_disconnect_blocked_pending_payments"),
        };
        var cut = RenderWith(client);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ps-rows .ps-row")));

        var disconnectButton = cut.FindAll("button.ps-row-action.destructive")[0];
        await cut.InvokeAsync(() => disconnectButton.Click());

        cut.WaitForAssertion(() =>
            Assert.Contains("in progress", cut.Markup, StringComparison.OrdinalIgnoreCase));
    }

    // #3262/#3643 — the provider trial toggle, alongside the payment-timing control. Off/Free/Discounted;
    // the Save button commits the choice (Discounted also requires a price before Save is enabled).
    [Fact]
    public async Task TrialToggle_Enable_PersistsAFreePolicy()
    {
        var client = new FakePaymentProviderConnectionsClient([]);
        var cut = RenderWith(client);

        await cut.InvokeAsync(() => cut.Find("#trial-class").Change("1"));
        await ClickTrialSaveAsync(cut);

        cut.WaitForAssertion(() => Assert.True(client.TrialEnabled));
        Assert.Equal(TrialPricingMode.Free, client.TrialMode);
        Assert.Null(client.TrialPrice);
    }

    [Fact]
    public async Task TrialToggle_Disable_TurnsTheOfferOff()
    {
        var client = new FakePaymentProviderConnectionsClient([]) { TrialEnabled = true };
        var cut = RenderWith(client);

        await cut.InvokeAsync(() => cut.Find("#trial-class").Change("0"));
        await ClickTrialSaveAsync(cut);

        cut.WaitForAssertion(() => Assert.False(client.TrialEnabled));
    }

    // #3643 (Feature B) — Discounted mode reveals a price field; Save is disabled until it holds a positive
    // number, and the committed policy carries the price in kopecks (UAH → kopecks, same conversion
    // CreateProductPage uses).
    [Fact]
    public async Task TrialToggle_Discounted_RevealsPriceField_AndPersistsThePriceInKopecks()
    {
        var client = new FakePaymentProviderConnectionsClient([]);
        var cut = RenderWith(client);

        await cut.InvokeAsync(() => cut.Find("#trial-class").Change("2"));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name='trial-price']")));
        var saveButton = cut.FindAll("button").First(b => b.TextContent.Contains("Save", StringComparison.Ordinal));
        Assert.True(saveButton.HasAttribute("disabled"));

        await cut.InvokeAsync(() => cut.Find("input[name='trial-price']").Change("150"));
        cut.WaitForAssertion(() =>
            Assert.False(cut.FindAll("button").First(b => b.TextContent.Contains("Save", StringComparison.Ordinal)).HasAttribute("disabled")));

        await ClickTrialSaveAsync(cut);

        cut.WaitForAssertion(() => Assert.True(client.TrialEnabled));
        Assert.Equal(TrialPricingMode.Discounted, client.TrialMode);
        Assert.Equal(15000, client.TrialPrice);
    }

    // #4304 — practitioner instance (no Tenant param): the billing-contact-email group does not render.
    [Fact]
    public void NoTenant_DoesNotRenderBillingEmailGroup()
    {
        var cut = RenderWith(new FakePaymentProviderConnectionsClient([]));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("section.ps-grp")));
        Assert.DoesNotContain("billing-contact-email", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Tenant_RendersBillingEmailGroup_PrefilledFromSettings()
    {
        var studioSettings = new FakeStudioSettingsClient { BillingContactEmail = "owner@studio.com" };
        var cut = RenderWith(new FakePaymentProviderConnectionsClient([]), TenantId.New(), studioSettings);

        cut.WaitForAssertion(() =>
            Assert.Equal("owner@studio.com", cut.Find("input[name='billing-contact-email']").GetAttribute("value")));
    }

    [Fact]
    public async Task Tenant_SaveBillingEmail_Success_ShowsConfirmation()
    {
        var studioSettings = new FakeStudioSettingsClient();
        var cut = RenderWith(new FakePaymentProviderConnectionsClient([]), TenantId.New(), studioSettings);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name='billing-contact-email']")));
        await cut.InvokeAsync(() => cut.Find("input[name='billing-contact-email']").Change("owner@studio.com"));

        var billingGroup = cut.FindAll("section.ps-grp").Single(s => s.QuerySelector("input[name='billing-contact-email']") is not null);
        await cut.InvokeAsync(() => billingGroup.QuerySelector("button")!.Click());

        cut.WaitForAssertion(() => Assert.True(studioSettings.SetBillingContactEmailCalled));
        Assert.Equal("owner@studio.com", studioSettings.LastSetBillingContactEmail);
    }

    [Fact]
    public async Task Tenant_SaveBillingEmail_Invalid_ShowsInlineDomainError()
    {
        var studioSettings = new FakeStudioSettingsClient { SetBillingContactEmailThrows = "tenant.invalid_billing_contact_email" };
        var cut = RenderWith(new FakePaymentProviderConnectionsClient([]), TenantId.New(), studioSettings);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name='billing-contact-email']")));
        await cut.InvokeAsync(() => cut.Find("input[name='billing-contact-email']").Change("not-an-email"));

        var billingGroup = cut.FindAll("section.ps-grp").Single(s => s.QuerySelector("input[name='billing-contact-email']") is not null);
        await cut.InvokeAsync(() => billingGroup.QuerySelector("button")!.Click());

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("tenant.invalid_billing_contact_email", cut.Markup, StringComparison.Ordinal);
    }

    private static async Task ClickTrialSaveAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        var saveButton = cut.FindAll("button").First(b => b.TextContent.Contains("Save", StringComparison.Ordinal));
        await cut.InvokeAsync(() => saveButton.Click());
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderWith(
        FakePaymentProviderConnectionsClient client, TenantId? tenant = null, FakeStudioSettingsClient? studioSettings = null)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Owner"),
            new Claim("tenant_id", Guid.NewGuid().ToString()),
            new Claim("platform_actor_id", Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        Services.AddSingleton<IPaymentProviderConnectionsClient>(client);
        Services.AddSingleton<IStudioSettingsClient>(studioSettings ?? new FakeStudioSettingsClient());

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<PaymentsSettingsBody>(child =>
            {
                if (tenant is { } t)
                    child.Add(p => p.Tenant, t);
            }));
    }

    // #4304 — the «Фіскальні чеки» group only renders for the studio instance (Tenant set); the
    // practitioner instance never passes it, matching `SubscriptionSettingsBody`'s own convention.
    private sealed class FakeStudioSettingsClient : IStudioSettingsClient
    {
        public string? BillingContactEmail { get; set; }
        public string? LastSetBillingContactEmail { get; private set; }
        public bool SetBillingContactEmailCalled { get; private set; }
        public string? SetBillingContactEmailThrows { get; set; }

        public Task<StudioSettingsDto?> GetAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<StudioSettingsDto?>(new StudioSettingsDto(
                "Studio", null, null, null, null, "UTC",
                IsGoogleSignInEnabled: true, IsFacebookSignInEnabled: true,
                BillingContactEmail: BillingContactEmail));

        public Task SetBillingContactEmailAsync(TenantId tenantId, string? email, CancellationToken cancellationToken)
        {
            SetBillingContactEmailCalled = true;
            LastSetBillingContactEmail = email;
            if (SetBillingContactEmailThrows is not null)
                throw new InvalidOperationException(SetBillingContactEmailThrows);
            BillingContactEmail = email;
            return Task.CompletedTask;
        }

        public Task UpdateAsync(TenantId tenantId, string actor, string? streetAddress, string? addressLocality, string? telephone, string? googleBusinessProfileUrl, string timeZoneId, double? latitude, double? longitude, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task SetGoogleSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task SetFacebookSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<string?> GetSlugAsync(TenantId tenantId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<string>> GetDisciplinesWelcomedAsync(TenantId tenantId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task SetDisciplinesWelcomedAsync(TenantId tenantId, string actor, IReadOnlyList<string> disciplines, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<string> UploadLogoAsync(TenantId tenantId, string contentType, byte[] bytes, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task SetLogoAsync(TenantId tenantId, string? logoRef, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakePaymentProviderConnectionsClient(IReadOnlyList<PaymentProviderConnectionDto> connections) : IPaymentProviderConnectionsClient
    {
        private List<PaymentProviderConnectionDto> _connections = connections.ToList();

        public bool ConnectCalled { get; private set; }
        public bool RotateCalled { get; private set; }
        public PaymentProvider? LastProvider { get; private set; }
        public string? LastCredential { get; private set; }
        public PaymentsAdminResult DisconnectResult { get; set; } = PaymentsAdminResult.Ok();

        public Task<IReadOnlyList<PaymentProviderConnectionDto>> GetConnectionsAsync(Guid tenantId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<PaymentProviderConnectionDto>>(_connections);

        // #2949 — booking payment-timing policy.
        public PaymentTimingPolicy TimingPolicy { get; set; } = PaymentTimingPolicy.Off;

        public Task<PaymentTimingPolicy> GetPaymentTimingPolicyAsync(Guid tenantId, CancellationToken ct)
            => Task.FromResult(TimingPolicy);

        public Task<PaymentsAdminResult> SetPaymentTimingPolicyAsync(Guid tenantId, PaymentTimingPolicy policy, CancellationToken ct)
        {
            TimingPolicy = policy;
            return Task.FromResult(PaymentsAdminResult.Ok());
        }

        public bool TrialEnabled { get; set; }
        public TrialPricingMode TrialMode { get; set; } = TrialPricingMode.Free;
        public long? TrialPrice { get; set; }

        public Task<TrialClassPolicyResult> GetTrialClassPolicyAsync(Guid tenantId, CancellationToken ct)
            => Task.FromResult(TrialEnabled ? new TrialClassPolicyResult(true, TrialMode, TrialPrice) : TrialClassPolicyResult.Disabled);

        public Task<PaymentsAdminResult> SetTrialClassPolicyAsync(Guid tenantId, bool enabled, TrialPricingMode mode, long? discountedPriceKopecks, CancellationToken ct)
        {
            TrialEnabled = enabled;
            TrialMode = mode;
            TrialPrice = discountedPriceKopecks;
            return Task.FromResult(PaymentsAdminResult.Ok());
        }

        public Task<PaymentsAdminResult> ConnectAsync(Guid tenantId, PaymentProvider provider, string credential, Guid connectedByUserId, CancellationToken ct)
        {
            ConnectCalled = true;
            LastProvider = provider;
            LastCredential = credential;
            _connections = _connections
                .Where(c => c.Provider != provider.ToString())
                .Append(new PaymentProviderConnectionDto(
                    Guid.NewGuid(), provider.ToString(), "Connected", 1, null, null,
                    connectedByUserId, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null))
                .ToList();
            return Task.FromResult(PaymentsAdminResult.Ok());
        }

        public Task<PaymentsAdminResult> RotateAsync(Guid tenantId, PaymentProvider provider, string newCredential, CancellationToken ct)
        {
            RotateCalled = true;
            return Task.FromResult(PaymentsAdminResult.Ok());
        }

        public Task<PaymentsAdminResult> UpdatePayoutAsync(Guid tenantId, PaymentProvider provider, string maskedAccountDisplay, string? recipientDisplayName, CancellationToken ct)
            => Task.FromResult(PaymentsAdminResult.Ok());

        public Task<PaymentsAdminResult> DisconnectAsync(Guid tenantId, PaymentProvider provider, CancellationToken ct)
            => Task.FromResult(DisconnectResult);
    }
}
