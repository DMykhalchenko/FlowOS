using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Contact;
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
    // #4337 — fixed so a test can assert WHICH subject the entitlement gate was asked about.
    private static readonly Guid ActorId = Guid.Parse("00000000-0000-0000-0000-000000004337");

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

        cut.WaitForAssertion(() => Assert.Equal(5, cut.FindAll(".ps-grp .lf input.lf-input[name^='connect-']").Count));

        // Monobank by name, and its own group's Connect (#5368): index 0 and the page's first "Connect"
        // were the same control only while Monobank happened to render first.
        await cut.InvokeAsync(() => GroupOf(cut, PaymentProvider.Monobank).QuerySelector("input.lf-input")!.Change("secret-token"));
        await cut.InvokeAsync(() => ConnectButton(cut, PaymentProvider.Monobank).Click());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ps-rows .ps-row")));
        Assert.True(client.ConnectCalled);
    }

    // #5568 — the button used to gate on the COMMITTED (@onchange/blur) value, so it stayed disabled
    // while the person was still typing and only enabled once they clicked elsewhere — a second, separate
    // click was then needed on the now-enabled button. This proves the fix: FlowLineField's OnLiveInput
    // enables the button from the raw per-keystroke value alone. `.Input(...)` fires oninput; unlike the
    // other tests in this file it deliberately never calls `.Change(...)`, so a regression back to gating
    // on the committed value fails this test while every `.Change`-driven test above keeps passing.
    [Fact]
    public void Connect_Monobank_KeyIsAlwaysActive_EmptyShowsTheError_LiveInputAloneConnects()
    {
        var client = new FakePaymentProviderConnectionsClient([]);
        var cut = RenderWith(client);

        cut.WaitForAssertion(() => Assert.False(ConnectButton(cut, PaymentProvider.Monobank).HasAttribute("disabled")));

        ConnectButton(cut, PaymentProvider.Monobank).Click();
        Assert.False(client.ConnectCalled);
        cut.WaitForAssertion(() => Assert.NotNull(GroupOf(cut, PaymentProvider.Monobank).QuerySelector(".lf-msg")));
        Assert.Equal("true", GroupOf(cut, PaymentProvider.Monobank).QuerySelector("input.lf-input")!.GetAttribute("aria-invalid"));

        GroupOf(cut, PaymentProvider.Monobank).QuerySelector("input.lf-input")!.Input("secret-token");
        ConnectButton(cut, PaymentProvider.Monobank).Click();

        cut.WaitForAssertion(() => Assert.True(client.ConnectCalled));
    }

    // #5568 — the two-part credential (PrivatBank Terminal: clid + signing key) must stay disabled until
    // BOTH fields hold live content, not just the first one filled. Covers the SECONDARY-field half of the
    // gate that the Monobank test above (single field) cannot exercise.
    [Fact]
    public void Connect_PrivatBankTerminal_NeedsBothFields_BothEmptyShowsASummary_OneMissingShowsOneError()
    {
        var client = new FakePaymentProviderConnectionsClient([]);
        var cut = RenderWith(client);

        cut.WaitForAssertion(() => Assert.Equal(2, GroupOf(cut, PaymentProvider.PrivatBankTerminal).QuerySelectorAll("input.lf-input").Length));

        ConnectButton(cut, PaymentProvider.PrivatBankTerminal).Click();
        Assert.False(client.ConnectCalled);
        cut.WaitForAssertion(() => Assert.Equal(2, GroupOf(cut, PaymentProvider.PrivatBankTerminal).QuerySelectorAll(".lf-msg").Length));
        Assert.NotNull(GroupOf(cut, PaymentProvider.PrivatBankTerminal).QuerySelector("[data-testid=form-summary]"));

        GroupOf(cut, PaymentProvider.PrivatBankTerminal).QuerySelectorAll("input.lf-input")[0].Input("4444555566"); // clid only
        ConnectButton(cut, PaymentProvider.PrivatBankTerminal).Click();
        Assert.False(client.ConnectCalled);
        cut.WaitForAssertion(() => Assert.Single(GroupOf(cut, PaymentProvider.PrivatBankTerminal).QuerySelectorAll(".lf-msg")));

        GroupOf(cut, PaymentProvider.PrivatBankTerminal).QuerySelectorAll("input.lf-input")[1].Input("sk_live_abc123"); // + signing key
        ConnectButton(cut, PaymentProvider.PrivatBankTerminal).Click();
        cut.WaitForAssertion(() => Assert.True(client.ConnectCalled));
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
        // Selected by the provider its fields are NAMED for, never by the group's position: #5368 reordered
        // the groups, and an index would have silently started driving a different provider's form.
        Assert.Equal(2, GroupOf(cut, PaymentProvider.PrivatBankTerminal).QuerySelectorAll("input.lf-input").Length);
        await cut.InvokeAsync(() => GroupOf(cut, PaymentProvider.PrivatBankTerminal).QuerySelectorAll("input.lf-input")[0].Change("4444555566"));    // clid
        await cut.InvokeAsync(() => GroupOf(cut, PaymentProvider.PrivatBankTerminal).QuerySelectorAll("input.lf-input")[1].Change("sk_live_abc123")); // signing key
        await cut.InvokeAsync(() => ConnectButton(cut, PaymentProvider.PrivatBankTerminal).Click());

        cut.WaitForAssertion(() => Assert.Equal(PaymentProvider.PrivatBankTerminal, client.LastProvider));
        // Both parts survived as the one encoded credential the connection persists.
        var decoded = PrivatBankTerminalCredential.Decode(client.LastCredential!);
        Assert.Equal("4444555566", decoded.Clid);
        Assert.Equal("sk_live_abc123", decoded.SigningKey);
    }

    // #6406 — the monobank terminal needs the platform's integrator id before any charge can be started, so
    // without it the group must not offer a connect form at all (the suite's default flags model that).
    [Fact]
    public void MonobankTerminal_IsAbsent_WhileThePlatformHasNoIntegratorId()
    {
        var cut = RenderWith(new FakePaymentProviderConnectionsClient([]), tenant: TenantId.New());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input.lf-input[name^='connect-PrivatBankTerminal']")));
        Assert.Empty(cut.FindAll("input.lf-input[name^='connect-MonobankTerminal']"));
    }

    // #6427 — once enabled it is an IN-PERSON rail (ruling 2026-09-26): a Free studio gets ONE field, not a
    // lock, it sits after PrivatBank's terminal and before the paid rail. The terminal id is never typed —
    // Connect routes to the dedicated ConnectMonobankTerminalAsync with the bare token, and the id monobank's
    // own terminal/list would have resolved comes back on the connected row.
    [Fact]
    public async Task MonobankTerminal_Enabled_ConnectsWithOnlyTheMerchantTokenField()
    {
        EnableEveryProvider();
        var client = new FakePaymentProviderConnectionsClient([]) { IsPro = false, ResolvedTerminalId = "MT012345" };
        var cut = RenderWith(client, tenant: TenantId.New());

        cut.WaitForAssertion(() => Assert.Equal(
            ["Fiscal receipts", "PrivatBank Terminal", "monobank Terminal", "Online payments"],
            cut.FindAll("section.ps-grp").Select(s => s.GetAttribute("aria-label") ?? string.Empty).ToArray()));

        var fields = GroupOf(cut, PaymentProvider.MonobankTerminal).QuerySelectorAll("input.lf-input");
        Assert.Single(fields);
        Assert.Equal("password", fields[0].GetAttribute("type"));

        await cut.InvokeAsync(() => GroupOf(cut, PaymentProvider.MonobankTerminal).QuerySelector("input.lf-input")!.Change("uXmerchantToken"));
        await cut.InvokeAsync(() => ConnectButton(cut, PaymentProvider.MonobankTerminal).Click());

        cut.WaitForAssertion(() => Assert.True(client.ConnectMonobankTerminalCalled));
        Assert.Equal("uXmerchantToken", client.LastMerchantToken);
        // The connected row shows the terminal id terminal/list resolved — never typed, never the token.
        cut.WaitForAssertion(() => Assert.Contains("MT012345", cut.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("uXmerchantToken", cut.Markup, StringComparison.Ordinal);
    }

    // #6427/DEC-151 point 8 — a token monobank rejects at terminal/list is refused inline, before anything
    // is stored, exactly like a malformed credential used to be caught in the body — except now the refusal
    // comes back from the client call rather than a local VO throw.
    [Fact]
    public async Task MonobankTerminal_TokenRejectedByMonobank_ShowsInlineError_AndConnectsNothing()
    {
        EnableEveryProvider();
        var client = new FakePaymentProviderConnectionsClient([])
        {
            ConnectMonobankTerminalResult = PaymentsAdminResult.Fail("payment.monobank_terminal_token_rejected"),
        };
        var cut = RenderWith(client, tenant: TenantId.New());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input.lf-input[name^='connect-MonobankTerminal']")));
        await cut.InvokeAsync(() => GroupOf(cut, PaymentProvider.MonobankTerminal).QuerySelector("input.lf-input")!.Change("bad-token"));
        await cut.InvokeAsync(() => ConnectButton(cut, PaymentProvider.MonobankTerminal).Click());

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup, StringComparison.Ordinal));
        Assert.Contains("rejected this merchant token", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("payment.monobank_terminal_token_rejected", cut.Markup, StringComparison.Ordinal);
        Assert.True(client.ConnectMonobankTerminalCalled);
        Assert.Empty(cut.FindAll(".ps-rows .ps-row"));
    }

    // #6427 — the connected-state counterpart: the status row is a plain read, never an edit control (that
    // is what Rotate is for), and it shows the id, never the merchant token.
    [Fact]
    public void MonobankTerminalConnected_ShowsTerminalIdStatusRow()
    {
        var connection = new PaymentProviderConnectionDto(
            Guid.NewGuid(), "MonobankTerminal", "Connected", 1,
            null, null, Guid.NewGuid(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, DateTimeOffset.UtcNow, "MT500001");

        EnableEveryProvider();
        var cut = RenderWith(new FakePaymentProviderConnectionsClient([connection]), tenant: TenantId.New());

        cut.WaitForAssertion(() => Assert.Contains("MT500001", cut.Markup, StringComparison.Ordinal));
        Assert.Contains("Terminal ID", cut.Markup, StringComparison.Ordinal);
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

        Assert.Equal(2, GroupOf(cut, PaymentProvider.LiqPay).QuerySelectorAll("input.lf-input").Length);
        await cut.InvokeAsync(() => GroupOf(cut, PaymentProvider.LiqPay).QuerySelectorAll("input.lf-input")[0].Change("sandbox_private_abc"));   // private key
        await cut.InvokeAsync(() => GroupOf(cut, PaymentProvider.LiqPay).QuerySelectorAll("input.lf-input")[1].Change("sandbox_i00000000"));    // public key
        await cut.InvokeAsync(() => ConnectButton(cut, PaymentProvider.LiqPay).Click());

        cut.WaitForAssertion(() => Assert.Equal(PaymentProvider.LiqPay, client.LastProvider));
        var decoded = LiqPayCredential.Decode(client.LastCredential!);
        Assert.Equal("sandbox_private_abc", decoded.PrivateKey);
        Assert.Equal("sandbox_i00000000", decoded.PublicKey);
    }

    // #5568 (review) — a commit must WIN over an earlier keystroke, not just supply a fallback for the
    // absence of one. Live only ever updates from oninput, so a commit that arrives with no accompanying
    // input event (a password manager dispatching only `change`, distinct from a real keystroke) must
    // still take effect: it clears the live mirror so the resolved value falls through to the freshly
    // committed one, rather than serving the stale first-typed value forever.
    [Fact]
    public async Task Connect_Monobank_UsesTheCommittedValue_WhenChangeFollowsAnEarlierInput()
    {
        var client = new FakePaymentProviderConnectionsClient([]);
        var cut = RenderWith(client);

        cut.WaitForAssertion(() => Assert.Equal(5, cut.FindAll(".ps-grp .lf input.lf-input[name^='connect-']").Count));

        var field = GroupOf(cut, PaymentProvider.Monobank).QuerySelector("input.lf-input")!;
        field.Input("typed-then-overwritten");
        field.Change("autofilled-token"); // change-only commit carrying a DIFFERENT value than the last keystroke

        await cut.InvokeAsync(() => ConnectButton(cut, PaymentProvider.Monobank).Click());

        cut.WaitForAssertion(() => Assert.Equal("autofilled-token", client.LastCredential));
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

    // #5568 — same defect, the ROTATE call site (single-secret provider): the confirm button must enable
    // from live per-keystroke input alone, with no `.Change(...)` ever fired.
    [Fact]
    public void Rotate_Monobank_KeyIsAlwaysActive_EmptyShowsTheError_LiveInputAloneRotates()
    {
        var connection = new PaymentProviderConnectionDto(
            Guid.NewGuid(), "Monobank", "Connected", 1,
            null, null, Guid.NewGuid(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null);
        var client = new FakePaymentProviderConnectionsClient([connection]);
        var cut = RenderWith(client);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ps-rows .ps-row")));
        RotateToggleButton(cut, PaymentProvider.Monobank).Click();

        cut.WaitForAssertion(() => Assert.False(RotateConfirmButton(cut, PaymentProvider.Monobank).HasAttribute("disabled")));
        RotateConfirmButton(cut, PaymentProvider.Monobank).Click();
        Assert.False(client.RotateCalled);
        cut.WaitForAssertion(() => Assert.NotNull(ConnectedGroupOf(cut, PaymentProvider.Monobank).QuerySelector(".ps-rotate-editor .lf-msg")));

        ConnectedGroupOf(cut, PaymentProvider.Monobank).QuerySelector(".ps-rotate-editor input.lf-input")!.Input("new-secret-token");
        RotateConfirmButton(cut, PaymentProvider.Monobank).Click();

        cut.WaitForAssertion(() => Assert.True(client.RotateCalled));
    }

    // #5568 — the ROTATE call site's two-part credential (PrivatBank Terminal): both fields must hold live
    // content, mirroring the connect-side secondary-field test above but for the rotate button gate.
    [Fact]
    public void Rotate_PrivatBankTerminal_NeedsBothFields_TheMissingOneShowsItsError()
    {
        var connection = new PaymentProviderConnectionDto(
            Guid.NewGuid(), "PrivatBankTerminal", "Connected", 1,
            null, null, Guid.NewGuid(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null);
        var client = new FakePaymentProviderConnectionsClient([connection]);
        var cut = RenderWith(client);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ps-rows .ps-row")));
        RotateToggleButton(cut, PaymentProvider.PrivatBankTerminal).Click();

        cut.WaitForAssertion(() => Assert.Equal(2, ConnectedGroupOf(cut, PaymentProvider.PrivatBankTerminal).QuerySelectorAll(".ps-rotate-editor input.lf-input").Length));

        ConnectedGroupOf(cut, PaymentProvider.PrivatBankTerminal).QuerySelectorAll(".ps-rotate-editor input.lf-input")[0].Input("4444555566");
        RotateConfirmButton(cut, PaymentProvider.PrivatBankTerminal).Click();
        Assert.False(client.RotateCalled);
        cut.WaitForAssertion(() => Assert.Single(ConnectedGroupOf(cut, PaymentProvider.PrivatBankTerminal).QuerySelectorAll(".ps-rotate-editor .lf-msg")));

        ConnectedGroupOf(cut, PaymentProvider.PrivatBankTerminal).QuerySelectorAll(".ps-rotate-editor input.lf-input")[1].Input("sk_live_abc123");
        RotateConfirmButton(cut, PaymentProvider.PrivatBankTerminal).Click();
        cut.WaitForAssertion(() => Assert.True(client.RotateCalled));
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

    // #5368 — the element holding ONE provider's controls, found by the provider its inputs are named for.
    // The online rails now share a group, so a provider is a `.ps-sub` inside it while the in-person
    // terminal is still a `section.ps-grp` of its own — and neither is at a position a test may rely on.
    // Always re-queried at the point of use, never captured across a render: a Change re-renders the body
    // and a held element's event handler is gone by the time it is clicked.
    private static AngleSharp.Dom.IElement GroupOf(
        IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, PaymentProvider provider)
    {
        var field = cut.Find($"input.lf-input[name^='connect-{provider}']");
        return field.Closest(".ps-sub") ?? field.Closest("section.ps-grp")!;
    }

    private static AngleSharp.Dom.IElement ConnectButton(
        IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, PaymentProvider provider)
        => GroupOf(cut, provider).QuerySelectorAll("button")
            .First(b => b.TextContent.Contains("Connect", StringComparison.Ordinal));

    // #5568 — the CONNECTED-row counterpart to GroupOf: once a provider is connected it no longer renders
    // a `connect-{provider}` field for GroupOf to anchor on, so this locates the group by its own heading
    // instead — the `.ps-sub-head` text for an online provider's sub-block, the section `aria-label` for a
    // non-online provider's own section. Always re-queried at the point of use, same rule as GroupOf.
    private static AngleSharp.Dom.IElement ConnectedGroupOf(
        IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, PaymentProvider provider)
    {
        var label = provider switch
        {
            PaymentProvider.Monobank => "Monobank",
            PaymentProvider.LiqPay => "LiqPay",
            PaymentProvider.PrivatBankTerminal => "PrivatBank Terminal",
            _ => provider.ToString(),
        };
        var sub = cut.FindAll(".ps-sub").FirstOrDefault(s => s.QuerySelector(".ps-sub-head")?.TextContent == label);
        return sub ?? cut.FindAll("section.ps-grp").First(s => s.GetAttribute("aria-label") == label);
    }

    private static AngleSharp.Dom.IElement RotateToggleButton(
        IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, PaymentProvider provider)
        => ConnectedGroupOf(cut, provider).QuerySelectorAll("button.ps-row-action")
            .First(b => b.TextContent.Contains("credential", StringComparison.OrdinalIgnoreCase));

    private static AngleSharp.Dom.IElement RotateConfirmButton(
        IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, PaymentProvider provider)
        => ConnectedGroupOf(cut, provider).QuerySelectorAll(".ps-rotate-editor button")
            .First(b => b.TextContent.Contains("Update", StringComparison.Ordinal));

    // #6406 — overrides the suite default (monobank terminal off, as on a stand with no integrator id).
    private void EnableEveryProvider()
        => Services.AddSingleton<FlowOS.Modules.Payments.Application.Registry.IPaymentProviderRegistry>(
            new FlowOS.Modules.Payments.Application.Registry.PaymentProviderRegistry(new EveryProviderEnabled()));

    private sealed class EveryProviderEnabled : FlowOS.Modules.Payments.Application.Registry.IPaymentFeatureFlags
    {
        public bool IsProviderEnabled(PaymentProvider provider) => true;
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderWith(
        FakePaymentProviderConnectionsClient client, TenantId? tenant = null, FakeStudioSettingsClient? studioSettings = null)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Owner"),
            new Claim("tenant_id", Guid.NewGuid().ToString()),
            new Claim("platform_actor_id", ActorId.ToString()),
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

    // #10997 (board PayProvidersTestMode) — a LiqPay connection in test mode says so; a live one says nothing.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ConnectedLiqPay_ShowsTheTestModeLineOnlyInTestMode(bool testMode)
    {
        var at = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        var connection = new PaymentProviderConnectionDto(
            Guid.NewGuid(), "LiqPay", "Connected", 1,
            null, null, Guid.NewGuid(), at, at, null, null, IsTestMode: testMode);
        EnableEveryProvider();

        var cut = RenderWith(new FakePaymentProviderConnectionsClient([connection]), tenant: new TenantId(Guid.NewGuid()));

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Connected", cut.Markup);
            Assert.Equal(testMode ? 1 : 0, cut.FindAll(".ps-test-mode").Count);
        });
    }

    // #4337 — accepting money online is Pro (owner decision 2026-08-23, #4333). A Free studio's
    // NOT-CONNECTED provider groups keep their header and intro (the capability stays visible) and replace
    // the credential fields + Connect with ONE AssistRow to the plan-comparison page. The masked credential
    // inputs must be ABSENT, not disabled — a dead password field invites pasting a live merchant secret.
    [Fact]
    public void FreeTenant_NoConnections_LocksTheOnlineProviders_NotTheInPersonTerminal()
    {
        // The STUDIO instance (Tenant set) — its upgrade destination is the admin plan page, which only a
        // Host can open. The practitioner instance is a separate test, with a separate destination.
        var cut = RenderWith(new FakePaymentProviderConnectionsClient([]) { IsPro = false }, tenant: new TenantId(Guid.NewGuid()));

        cut.WaitForAssertion(() =>
        {
            // The groups are still there — locked, not absent. THREE `ps-grp` sections since #6957: billing email
            // (#4304), the in-person terminal, and ONE online-rails group (it was FIVE before the booking-payment
            // timing and trial groups moved to «Заняття», and six while each online provider carried its own group
            // and its own lock). None of the first two is gated: a Free studio still runs «Оплата в студії» and
            // still gets its own platform receipt.
            Assert.Equal(3, cut.FindAll("section.ps-grp").Count);
            // Only the ONLINE rails' connect fields must be gone. `.lf input.lf-input` alone would also
            // catch the billing-email field of the ungated #4304 group and pass for the wrong reason.
            Assert.Empty(cut.FindAll(".ps-grp .lf input.lf-input[name^='connect-Monobank']"));
            Assert.Empty(cut.FindAll(".ps-grp .lf input.lf-input[name^='connect-LiqPay']"));

            // ONE lock (#5368), not one per online provider and not three. The entitlement decision is
            // about the RAIL — «accepting money online is Pro» — so Monobank and LiqPay sit behind a single
            // «Розблокувати», and a third online acquirer would not add a third identical row. PrivatBank
            // Terminal is a card handed over at the desk — the «Оплата в студії» the free plan is defined by
            // (owner ruling 2026-08-23 on #4340) — so it is outside the group and keeps its two fields.
            var locks = cut.FindAll("section.ps-grp a.asr");
            Assert.Single(locks);
            Assert.All(locks, a => Assert.Equal("/admin/settings/billing/plans", a.GetAttribute("href")));
            Assert.Equal(2, cut.FindAll(".ps-grp .lf input.lf-input[name^='connect-PrivatBankTerminal']").Count);
            // With the limits flag off there is no counter: the lock is the free plan's only word here.
            Assert.Empty(cut.FindAll("[data-testid=online-quota]"));
        });
    }

    // D52-X66a (#12216, board PayProvidersLimit) — with Release.Platform.ProLimits on, connecting is free, so a studio without Pro meets the
    // connect fields and no lock; beside «Онлайн» it reads the month's online payments against the limit, and below 80 % there is no card.
    [Fact]
    public void LimitsOn_FreeTenant_ConnectsWithoutALock_AndReadsTheCounter_NoCardBelowEighty()
    {
        var client = new FakePaymentProviderConnectionsClient([]) { IsPro = false, Quota = new(20, 12, default, new DateOnly(2027, 1, 1)) };
        var cut = RenderWith(client, tenant: new TenantId(Guid.NewGuid()));

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("12 of 20 this month · without Pro", cut.Find("[data-testid=online-quota]").TextContent);
            Assert.NotEmpty(cut.FindAll(".ps-grp .lf input.lf-input[name^='connect-LiqPay']"));
            Assert.Empty(cut.FindAll("section.ps-grp a.asr"));
            Assert.Empty(cut.FindAll("[data-testid=online-quota-card]"));
        });
    }

    // D52-X66a (board PayProvidersLimit80) — from 80 % one amber card; both its keys lead to «Тариф», where alone the trial starts (D52-X66b item 1).
    [Fact]
    public void LimitsOn_AtEightyPercent_OneNearCard_ThatLeadsToThePlanPage()
    {
        var client = new FakePaymentProviderConnectionsClient([]) { IsPro = false, Quota = new(20, 16, default, new DateOnly(2027, 1, 1)) };
        var cut = RenderWith(client, tenant: new TenantId(Guid.NewGuid()));

        cut.WaitForAssertion(() =>
        {
            var card = cut.Find("[data-testid=online-quota-card]");
            Assert.Contains("ps-quota-card--near", card.ClassName);
            Assert.Equal("16 of 20 online payments used this month", card.QuerySelector(".ps-quota-title")!.TextContent);
            Assert.StartsWith("After 20, until ", card.QuerySelector(".ps-quota-detail")!.TextContent);
            Assert.Contains("already published with prepayment keep taking payments", card.QuerySelector(".ps-quota-detail")!.TextContent);
            var keys = card.QuerySelectorAll("a");
            Assert.Equal(2, keys.Length);
            Assert.All(keys, a => Assert.Equal("/admin/settings/billing/plans", a.GetAttribute("href")));
            Assert.Equal("16", card.QuerySelector("progress")!.GetAttribute("value"));
        });
    }

    // D52-X66a (board PayProvidersLimitReached) — at the limit the card says so and names the day it resets, in the owner's words.
    [Fact]
    public void LimitsOn_AtTheLimit_TheReachedCard_NamesTheDayItResets()
    {
        var before = System.Globalization.CultureInfo.CurrentUICulture;
        var beforeFormat = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("uk");
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("uk");
        try
        {
            var client = new FakePaymentProviderConnectionsClient([]) { IsPro = false, Quota = new(20, 20, default, new DateOnly(2027, 1, 1)) };
            var cut = RenderWith(client, tenant: new TenantId(Guid.NewGuid()));

            cut.WaitForAssertion(() =>
            {
                Assert.Equal("20 з 20 цього місяця · без Pro", cut.Find("[data-testid=online-quota]").TextContent);
                var card = cut.Find("[data-testid=online-quota-card]");
                Assert.Contains("ps-quota-card--reached", card.ClassName);
                Assert.Equal("Ліміт онлайн-оплат цього місяця вичерпано", card.QuerySelector(".ps-quota-title")!.TextContent);
                Assert.Equal("До 1 січня учні платять на місці. Вже опубліковані заняття з передоплатою приймають оплату далі, нові такі — лише з Pro.", card.QuerySelector(".ps-quota-detail")!.TextContent);
                Assert.Equal("Спробувати Pro безкоштовно", card.QuerySelector(".ps-quota-try")!.TextContent);
            });
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = before;
            System.Globalization.CultureInfo.CurrentCulture = beforeFormat;
        }
    }

    // D52-X66b (2) / X66d (3), board PayProvidersLimitReached: payments that went through past the limit (a payer with no way to pay on site) are counted
    // and shown as «понад ліміт: N»; the counter itself stops at the limit.
    [Fact]
    public void LimitsOn_PastTheLimit_TheCounterStopsAtTheLimit_AndSaysByHowMany()
    {
        var before = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("uk");
        try
        {
            var client = new FakePaymentProviderConnectionsClient([]) { IsPro = false, Quota = new(20, 23, default, new DateOnly(2027, 1, 1)) };
            var cut = RenderWith(client, tenant: new TenantId(Guid.NewGuid()));

            cut.WaitForAssertion(() =>
            {
                Assert.Equal("20 з 20 · понад ліміт: 3 · без Pro", cut.Find("[data-testid=online-quota]").TextContent);
                Assert.Equal("20", cut.Find("[data-testid=online-quota-card] progress").GetAttribute("value"));
            });
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = before;
        }
    }

    // A payee with Pro has no limit: no counter and no card, and the rails are open as they always were for Pro.
    [Fact]
    public void LimitsOn_ProTenant_NoCounter_NoCard()
    {
        var client = new FakePaymentProviderConnectionsClient([]) { IsPro = true, Quota = new(null, 0, default, new DateOnly(2027, 1, 1)) };
        var cut = RenderWith(client, tenant: new TenantId(Guid.NewGuid()));

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".ps-grp .lf input.lf-input[name^='connect-LiqPay']"));
            Assert.Empty(cut.FindAll("[data-testid=online-quota]"));
            Assert.Empty(cut.FindAll("[data-testid=online-quota-card]"));
        });
    }

    // #7064 — the paid zone is ONE accordion and the free zone is outside it. The positive half (the online group
    // IS in an open accordion, the terminal and receipt-email groups are NOT) sits in the same run as the
    // absence checks, so a selector that matched nothing cannot pass them.
    [Fact]
    public void OnlineRails_LiveInAnOpenAccordion_TheFreeBlockDoesNot()
    {
        var cut = RenderWith(new FakePaymentProviderConnectionsClient([]) { IsPro = false }, tenant: new TenantId(Guid.NewGuid()));

        cut.WaitForAssertion(() =>
        {
            var accordion = Assert.Single(cut.FindAll(".fac"));
            Assert.Contains("fac-open", accordion.ClassName);
            Assert.Equal("Online payments", accordion.QuerySelector(".fac-label")!.TextContent);
            Assert.NotNull(accordion.QuerySelector("section.ps-grp[aria-label='Online payments'] a.asr"));

            Assert.Null(accordion.QuerySelector("input[name='billing-contact-email']"));
            Assert.Null(accordion.QuerySelector("input[name^='connect-PrivatBankTerminal']"));
            Assert.NotEmpty(cut.FindAll("input[name='billing-contact-email']"));
            Assert.NotEmpty(cut.FindAll("input[name^='connect-PrivatBankTerminal']"));
        });
    }

    // §5b rule 2 — no help caption under a group. The one-way-door warning is a different thing and only renders
    // for a connected online provider on Free, so a disconnected free studio shows no `.ps-intro` at all.
    [Fact]
    public void DisconnectedRails_CarryNoIntroCaptions()
    {
        var cut = RenderWith(new FakePaymentProviderConnectionsClient([]) { IsPro = true }, tenant: new TenantId(Guid.NewGuid()));

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".ps-grp .lf input.lf-input[name^='connect-Monobank']"));
            Assert.Empty(cut.FindAll(".ps-intro"));
        });
    }

    // The control for the test above: the SAME body, same fixture, Pro — the fields come back. Without it a
    // locked assertion passes for any reason the fields could be missing (a failed load, a thrown render).
    [Fact]
    public void ProTenant_NoConnections_RendersCredentialFields_NoLock()
    {
        var cut = RenderWith(new FakePaymentProviderConnectionsClient([]) { IsPro = true });

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(5, cut.FindAll(".ps-grp .lf input.lf-input[name^='connect-']").Count);
            Assert.Empty(cut.FindAll("section.ps-grp a.asr"));
        });
    }

    // A DOWNGRADE must not destroy or trap: a connection made while Pro keeps its status rows, its payout
    // editor and — the one that matters — its Від'єднати. Only the still-unconnected providers lock.
    [Fact]
    public void FreeTenant_AlreadyConnectedProvider_KeepsItsRowsAndDisconnect()
    {
        var connection = new PaymentProviderConnectionDto(
            Guid.NewGuid(), "Monobank", "Connected", 1,
            "IBAN •• 4821", "ФОП Іванов",
            Guid.NewGuid(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null);

        var cut = RenderWith(new FakePaymentProviderConnectionsClient([connection]) { IsPro = false });

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".ps-rows .ps-row"));
            Assert.Contains(cut.FindAll("button"), b => b.TextContent.Contains("Disconnect", StringComparison.Ordinal));
            // LiqPay is still unconnected and online, so it locks. PrivatBank Terminal is not gated at all.
            Assert.Single(cut.FindAll("section.ps-grp a.asr"));
            Assert.Empty(cut.FindAll(".ps-grp .lf input.lf-input[name^='connect-LiqPay']"));
            Assert.Equal(2, cut.FindAll(".ps-grp .lf input.lf-input[name^='connect-PrivatBankTerminal']").Count);
        });
    }

    // #4337 — WHICH subject the gate asks about. `/practitioner/settings` offers this tab only to an
    // INDEPENDENT practitioner, whose subscription lives on the practitioner subject — the same one the
    // «Підписка» tab beside it reads. Asking the tenant would tell a practitioner who is PAYING for Pro to
    // upgrade, and refuse their connect. The studio instance (Tenant set) must still ask about the tenant.
    [Fact]
    public void PractitionerInstance_AsksAboutTheActor_NotTheTenant()
    {
        var client = new FakePaymentProviderConnectionsClient([]);
        var cut = RenderWith(client, tenant: null);

        cut.WaitForAssertion(() =>
        {
            Assert.NotNull(client.LastSubject);
            Assert.True(client.LastSubject!.Value.IsPractitioner);
            Assert.Equal(ActorId, client.LastSubject!.Value.Id);
        });
    }

    [Fact]
    public void StudioInstance_AsksAboutTheTenant()
    {
        var client = new FakePaymentProviderConnectionsClient([]);
        var tenant = new TenantId(Guid.NewGuid());
        var cut = RenderWith(client, tenant: tenant);

        cut.WaitForAssertion(() =>
        {
            Assert.NotNull(client.LastSubject);
            Assert.False(client.LastSubject!.Value.IsPractitioner);
            Assert.Equal(tenant.Value, client.LastSubject!.Value.Id);
        });
    }

    // #5368 — the ORDER is the deliverable, so it is asserted rather than left to the provider enum's
    // ordinals. It reads outward from what the studio already owns to what it would have to pay for:
    // its own receipt address, its own booking rules, the free in-person rail, then the paid online one.
    // Before this the enum decided, and a studio on the free plan opened the tab onto two identical dead
    // locks (Monobank, then LiqPay) with the one thing it could actually connect pushed below them.
    [Fact]
    public void Groups_ReadFromWhatTheStudioOwns_TowardsWhatItWouldPayFor()
    {
        var cut = RenderWith(new FakePaymentProviderConnectionsClient([]) { IsPro = false }, tenant: new TenantId(Guid.NewGuid()));

        cut.WaitForAssertion(() => Assert.Equal(
            ["Fiscal receipts", "PrivatBank Terminal", "Online payments"],
            cut.FindAll("section.ps-grp").Select(s => s.GetAttribute("aria-label") ?? string.Empty).ToArray()));
    }

    // The practitioner instance carries no studio groups (#4545/#4304), so its order is the rails alone —
    // and the terminal still precedes the paid rail.
    [Fact]
    public void PractitionerInstance_KeepsTheRailOrder_WithoutTheStudioGroups()
    {
        var cut = RenderWith(new FakePaymentProviderConnectionsClient([]) { IsPro = false }, tenant: null);

        cut.WaitForAssertion(() => Assert.Equal(
            ["PrivatBank Terminal", "Online payments"],
            cut.FindAll("section.ps-grp").Select(s => s.GetAttribute("aria-label") ?? string.Empty).ToArray()));
    }

    // The locked row must lead somewhere the viewer can actually OPEN, or it is the dead 403 the packaging
    // blueprint forbids: /admin/settings/billing/plans inherits the admin area's Host-only policy, and an
    // independent practitioner holds Teacher.
    [Fact]
    public void FreePractitioner_UpgradeRowPointsAtAReachablePage()
    {
        var cut = RenderWith(new FakePaymentProviderConnectionsClient([]) { IsPro = false }, tenant: null);

        cut.WaitForAssertion(() =>
        {
            // ONE lock since #5368 — the online rails share a group and a single «Розблокувати».
            var lockRow = Assert.Single(cut.FindAll("section.ps-grp a.asr"));
            Assert.Equal("/practitioner/settings/billing/plans", lockRow.GetAttribute("href"));
        });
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

        public Task RenameAsync(TenantId tenantId, string name, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task SetAboutAsync(TenantId tenantId, string? about, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task SetAccentAsync(TenantId tenantId, string? hex, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task SetSocialLinkAsync(TenantId tenantId, SocialNetwork network, string? value, CancellationToken cancellationToken)
            => Task.CompletedTask;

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
        public Task SetCancellationWindowHoursAsync(TenantId tenantId, int hours, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<string?> GetSlugAsync(TenantId tenantId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<string>> GetDisciplinesWelcomedAsync(TenantId tenantId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task SetDisciplinesWelcomedAsync(TenantId tenantId, string actor, IReadOnlyList<string> disciplines, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<string> UploadLogoAsync(TenantId tenantId, string contentType, byte[] bytes, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task SetLogoAsync(TenantId tenantId, string? logoRef, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<StudioSettingsDto> AddGalleryItemAsync(TenantId tenantId, string contentType, Stream stream, long size, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<StudioSettingsDto> RemoveGalleryItemAsync(TenantId tenantId, string itemRef, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task ChangeAddressAsync(TenantId tenantId, string actor, string? streetAddress, string? addressLocality, string? addressNote, double? latitude, double? longitude, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task ChangeDistrictAsync(TenantId tenantId, string actor, string? districtSlug, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<StudioSettingsDto> ReorderGalleryAsync(TenantId tenantId, IReadOnlyList<string> order, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakePaymentProviderConnectionsClient(IReadOnlyList<PaymentProviderConnectionDto> connections) : IPaymentProviderConnectionsClient
    {
        private List<PaymentProviderConnectionDto> _connections = connections.ToList();

        // #4337 — Pro by default so every pre-existing test still exercises the connect controls; the
        // locked-state tests opt out explicitly.
        public bool IsPro { get; set; } = true;

        // D52-X66 (#12216) — null is Release.Platform.ProLimits off, the default every earlier test was written against.
        public FlowOS.Modules.Payments.Application.Quotas.OnlinePaymentQuotaReading? Quota { get; set; }

        public Task<FlowOS.Modules.Payments.Application.Quotas.OnlinePaymentQuotaReading?> GetOnlinePaymentQuotaAsync(PaymentsSubject subject, CancellationToken cancellationToken)
            => Task.FromResult(Quota);

        public PaymentsSubject? LastSubject { get; private set; }

        public Task<bool> IsProAsync(PaymentsSubject subject, CancellationToken ct)
        {
            LastSubject = subject;
            return Task.FromResult(IsPro);
        }

        public bool ConnectCalled { get; private set; }
        public bool RotateCalled { get; private set; }
        public PaymentProvider? LastProvider { get; private set; }
        public string? LastCredential { get; private set; }
        public PaymentsAdminResult DisconnectResult { get; set; } = PaymentsAdminResult.Ok();

        public Task<IReadOnlyList<PaymentProviderConnectionDto>> GetConnectionsAsync(PaymentsSubject subject, CancellationToken ct)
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

        public Task<PaymentsAdminResult> ConnectAsync(PaymentsSubject subject, PaymentProvider provider, string credential, Guid connectedByUserId, CancellationToken ct)
        {
            LastSubject = subject;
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

        public Task<PaymentsAdminResult> RotateAsync(PaymentsSubject subject, PaymentProvider provider, string newCredential, CancellationToken ct)
        {
            RotateCalled = true;
            return Task.FromResult(PaymentsAdminResult.Ok());
        }

        // #6427 — MonobankTerminal's own connect/rotate: the caller supplies only the merchant token, and
        // the id monobank's terminal/list would have returned is configured on the fake rather than typed.
        public bool ConnectMonobankTerminalCalled { get; private set; }
        public string? LastMerchantToken { get; private set; }
        public PaymentsAdminResult ConnectMonobankTerminalResult { get; set; } = PaymentsAdminResult.Ok();
        public string ResolvedTerminalId { get; set; } = "MT500001";

        public Task<PaymentsAdminResult> ConnectMonobankTerminalAsync(PaymentsSubject subject, string merchantToken, Guid connectedByUserId, CancellationToken ct)
        {
            LastSubject = subject;
            ConnectMonobankTerminalCalled = true;
            LastMerchantToken = merchantToken;
            if (ConnectMonobankTerminalResult.Success)
            {
                _connections = _connections
                    .Where(c => c.Provider != PaymentProvider.MonobankTerminal.ToString())
                    .Append(new PaymentProviderConnectionDto(
                        Guid.NewGuid(), PaymentProvider.MonobankTerminal.ToString(), "Connected", 1, null, null,
                        connectedByUserId, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, DateTimeOffset.UtcNow, ResolvedTerminalId))
                    .ToList();
            }
            return Task.FromResult(ConnectMonobankTerminalResult);
        }

        public bool RotateMonobankTerminalCalled { get; private set; }
        public PaymentsAdminResult RotateMonobankTerminalResult { get; set; } = PaymentsAdminResult.Ok();

        public Task<PaymentsAdminResult> RotateMonobankTerminalAsync(PaymentsSubject subject, string merchantToken, CancellationToken ct)
        {
            RotateMonobankTerminalCalled = true;
            LastMerchantToken = merchantToken;
            return Task.FromResult(RotateMonobankTerminalResult);
        }

        public Task<PaymentsAdminResult> UpdatePayoutAsync(PaymentsSubject subject, PaymentProvider provider, string maskedAccountDisplay, string? recipientDisplayName, CancellationToken ct)
            => Task.FromResult(PaymentsAdminResult.Ok());

        public Task<PaymentsAdminResult> DisconnectAsync(PaymentsSubject subject, PaymentProvider provider, CancellationToken ct)
            => Task.FromResult(DisconnectResult);
    }
    // #4545 — the practitioner instance must NOT offer the studio-only controls, and since #6957 neither
    // instance of THIS body offers the two class policies at all: payment-timing and the trial class moved to
    // «Заняття» (SpaceBookingSettingsBody). Asserted on the RENDERED OUTPUT rather than on a flag.
    [Fact]
    public void PractitionerInstance_DoesNotOfferTheStudioOnlyPolicyControls()
    {
        var cut = RenderWith(new FakePaymentProviderConnectionsClient([]));

        // OptionPicker's Name is reserved for future EditContext wiring and never reaches the DOM (its
        // own spec), so the absence check is on each field's own label instead.
        Assert.DoesNotContain("Trial for newcomers", cut.Markup);
        Assert.DoesNotContain("Payment timing", cut.Markup);
    }

    // The control that keeps the absence assertions honest: the studio instance DOES render (its billing-email
    // group is there), and still carries neither class policy — they live in «Заняття» now.
    [Fact]
    public void StudioInstance_NoLongerOffersTheClassPolicyControls_TheyMovedToClasses()
    {
        var cut = RenderWith(new FakePaymentProviderConnectionsClient([]), tenant: TenantId.New());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name='billing-contact-email']")));
        Assert.DoesNotContain("Trial for newcomers", cut.Markup);
        Assert.DoesNotContain("Payment timing", cut.Markup);
    }

}
