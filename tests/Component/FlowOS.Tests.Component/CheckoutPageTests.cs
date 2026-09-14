// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Components.Pages.Admin.Payments;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.CRM;
using FlowOS.Web.Payments;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Radzen;
using Xunit;

namespace FlowOS.Tests.Component;

// #4758 — removing the AmountHelp/Description fields left `_description` in place, still gating
// `CanSubmit` while nothing could ever set it: the form could no longer be submitted at all. These
// tests are the regression guard the bug's "Regression Test Needed: yes" asks for — they render the
// page with every remaining field filled and assert the panel actually becomes submittable, and that
// submitting sends a description LiqPay's hosted page still needs, built from the order id instead of
// typed by the admin.
// #4781 — Callback URL / Return URL were mandatory raw inputs a host had no way to know a valid
// value for. The page now computes both itself from NavigationManager.BaseUri, matching
// BookingPage.razor/MembershipPurchasePage.razor.
public sealed class CheckoutPageTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();
    private readonly FakeCrmAdminClient _crmClient = new();
    private readonly FakePaymentAdminClient _paymentClient = new();

    public CheckoutPageTests()
    {
        // FlowClientPicker → FlowEntityPicker → FlowDataGrid renders through Radzen.
        Services.AddRadzenComponents();
        Services.AddSingleton<ICrmAdminClient>(_crmClient);
        Services.AddSingleton<IPaymentAdminClient>(_paymentClient);
        // #5175 — every existing test here is about the FORM, which now needs a Connected online rail
        // to render at all; the base FlowOSTestContext fake returns none. Registered here so every test
        // in this class keeps its prior premise unless it overrides this explicitly (see NoOnlineRail_*).
        Services.AddSingleton<IPaymentProviderConnectionsClient>(new ConnectedOnlineRail());
    }

    [Fact]
    public async Task AllFieldsFilled_NoDescriptionInput_BecomesSubmittable_AndSendsAnOrderBasedDescription()
    {
        var client = SeedClient(Guid.NewGuid(), "Олена", "Коваль");
        _crmClient.Seed(client);

        var cut = RenderPage();
        var panel = cut.FindComponent<FlowCreatePanel>();

        // No description, callback URL, or return URL input exists on the page at all (#4758, #4781)
        // — only order id, amount, and the client picker.
        Assert.Empty(cut.FindAll("[name=checkout-description]"));
        Assert.Empty(cut.FindAll("[name=checkout-callback]"));
        Assert.Empty(cut.FindAll("[name=checkout-return]"));

        cut.Find("input[name=checkout-order-id]").Change("ORDER-1");
        cut.Find("input[name=checkout-amount]").Change("10000");
        await cut.InvokeAsync(() => cut.FindComponent<FlowClientPicker>().Instance.SelectedChanged.InvokeAsync(client));

        // The bug: with `_description` still gating CanSubmit and no way left to set it, this stayed
        // false forever. It must become true once every remaining, actually-rendered field is filled.
        cut.WaitForAssertion(() => Assert.True(panel.Instance.CanSave));

        await cut.InvokeAsync(() => panel.Instance.OnSave.InvokeAsync());

        Assert.Equal("ORDER-1", _paymentClient.LastOrderId);
        Assert.False(string.IsNullOrWhiteSpace(_paymentClient.LastDescription));
        Assert.Contains("ORDER-1", _paymentClient.LastDescription);

        // #4781 — the page must compute these itself; a host is never asked to type them.
        Assert.False(string.IsNullOrWhiteSpace(_paymentClient.LastCallbackUrl));
        Assert.Contains("/payments/callback", _paymentClient.LastCallbackUrl);
        Assert.False(string.IsNullOrWhiteSpace(_paymentClient.LastReturnUrl));
        Assert.EndsWith("/admin/payments", _paymentClient.LastReturnUrl);

        // #5389 — the picked client's name must reach the checkout call, not just the client id: this is
        // what PaymentDetail's hero renders instead of the generic ClientFallback label.
        Assert.Equal("Олена Коваль", _paymentClient.LastClientDisplayName);
    }

    // #5175 — a direct URL visit bypasses /me/feed's own hiding of the «Новий чек» trigger, so this page
    // needs its own gate: no Connected online rail must show a dedicated explanation, never the form
    // that could only fail after «Згенерувати».
    [Fact]
    public void NoOnlineRail_ShowsDedicatedPanel_NotTheForm()
    {
        Services.AddSingleton<IPaymentProviderConnectionsClient>(new NoRailConnections());

        var cut = RenderPage();

        Assert.Empty(cut.FindAll("input[name=checkout-order-id]"));
        Assert.Contains("No online payment provider connected", cut.Markup);
        Assert.Contains("/admin/settings?active=payments", cut.Markup);
        // Distinct from the "no tenant at all" forbidden panel — a different message for a different cause.
        Assert.DoesNotContain("Payment management requires a selected studio context.", cut.Markup);
    }

    // The exact reported shape (#5175, live on prod): PrivatBankTerminal is Connected, but
    // PaymentProviderRail.IsOnline() is false for it — this must read the same as no rail at all.
    [Fact]
    public void NoOnlineRail_ShowsDedicatedPanel_WhenOnlyAnInPersonTerminalIsConnected()
    {
        Services.AddSingleton<IPaymentProviderConnectionsClient>(new ConnectedOnlineRail(PaymentProvider.PrivatBankTerminal));

        var cut = RenderPage();

        Assert.Empty(cut.FindAll("input[name=checkout-order-id]"));
        Assert.Contains("No online payment provider connected", cut.Markup);

        // #5180 (review, Tesseract) — the panel BODY must not name a rail either. It said "Connect
        // LiqPay", which was true while the gate was LiqPay-only and became false the moment this PR
        // widened it to IsOnline(): connecting Monobank now satisfies the very gate whose text sends the
        // studio to configure the acquirer that refused their activation on 2026-09-03.
        var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
        Assert.DoesNotContain("LiqPay", visible, StringComparison.OrdinalIgnoreCase);
    }

    // #5180 — INVERTED, deliberately. Until this issue, a Monobank-only studio saw the no-rail panel:
    // the page submitted through GenerateLiqPayCheckoutHandler, so the narrow gate was the honest answer
    // to a submit path that could only fail. Now the submit path is provider-agnostic, so the same studio
    // must get the form. The test was not deleted and rewritten — the assertion was turned over, because
    // the OLD expectation is exactly what regressing this change would restore.
    [Fact]
    public void AMonobankOnlyStudio_GetsTheForm_NotTheNoRailPanel()
    {
        Services.AddSingleton<IPaymentProviderConnectionsClient>(new ConnectedOnlineRail(PaymentProvider.Monobank));

        var cut = RenderPage();

        Assert.NotEmpty(cut.FindAll("input[name=checkout-order-id]"));
        Assert.DoesNotContain("No online payment provider connected", cut.Markup);
    }

    // The handoff must be the one the RESULT names. A Monobank checkout has no fields to post — its
    // hosted page is a minted invoice URL — so posting a form to LiqPay's address with empty hidden
    // inputs would take a studio's payer to the wrong acquirer's error page.
    [Fact]
    public async Task AMonobankCheckout_RendersTheMintedInvoiceLink_NotALiqPayForm()
    {
        Services.AddSingleton<IPaymentProviderConnectionsClient>(new ConnectedOnlineRail(PaymentProvider.Monobank));
        _paymentClient.Provider = PaymentProvider.Monobank;
        var client = SeedClient(Guid.NewGuid(), "Олена", "Коваль");
        _crmClient.Seed(client);

        var cut = RenderPage();
        cut.Find("input[name=checkout-order-id]").Change("ORDER-M");
        cut.Find("input[name=checkout-amount]").Change("10000");
        await cut.InvokeAsync(() => cut.FindComponent<FlowClientPicker>().Instance.SelectedChanged.InvokeAsync(client));
        var panel = cut.FindComponent<FlowCreatePanel>();
        cut.WaitForAssertion(() => Assert.True(panel.Instance.CanSave));
        // #5650 — no manual re-render here. OnSave is an EventCallback bound to CheckoutPage itself
        // (Razor's own `OnSave="SubmitAsync"` wiring), so InvokeAsync() re-renders its receiver — the
        // page — automatically, exactly as a real click through FlowDock's HandleKey does in production.
        await cut.InvokeAsync(() => panel.Instance.OnSave.InvokeAsync());

        Assert.NotEmpty(cut.FindAll("a[href='https://pay.mbnk.biz/inv-1']"));
        Assert.Empty(cut.FindAll("form[action='https://www.liqpay.ua/api/3/checkout']"));

        // #5180 (review, Tesseract) — the COPY, which an href assertion cannot see. Before this the CTA
        // read "Pay via LiqPay" and the hint promised LiqPay's Apple Pay / Google Pay, both rendered
        // above a monobank link: the one studio this whole change exists for would have been told the
        // wrong acquirer's name on the button that takes their payer somewhere else.
        // VISIBLE TEXT, not cut.Markup. The markup carries the acquirer's URL in an href/action, so a
        // markup-wide search for "LiqPay" answers about the address rather than about the copy — an
        // instrument that cannot tell the two apart cannot say no about either. (Measured: the positive
        // control below passed with the hint neutralised, because the URL kept matching.)
        var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
        Assert.DoesNotContain("LiqPay", visible, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Apple Pay", visible, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Google Pay", visible, StringComparison.OrdinalIgnoreCase);

        // #5047 — monobank's callback route is its own, and the page must supply it; the handler cannot
        // derive it from LiqPay's, which carries a ?tenantId= the monobank route does not need.
        Assert.False(string.IsNullOrWhiteSpace(_paymentClient.LastMonobankWebHookUrl));
        Assert.Contains("/payments/mono/callback", _paymentClient.LastMonobankWebHookUrl);
    }

    // The control for the pair: a LiqPay result must still render the form, so the switch above is a
    // switch and not a page that has simply stopped rendering forms.
    [Fact]
    public async Task ALiqPayCheckout_StillRendersTheHostedForm()
    {
        var client = SeedClient(Guid.NewGuid(), "Олена", "Коваль");
        _crmClient.Seed(client);

        var cut = RenderPage();
        cut.Find("input[name=checkout-order-id]").Change("ORDER-L");
        cut.Find("input[name=checkout-amount]").Change("10000");
        await cut.InvokeAsync(() => cut.FindComponent<FlowClientPicker>().Instance.SelectedChanged.InvokeAsync(client));
        var panel = cut.FindComponent<FlowCreatePanel>();
        cut.WaitForAssertion(() => Assert.True(panel.Instance.CanSave));
        // #5650 — FlowCreatePanel hands OnSave to a DockKey rendered by FlowDock, OUTSIDE this page's
        // markup: FlowDock lives in MainLayout, a sibling ancestor of the page, so a re-render FlowDock
        // triggers on itself cannot reach the page's own markup. Before #5650, OnSave was a raw
        // Func<Task>, so calling it here was a plain call with no re-render at all, and the page's own
        // written state (the LiqPay form / Monobank link) stayed invisible until something unrelated
        // repainted it — the exact live defect this issue reports. OnSave is now an EventCallback bound
        // to CheckoutPage itself (Razor's own `OnSave="SubmitAsync"` wiring), so InvokeAsync() re-renders
        // its receiver — the page — regardless of who calls it, with no manual Render() needed.
        await cut.InvokeAsync(() => panel.Instance.OnSave.InvokeAsync());

        Assert.NotEmpty(cut.FindAll("form[action='https://www.liqpay.ua/api/3/checkout']"));
        Assert.Empty(cut.FindAll("a[href='https://pay.mbnk.biz/inv-1']"));

        // #5180 (review, Tesseract) — the POSITIVE half, and it is what holds the negative half up. On
        // the LiqPay rail the page SHOULD name LiqPay and SHOULD promise the wallet methods, because
        // there they are true. Without this, the three DoesNotContain assertions in the monobank test are
        // satisfied by copy that names nothing anywhere: neutralise Checkout.RedirectHint some day — a
        // plausible tidy-up once the CTA went neutral — and the suite stays green while a LiqPay payer
        // stops being told which acquirer they are going to.
        Assert.Contains("LiqPay", string.Concat(cut.Nodes.Select(n => n.TextContent)), StringComparison.OrdinalIgnoreCase);
    }

    private sealed class NoRailConnections : IPaymentProviderConnectionsClient
    {
        public Task<bool> IsProAsync(PaymentsSubject subject, CancellationToken cancellationToken) => Task.FromResult(true);
        public Task<IReadOnlyList<PaymentProviderConnectionDto>> GetConnectionsAsync(PaymentsSubject subject, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PaymentProviderConnectionDto>>([]);
        public Task<PaymentTimingPolicy> GetPaymentTimingPolicyAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult(PaymentTimingPolicy.Off);
        public Task<PaymentsAdminResult> ConnectAsync(PaymentsSubject subject, PaymentProvider provider, string credential, Guid connectedByUserId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> RotateAsync(PaymentsSubject subject, PaymentProvider provider, string newCredential, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> UpdatePayoutAsync(PaymentsSubject subject, PaymentProvider provider, string maskedAccountDisplay, string? recipientDisplayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> DisconnectAsync(PaymentsSubject subject, PaymentProvider provider, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> SetPaymentTimingPolicyAsync(Guid tenantId, PaymentTimingPolicy policy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<TrialClassPolicyResult> GetTrialClassPolicyAsync(Guid tenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> SetTrialClassPolicyAsync(Guid tenantId, bool enabled, TrialPricingMode mode, long? discountedPriceKopecks, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/admin/payments/checkout");

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("tenant_id", TenantGuid.ToString()),
        ], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<CheckoutPage>());
    }

    // #5175 — a studio with one live Connected rail. Mirrors BookingPageTests.ConnectedOptionalPayments.
    private sealed class ConnectedOnlineRail(PaymentProvider connected = PaymentProvider.LiqPay) : IPaymentProviderConnectionsClient
    {
        public Task<bool> IsProAsync(PaymentsSubject subject, CancellationToken cancellationToken) => Task.FromResult(true);

        public Task<IReadOnlyList<PaymentProviderConnectionDto>> GetConnectionsAsync(PaymentsSubject subject, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PaymentProviderConnectionDto>>([
                new PaymentProviderConnectionDto(
                    Guid.NewGuid(), connected.ToString(), "Connected", 1,
                    null, null, Guid.NewGuid(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null)
            ]);

        public Task<PaymentTimingPolicy> GetPaymentTimingPolicyAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult(PaymentTimingPolicy.Optional);

        public Task<PaymentsAdminResult> ConnectAsync(PaymentsSubject subject, PaymentProvider provider, string credential, Guid connectedByUserId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> RotateAsync(PaymentsSubject subject, PaymentProvider provider, string newCredential, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> UpdatePayoutAsync(PaymentsSubject subject, PaymentProvider provider, string maskedAccountDisplay, string? recipientDisplayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> DisconnectAsync(PaymentsSubject subject, PaymentProvider provider, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> SetPaymentTimingPolicyAsync(Guid tenantId, PaymentTimingPolicy policy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<TrialClassPolicyResult> GetTrialClassPolicyAsync(Guid tenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> SetTrialClassPolicyAsync(Guid tenantId, bool enabled, TrialPricingMode mode, long? discountedPriceKopecks, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private static ClientDto SeedClient(Guid id, string firstName, string lastName) =>
        new(id, firstName, lastName, $"{firstName.ToLowerInvariant()}@example.com", null, "Active",
            GdprConsentGiven: true, IsErased: false);

    private sealed class FakeCrmAdminClient : ICrmAdminClient
    {
        private readonly Dictionary<Guid, ClientDto> _clients = [];

        public void Seed(ClientDto client) => _clients[client.Id] = client;

        public Task<PagedResult<ClientDto>> SearchClientsAsync(
            TenantId tenantId, string? searchTerm, int page, int pageSize, CancellationToken cancellationToken)
            => Task.FromResult(new PagedResult<ClientDto>([.. _clients.Values], _clients.Count, page, pageSize));

        public Task<ClientDto?> GetClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
        {
            _clients.TryGetValue(clientId, out var client);
            return Task.FromResult(client);
        }

        public Task<IReadOnlyList<ClientDto>> GetJoinedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ClientDto>>([]);
        public Task<ClientCardModel?> GetClientCardAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto> CreateClientAsync(TenantId tenantId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto> UpdateClientAsync(TenantId tenantId, Guid clientId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto> InactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto> SetClientNoteAsync(TenantId tenantId, Guid clientId, string? note, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<string> InviteClientAsStudentAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto?> GetClientByActorAsync(TenantId tenantId, Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<ClientDto?>(null);
        public Task<IReadOnlyList<(TenantId TenantId, Guid ClientId, string TenantName)>> GetStudiosWhereActorIsClientAsync(Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<(TenantId, Guid, string)>>([]);
    }

    private sealed class FakePaymentAdminClient : IPaymentAdminClient
    {
        public string? LastOrderId { get; private set; }
        public string? LastDescription { get; private set; }
        public string? LastCallbackUrl { get; private set; }
        public string? LastMonobankWebHookUrl { get; private set; }
        public string? LastReturnUrl { get; private set; }
        public string? LastClientDisplayName { get; private set; }

        // #5180 — which rail this fake answers as. The page must render the handoff the RESULT names, so
        // a test that could only ever get a LiqPay result could not tell a working switch from a page
        // that still assumes one rail.
        public PaymentProvider Provider { get; set; } = PaymentProvider.LiqPay;

        public Task<PagedResult<PaymentDto>> GetPaymentsAsync(TenantId tenantId, PaymentStatus? status, int page, int pageSize, CancellationToken cancellationToken)
            => Task.FromResult(new PagedResult<PaymentDto>([], 0, page, pageSize));

        public Task<OnlineCheckoutResult> GenerateCheckoutAsync(
            TenantId tenantId, Guid clientId, string orderId, long amountKopecks, string description,
            string liqPayCallbackUrl, string monobankWebHookUrl, string returnUrl, string? clientDisplayName,
            CancellationToken cancellationToken)
        {
            LastOrderId = orderId;
            LastDescription = description;
            LastCallbackUrl = liqPayCallbackUrl;
            LastMonobankWebHookUrl = monobankWebHookUrl;
            LastReturnUrl = returnUrl;
            LastClientDisplayName = clientDisplayName;
            return Task.FromResult(Provider == PaymentProvider.Monobank
                ? OnlineCheckoutResult.FromMonobank(new MonobankInvoiceResult("https://pay.mbnk.biz/inv-1", Guid.NewGuid(), "inv-1"))
                : OnlineCheckoutResult.FromLiqPay(new LiqPayCheckoutResult("data", "signature", Guid.NewGuid())));
        }
    }
}
