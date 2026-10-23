using Microsoft.AspNetCore.Components;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Claims;
using Xunit;

namespace FlowOS.Tests.Component;

// #8354 — «Безпека» by the boards SecurityFull / SecurityStates: ONE list «Способи входу» (a state and one action per
// row), the number and the e-mail changed in sheets over it, «Приватність ›» as its own screen.
public sealed class SecuritySettingsBodyTests : FlowOSTestContext
{
    private IRenderedComponent<SecuritySettingsBody> RenderBody() => Render<SecuritySettingsBody>();

    private static FlowOSUser UserWithPhone(string email = "someone@studio.test", bool confirmed = true)
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For(email), email);
        user.PhoneNumber = "+380501112233";
        user.PhoneNumberConfirmed = confirmed;
        return user;
    }

    private static FlowOSUser UserWithoutPhone(string email = "someone@studio.test")
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For(email), email);
        user.PhoneNumber = null;
        return user;
    }

    private static string[] Titles(IRenderedComponent<SecuritySettingsBody> cut) =>
        [.. cut.FindAll(".sec-methods .asr .asr-title").Select(t => t.TextContent.Trim())];

    private static UserPasskeyInfo APasskey() =>
        new([1, 2, 3], [4], new DateTimeOffset(2026, 10, 2, 0, 0, 0, TimeSpan.Zero), 0, null, false, false, false, [5], [6]);

    private IReadOnlyList<DockKey> DockKeys() =>
        Services.GetRequiredService<ShellDockState>().Current!.Keys!;

    [Fact]
    public void TheMethods_AreOneList_InTheBoardsOrder()
    {
        _fakePasskeys = [APasskey()];
        WireUp(UserWithPhone(), [], "Google", "Facebook");
        Services.AddScoped<FlowOS.Web.Telegram.IPlatformTelegramVerificationClient>(
            _ => new AvailablePhoneVerificationClient(hasActiveBinding: true));

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(["Phone", "Passkey", "Telegram", "Google", "Facebook", "E-mail and password"], Titles(cut).Where(t => t != "Add a passkey").ToArray());
            Assert.Empty(cut.FindAll(".flow-panel"));
            Assert.Equal("Ways to sign in", cut.Find(".sec-methods h2.sec-h").TextContent.Trim());
        });
    }

    [Fact]
    public void ThePhoneRule_IsTheLineUnderTheList()
    {
        WireUp(UserWithPhone(), []);

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal(
            "The phone is the account key: it can be changed, not removed. The other ways can be removed.",
            cut.Find(".sec-methods .sec-rule").TextContent.Trim()));
    }

    [Fact]
    public void WhileLoading_ShowsLoadingLine_NoRows()
    {
        WireUp(user: null, logins: null);

        var cut = RenderBody();

        Assert.Single(cut.FindAll(".sec-methods .sec-loading"));
        Assert.Empty(cut.FindAll(".sec-methods .asr"));
    }

    [Fact]
    public void PhoneRow_ReadsBackTheKeyMasked_AndNeverRemoves()
    {
        WireUp(UserWithPhone(), []);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var row = cut.FindAll(".sec-methods .asr")[0];
            Assert.Equal("+380 50 ••• 22 33 · key", row.QuerySelector(".asr-detail")!.TextContent.Trim());
            Assert.Equal("Change", row.QuerySelector(".sec-phone-toggle")!.TextContent.Trim());
            Assert.Empty(row.QuerySelectorAll("form"));                       // a key is changed, never removed
            Assert.Empty(row.QuerySelectorAll(".sec-phone-unconfirmed"));
        });
    }

    [Fact]
    public void PhoneRow_WithNoNumber_SaysNotAdded_AndOffersAdd()
    {
        WireUp(UserWithoutPhone(), []);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var row = cut.FindAll(".sec-methods .asr")[0];
            Assert.Equal("not added", row.QuerySelector(".asr-detail")!.TextContent.Trim());
            Assert.Equal("Add", row.QuerySelector(".sec-phone-toggle")!.TextContent.Trim());
        });
    }

    [Fact]
    public void PhoneRow_UnconfirmedNumber_CarriesTheNotConfirmedBadge()
    {
        WireUp(UserWithPhone(confirmed: false), []);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
            Assert.Equal("not confirmed", cut.Find(".sec-methods .sec-phone-unconfirmed").TextContent.Trim()));
    }

    [Fact]
    public void ChangingTheNumber_IsASheet_WhoseDockIsCancelAndSendCode()
    {
        WireUp(UserWithPhone(), []);

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sec-phone-toggle")));
        Assert.Empty(cut.FindAll("input[name='NewPhoneNumber']"));            // not drawn until asked for

        cut.Find(".sec-phone-toggle").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll("form[action='/account/change-phone-number'] input[name='NewPhoneNumber']"));
            Assert.Equal("New number", cut.Find(".spc-title").TextContent.Trim());
            Assert.Equal(["Cancel", "Send code"], DockKeys().Select(k => k.Label));
        });
    }

    [Fact]
    public void TheNumberSheet_AsksForThePassword_OnlyOfAnAccountThatHasOne()
    {
        WireUp(UserWithPhone(), []);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sec-phone-toggle")));
        cut.Find(".sec-phone-toggle").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name='CurrentPassword']")));
    }

    [Fact]
    public void TheNumberSheet_AsksForNoPassword_WhenTheAccountHasNone()
    {
        WireUp(UserWithPhone(), [], userStore: new NoPasswordUserStore());
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sec-phone-toggle")));
        cut.Find(".sec-phone-toggle").Click();
        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll("input[name='NewPhoneNumber']"));
            Assert.Empty(cut.FindAll("input[name='CurrentPassword']"));
        });
    }

    // #5408/DEC-126 — the redirect back from «Надіслати код» carries phase=code: the sheet is on its second step already.
    [Fact]
    public void TheNumberSheet_OpensOnTheCodeStep_WhenTheRedirectCarriesPhaseCode()
    {
        WireUp(UserWithPhone(), []);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/settings?active=security&phase=code&phone=%2B380501112233");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll("form[action='/account/change-phone-number/confirm'] input[name='Code']"));
            Assert.Empty(cut.FindAll("input[name='NewPhoneNumber']"));
            Assert.Equal(["Cancel", "Confirm"], DockKeys().Select(k => k.Label));
        });
    }

    [Fact]
    public void TheNumberSheet_OpensOnAPhoneError_SoTheMessageShowsNextToTheField()
    {
        WireUp(UserWithPhone(), []);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/settings?active=security&error=phone_number_invalid");

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name='NewPhoneNumber']")));
    }

    [Fact]
    public void CancelOnTheNumberSheet_ClosesIt()
    {
        WireUp(UserWithPhone(), []);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sec-phone-toggle")));
        cut.Find(".sec-phone-toggle").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name='NewPhoneNumber']")));

        cut.InvokeAsync(() => DockKeys()[0].OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("input[name='NewPhoneNumber']")));
    }

    [Fact]
    public void TelegramRow_WithABinding_OffersDisconnect_AndClickReleasesIt()
    {
        WireUp(UserWithPhone(), [], userStore: new PhoneCapableUserStore());
        var client = new AvailablePhoneVerificationClient(hasActiveBinding: true);
        Services.AddScoped<FlowOS.Web.Telegram.IPlatformTelegramVerificationClient>(_ => client);

        var cut = RenderBody();
        cut.WaitForAssertion(() =>
        {
            Assert.Equal("sign-in codes", cut.FindAll(".sec-methods .asr")[1].QuerySelector(".asr-detail")!.TextContent.Trim());
            Assert.Contains("sec-act--danger", cut.Find(".sec-telegram-disconnect").GetAttribute("class"));
        });

        cut.Find(".sec-telegram-disconnect").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.True(client.DisconnectCalled);
            Assert.Empty(cut.FindAll(".sec-telegram-disconnect"));
            Assert.Single(cut.FindAll(".sec-telegram-connect"));               // the row stays, now «not connected»
        });
    }

    [Fact]
    public void TelegramRow_WithoutABinding_OffersConnect()
    {
        WireUp(UserWithPhone(), []);
        Services.AddScoped<FlowOS.Web.Telegram.IPlatformTelegramVerificationClient>(
            _ => new AvailablePhoneVerificationClient(hasActiveBinding: false));

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".sec-telegram-disconnect"));
            Assert.Equal("Connect", cut.Find(".sec-telegram-connect").TextContent.Trim());
        });
    }

    // DEC-101/ADR-0005 — a stand with no platform bot shows nothing rather than a dead link.
    [Fact]
    public void TelegramRow_IsAbsent_WhenNoBotIsConfiguredAndNothingIsBound()
    {
        WireUp(UserWithPhone(), []);

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sec-methods .asr")));
        Assert.DoesNotContain("Telegram", Titles(cut));
    }

    [Fact]
    public void Providers_LinkedOneUnlinks_ConfiguredOneLinks_AndNeitherIsAFormInsideAFlowPanel()
    {
        WireUp(UserWithPhone(), [new UserLoginInfo("Google", "g-123", "Google")], "Google", "Facebook");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var unlink = cut.Find("form[action=\"/account/unlink-google\"] button.sec-act");
            Assert.Contains("sec-act--danger", unlink.GetAttribute("class"));
            Assert.Equal("Remove", unlink.TextContent.Trim());
            Assert.Equal("Add", cut.Find("form[action=\"/account/link-facebook\"] button.sec-act").TextContent.Trim());
            Assert.Empty(cut.FindAll(".flow-panel"));
        });
    }

    [Fact]
    public void Providers_ReadTheirState_AsADetailLine()
    {
        WireUp(UserWithPhone(), [new UserLoginInfo("Google", "g-123", "Google")], "Google", "Facebook");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("connected", RowDetail(cut, "Google"));
            Assert.Equal("not connected", RowDetail(cut, "Facebook"));
        });
    }

    [Fact]
    public void AnUnconfiguredProvider_ReadsUnavailable_AndOffersNoAction()
    {
        WireUp(UserWithPhone(), [], "Google");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("unavailable right now", RowDetail(cut, "Facebook"));
            Assert.Empty(cut.FindAll("form[action=\"/account/link-facebook\"]"));
            Assert.Empty(cut.FindAll("form[action=\"/account/unlink-facebook\"]"));
            Assert.NotEmpty(cut.FindAll("form[action=\"/account/link-google\"]"));
        });
    }

    // #3842 — a linked provider stays unlinkable after its scheme is removed from this installation.
    [Fact]
    public void ALinkedProvider_StaysUnlinkable_AfterItsSchemeIsRemoved()
    {
        WireUp(UserWithPhone(), [new UserLoginInfo("Google", "g-123", "Google")]);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll("form[action=\"/account/unlink-google\"] button.sec-act"));
            Assert.Equal("connected", RowDetail(cut, "Google"));
        });
    }

    [Fact]
    public void Passkey_RowPerKey_RemovesByNativePost_AndAnotherCanBeAdded()
    {
        _fakePasskeys = [APasskey()];
        WireUp(UserWithPhone(), []);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Remove", cut.Find("form[action='/account/passkey/remove'] button.sec-act--danger").TextContent.Trim());
            Assert.Single(cut.FindAll("[data-passkey='register']"));
        });
    }

    // #7147 — with no passkey registered the row says so and offers the add control, hidden until the browser has WebAuthn.
    [Fact]
    public void Passkey_WithNone_SaysNotAdded_AndOffersAHiddenAdd()
    {
        _fakePasskeys = [];
        WireUp(UserWithPhone(), []);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("not added", RowDetail(cut, "Passkey"));
            Assert.True(cut.Find("[data-passkey='register']").HasAttribute("hidden"));
        });
    }

    [Fact]
    public void WhenPasskeysAreUnsupported_TheRowIsAbsent_AndTheRestKeepsItsOrder()
    {
        _fakePasskeys = null;
        WireUp(UserWithPhone(), [], "Google");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("Passkey", Titles(cut));
            Assert.Empty(cut.FindAll("[data-passkey]"));
            Assert.Equal(["Phone", "Google", "Facebook", "E-mail and password"], Titles(cut));
        });
    }

    [Fact]
    public void EmailRow_ReadsTheAddress_AndChangeOpensTheSheet()
    {
        WireUp(UserWithPhone(), []);

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Equal("someone@studio.test", RowDetail(cut, "E-mail and password")));
        Assert.Empty(cut.FindAll("input[name='Email']"));

        cut.Find(".sec-email-toggle").Click();

        cut.WaitForAssertion(() =>
        {
            // «New e-mail» starts empty: a field with the current address in it and «Save» posts the address back unchanged.
            Assert.True(string.IsNullOrEmpty(cut.Find("form[action='/account/change-email'] input[name='Email']").GetAttribute("value")));
            Assert.Single(cut.FindAll("form[action='/account/change-email'] input[name='CurrentPassword']"));
            Assert.Equal(["Cancel", "Save"], DockKeys().Select(k => k.Label));
        });
    }

    [Fact]
    public void EmailSheet_UnconfirmedAddress_SaysSo_AndOffersTheResend()
    {
        var user = UserWithPhone("unconfirmed@studio.test");
        user.EmailConfirmed = false;
        WireUp(user, []);

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sec-email-unconfirmed")));
        cut.Find(".sec-email-toggle").Click();

        cut.WaitForAssertion(() =>
        {
            // The button's form="…" must name the form that exists, or it submits nothing and looks exactly like a working one.
            var form = cut.Find("form[action='/account/resend-confirmation']");
            var button = cut.Find(".sec-link[type='submit']");
            Assert.Equal(form.GetAttribute("id"), button.GetAttribute("form"));
        });
    }

    [Fact]
    public void EmailSheet_ConfirmedAddress_OffersNoResend()
    {
        var user = UserWithPhone("confirmed@studio.test");
        user.EmailConfirmed = true;
        WireUp(user, []);

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sec-email-toggle")));
        Assert.Empty(cut.FindAll(".sec-email-unconfirmed"));
        cut.Find(".sec-email-toggle").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll("input[name='Email']"));
            Assert.Empty(cut.FindAll("form[action='/account/resend-confirmation']"));
        });
    }

    // Owner 2026-10-23: an account with no password cannot change its e-mail until the Telegram-code confirmation exists —
    // the sheet says so, offers no field it would not accept, and «Save» is off.
    [Fact]
    public void EmailSheet_OfAnAccountWithNoPassword_SaysWhy_AndSavesNothing()
    {
        WireUp(UserWithPhone(), [], userStore: new NoPasswordUserStore());

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sec-email-toggle")));
        cut.Find(".sec-email-toggle").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll("form[action='/account/change-email']"));
            Assert.Equal(
                "Set a password first or confirm through Telegram — coming soon.",
                cut.Find(".sec-why").TextContent.Trim());
            Assert.False(DockKeys()[1].Enabled);
        });
    }

    [Fact]
    public void PasswordForm_CarriesAHiddenCurrentPasswordField_WhenTheAccountHasNone()
    {
        WireUp(UserWithPhone(), [], userStore: new NoPasswordUserStore());
        Services.GetRequiredService<NavigationManager>().NavigateTo("/settings?active=security&ok=password");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var input = cut.Find("form[action='/account/change-password'] input[name='CurrentPassword']");
            Assert.Equal("hidden", input.GetAttribute("type"));
        });
    }

    [Fact]
    public void PasswordSubmit_IsTheRowActionKey_NotAPrimaryButton()
    {
        WireUp(UserWithPhone(), []);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/settings?active=security&ok=password");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var submit = cut.Find("form.sec-pw button[type='submit']");
            Assert.Contains("sec-edit", submit.GetAttribute("class"));
            Assert.DoesNotContain("flow-button-primary", submit.GetAttribute("class"));
        });
    }

    // #8354 — «Приватність» is a screen of its own now: a row that links to it, and no accordion that holds it.
    [Fact]
    public void Privacy_IsARowThatLinksToItsOwnScreen_NotAnAccordion()
    {
        WireUp(UserWithPhone(), []);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var row = cut.Find(".sec-privacy a.asr");
            Assert.Equal("/settings?active=privacy", row.GetAttribute("href"));
            Assert.Equal("cookies, a copy of your data, deletion", row.QuerySelector(".asr-detail")!.TextContent.Trim());
            Assert.Equal(["Password"], cut.FindAll("button.fac-head").Select(b => b.TextContent.Replace("+", "").Replace("−", "").Trim()));
        });
    }

    [Fact]
    public void WithNoDeepLink_ThePasswordAccordionIsCollapsed_AndAPasswordRedirectOpensIt()
    {
        WireUp(UserWithPhone(), []);
        var closed = RenderBody();
        closed.WaitForAssertion(() => Assert.False(IsExpanded(closed, "Password")));

        Services.GetRequiredService<NavigationManager>().NavigateTo("/settings?active=security&ok=password");
        var open = RenderBody();

        open.WaitForAssertion(() => Assert.True(IsExpanded(open, "Password")));
    }


    // The dock key submits the sheet's OWN form: the id it names must be the id of the form that is on screen, or the key
    // looks pressed and posts nothing.
    [Fact]
    public void TheDockConfirmKey_SubmitsTheForm_ThatIsOnScreen()
    {
        WireUp(UserWithPhone(), []);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sec-phone-toggle")));
        cut.Find(".sec-phone-toggle").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("form[action='/account/change-phone-number']")));
        var formId = cut.Find("form[action='/account/change-phone-number']").GetAttribute("id");

        cut.InvokeAsync(() => DockKeys()[1].OnClick.InvokeAsync());

        cut.WaitForAssertion(() =>
            Assert.Contains(JSInterop.Invocations, i => i.Identifier == "flowosSubmitForm" && formId!.Equals(i.Arguments[0]?.ToString(), StringComparison.Ordinal)));
    }

    [Fact]
    public void TheEmailDockSaveKey_SubmitsTheEmailForm()
    {
        WireUp(UserWithPhone(), []);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sec-email-toggle")));
        cut.Find(".sec-email-toggle").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("form[action='/account/change-email']")));
        var formId = cut.Find("form[action='/account/change-email']").GetAttribute("id");

        cut.InvokeAsync(() => DockKeys()[1].OnClick.InvokeAsync());

        cut.WaitForAssertion(() =>
            Assert.Contains(JSInterop.Invocations, i => i.Identifier == "flowosSubmitForm" && formId!.Equals(i.Arguments[0]?.ToString(), StringComparison.Ordinal)));
    }

    // A failed e-mail change comes back to the sheet it was made in, with the message drawn IN the sheet (the list is under its scrim).
    [Theory]
    [InlineData("password_incorrect")]
    [InlineData("email_taken")]
    [InlineData("email_unchanged")]
    public void AFailedEmailChange_ReopensTheEmailSheet_WithTheMessageInIt(string error)
    {
        WireUp(UserWithPhone(), []);
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/settings?active=security&error={error}");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll("form[action='/account/change-email']"));
            Assert.Single(cut.FindAll(".flow-inline-message-error"));
            Assert.NotNull(cut.Find(".sec .flow-inline-message-error"));      // inside the sheet, not on the list behind it
        });
    }

    [Fact]
    public void AFailedPhoneChange_DrawsTheMessageInTheSheet_NotBehindIt()
    {
        WireUp(UserWithPhone(), []);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/settings?active=security&error=phone_number_invalid");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll("input[name='NewPhoneNumber']"));
            Assert.Single(cut.FindAll(".flow-inline-message-error"));
            Assert.NotNull(cut.Find(".spc .flow-inline-message-error"));
        });
    }

    // The sheet is drawn only once the account's data is in, or it would ask for no password for an account that has one.
    [Fact]
    public void TheNumberSheet_ForAnAccountWithAPassword_NeverRendersWithoutThePasswordField()
    {
        WireUp(UserWithPhone(), []);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/settings?active=security&error=phone_password_incorrect");

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name='CurrentPassword']")));
    }

    // Cancelling a sheet the redirect opened takes the redirect's state out of the address, or a reload opens it again.
    [Fact]
    public void CancellingTheCodeStep_TakesPhaseOutOfTheAddress()
    {
        WireUp(UserWithPhone(), []);
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/settings?active=security&phase=code&phone=%2B380501112233");
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name='Code']")));

        cut.InvokeAsync(() => DockKeys()[0].OnClick.InvokeAsync());

        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("phase=", nav.Uri);
            Assert.DoesNotContain("phone=", nav.Uri);
            Assert.Contains("active=security", nav.Uri);
            Assert.Empty(cut.FindAll("input[name='Code']"));
        });
    }

    private static string RowDetail(IRenderedComponent<SecuritySettingsBody> cut, string title) =>
        cut.FindAll(".sec-methods .asr")
            .First(r => r.QuerySelector(".asr-title")!.TextContent.Trim() == title)
            .QuerySelector(".asr-detail")!.TextContent.Trim();

    private static bool IsExpanded(IRenderedComponent<SecuritySettingsBody> cut, string label) =>
        cut.FindAll("button.fac-head").First(b => b.TextContent.Contains(label)).GetAttribute("aria-expanded") == "true";

    private sealed class AvailablePhoneVerificationClient(bool hasActiveBinding = false)
        : FlowOS.Web.Telegram.IPlatformTelegramVerificationClient
    {
        public bool IsAvailable => true;
        public bool DisconnectCalled { get; private set; }

        public Task<FlowOS.Web.Telegram.PlatformPhoneVerificationInvite> IssueAsync(
            FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(new FlowOS.Web.Telegram.PlatformPhoneVerificationInvite("https://t.me/bot?start=x"));

        public Task<bool> HasActiveBindingAsync(
            FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(hasActiveBinding && !DisconnectCalled);

        public Task<bool> DisconnectAsync(
            FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, CancellationToken cancellationToken)
        {
            DisconnectCalled = true;
            return Task.FromResult(hasActiveBinding);
        }
    }

    // #7116 — null = the store cannot hold a passkey at all (UserManager throws NotSupportedException, the
    // _passkeysSupported=false branch); a list = a passkey-capable store holding exactly those rows.
    private IList<UserPasskeyInfo>? _fakePasskeys;

    private void WireUp(
        FlowOSUser? user,
        IList<UserLoginInfo>? logins,
        params string[] configuredProviders)
        => WireUp(user, logins, configuredProviders, userStore: null);

    private void WireUp(
        FlowOSUser? user,
        IList<UserLoginInfo>? logins,
        IUserStore<FlowOSUser>? userStore = null)
        => WireUp(user, logins, [], userStore);

    private void WireUp(
        FlowOSUser? user,
        IList<UserLoginInfo>? logins,
        string[] configuredProviders,
        IUserStore<FlowOSUser>? userStore)
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "Someone"), new Claim(FlowClaimTypes.PhoneConfirmed, "true")], "test"));
        var authState = Task.FromResult(new AuthenticationState(principal));
        Services.AddSingleton<AuthenticationStateProvider>(new FixedAuthStateProvider(authState));
        Services.AddSingleton<UserManager<FlowOSUser>>(new FakeUserManager(user, logins, userStore ?? new NullUserStore(), _fakePasskeys));
        Services.AddSingleton<IAuthenticationSchemeProvider>(
            new FakeAuthenticationSchemeProvider(configuredProviders));
    }

    // #4718 — the phone-number row now calls UserManager.SetPhoneNumberAsync directly (no HTTP redirect to
    // net an IdentityResult failure into). Needs a store that actually implements IUserPhoneNumberStore,
    // unlike NullUserStore below (which throws NotSupportedException-by-omission via UserManager's own
    // SupportsUserPhoneNumber gate) — that gate is exactly what would silently swallow this row's write if
    // the fake didn't support it.
    private sealed class PhoneCapableUserStore : IUserStore<FlowOSUser>, IUserPasswordStore<FlowOSUser>, IUserPhoneNumberStore<FlowOSUser>
    {
        public string? SavedPhoneNumber { get; private set; }

        public Task SetPasswordHashAsync(FlowOSUser user, string? passwordHash, CancellationToken ct) => Task.CompletedTask;
        public Task<string?> GetPasswordHashAsync(FlowOSUser user, CancellationToken ct) => Task.FromResult<string?>("hash");
        public Task<bool> HasPasswordAsync(FlowOSUser user, CancellationToken ct) => Task.FromResult(true);

        public Task SetPhoneNumberAsync(FlowOSUser user, string? phoneNumber, CancellationToken ct)
        {
            SavedPhoneNumber = phoneNumber;
            return Task.CompletedTask;
        }
        public Task<string?> GetPhoneNumberAsync(FlowOSUser user, CancellationToken ct) => Task.FromResult(SavedPhoneNumber);
        public Task<bool> GetPhoneNumberConfirmedAsync(FlowOSUser user, CancellationToken ct) => Task.FromResult(false);
        public Task SetPhoneNumberConfirmedAsync(FlowOSUser user, bool confirmed, CancellationToken ct) => Task.CompletedTask;

        public void Dispose() { }
        public Task<string> GetUserIdAsync(FlowOSUser user, CancellationToken ct) => Task.FromResult(user.Id.ToString());
        // UserManager.SetPhoneNumberAsync -> UpdateUserAsync -> UpdateNormalizedUserNameAsync reads/writes
        // these on every call, not just on an explicit rename — a store that throws here fails EVERY write,
        // not only a username change. NullUserStore's throw-by-default was safe only because no test ever
        // reached UpdateAsync's internals; this store does, since #4718 made phone number a real write.
        public Task<string?> GetUserNameAsync(FlowOSUser user, CancellationToken ct) => Task.FromResult<string?>(user.Email);
        public Task SetUserNameAsync(FlowOSUser user, string? userName, CancellationToken ct) => Task.CompletedTask;
        public Task<string?> GetNormalizedUserNameAsync(FlowOSUser user, CancellationToken ct) => Task.FromResult<string?>(user.Email?.ToUpperInvariant());
        public Task SetNormalizedUserNameAsync(FlowOSUser user, string? normalizedName, CancellationToken ct) => Task.CompletedTask;
        public Task<IdentityResult> CreateAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> UpdateAsync(FlowOSUser user, CancellationToken ct) => Task.FromResult(IdentityResult.Success);
        public Task<IdentityResult> DeleteAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<FlowOSUser?> FindByIdAsync(string userId, CancellationToken ct) => throw new NotSupportedException();
        public Task<FlowOSUser?> FindByNameAsync(string normalizedUserName, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FixedAuthStateProvider(Task<AuthenticationState> state) : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => state;
    }

    // Minimal UserManager double — GetUserAsync/GetLoginsAsync are answered from the ctor values so the
    // store is never touched.
    private sealed class FakeUserManager(FlowOSUser? user, IList<UserLoginInfo>? logins, IUserStore<FlowOSUser> store, IList<UserPasskeyInfo>? passkeys)
        : UserManager<FlowOSUser>(store, null!, null!, [], [], null!, null!, null!, null!)
    {
        public override Task<IList<UserPasskeyInfo>> GetPasskeysAsync(FlowOSUser u)
            => passkeys is null ? throw new NotSupportedException() : Task.FromResult(passkeys);

        public override Task<FlowOSUser?> GetUserAsync(ClaimsPrincipal principal) => Task.FromResult(user);

        public override Task<IList<UserLoginInfo>> GetLoginsAsync(FlowOSUser u)
            => Task.FromResult(logins ?? []);
    }

    // #2649 — the body now asks HasPasswordAsync (a social-signup user has no password, and must be offered
    // "set" rather than "change"). Identity routes that through IUserPasswordStore, so a store that does not
    // implement it throws. The fake stands in for a real store; it has to be able to answer the question.
    private sealed class NullUserStore : IUserStore<FlowOSUser>, IUserPasswordStore<FlowOSUser>
    {
        public Task SetPasswordHashAsync(FlowOSUser user, string? passwordHash, CancellationToken ct) => Task.CompletedTask;
        public Task<string?> GetPasswordHashAsync(FlowOSUser user, CancellationToken ct) => Task.FromResult<string?>("hash");
        public Task<bool> HasPasswordAsync(FlowOSUser user, CancellationToken ct) => Task.FromResult(true);

        public void Dispose() { }
        public Task<string> GetUserIdAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<string?> GetUserNameAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task SetUserNameAsync(FlowOSUser user, string? userName, CancellationToken ct) => throw new NotSupportedException();
        public Task<string?> GetNormalizedUserNameAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task SetNormalizedUserNameAsync(FlowOSUser user, string? normalizedName, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> CreateAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> UpdateAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> DeleteAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<FlowOSUser?> FindByIdAsync(string userId, CancellationToken ct) => throw new NotSupportedException();
        public Task<FlowOSUser?> FindByNameAsync(string normalizedUserName, CancellationToken ct) => throw new NotSupportedException();
    }

    // #5138 — the other side of NullUserStore's HasPasswordAsync=true: a social-signup account with no
    // password to change, the branch SecuritySettingsBody.razor's hidden CurrentPassword input exists for.
    private sealed class NoPasswordUserStore : IUserStore<FlowOSUser>, IUserPasswordStore<FlowOSUser>
    {
        public Task SetPasswordHashAsync(FlowOSUser user, string? passwordHash, CancellationToken ct) => Task.CompletedTask;
        public Task<string?> GetPasswordHashAsync(FlowOSUser user, CancellationToken ct) => Task.FromResult<string?>(null);
        public Task<bool> HasPasswordAsync(FlowOSUser user, CancellationToken ct) => Task.FromResult(false);

        public void Dispose() { }
        public Task<string> GetUserIdAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<string?> GetUserNameAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task SetUserNameAsync(FlowOSUser user, string? userName, CancellationToken ct) => throw new NotSupportedException();
        public Task<string?> GetNormalizedUserNameAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task SetNormalizedUserNameAsync(FlowOSUser user, string? normalizedName, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> CreateAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> UpdateAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> DeleteAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<FlowOSUser?> FindByIdAsync(string userId, CancellationToken ct) => throw new NotSupportedException();
        public Task<FlowOSUser?> FindByNameAsync(string normalizedUserName, CancellationToken ct) => throw new NotSupportedException();
    }

    // #5153 — the gate owes an explanation, and it shipped without one: every category dimmed, the dock locked, and nothing on
    // screen saying those were one fact. #8354 — board SecurityStates: ONE line and its action beside it.
    [Fact]
    public void WhileTheKeyGateHolds_TheSurfaceSaysWhat_AndOffersToAddTheNumber()
    {
        WireUp(UserWithoutPhone("held@studio.test"), []);
        Services.GetRequiredService<ShellGateState>().SetHardGate(true, "security");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Add a phone number — it is the key to your account", cut.Find(".sec-gate .sec-gate-t").TextContent.Trim());
            Assert.Equal("Add number ›", cut.Find(".sec-gate .sec-gate-act").TextContent.Trim());
        });

        cut.Find(".sec-gate-act").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name='NewPhoneNumber']")));
    }

    // The board draws only the no-number state; a number that is stored but not confirmed gets the same sentence with «Confirm».
    [Fact]
    public void WhileTheKeyGateHolds_AnUnconfirmedNumber_IsToldToConfirm()
    {
        WireUp(UserWithPhone(confirmed: false), []);
        Services.GetRequiredService<ShellGateState>().SetHardGate(true, "security");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
            Assert.Equal("Confirm number ›", cut.Find(".sec-gate .sec-gate-act").TextContent.Trim()));
    }

    // The control, and it is the half that matters more here: a banner that shows ALWAYS would pass the test above while
    // telling every person who ever opens their own settings that the product is locked.
    [Fact]
    public void WithNoGateHolding_TheSurfaceSaysNothingAboutBeingLocked()
    {
        WireUp(UserWithPhone(), []);

        var cut = RenderBody();

        Assert.Empty(cut.FindAll(".sec-gate"));
    }

    // The gate can also be held by the DISCIPLINES gate, which is satisfied elsewhere entirely.
    [Fact]
    public void WhileANonKeyGateHolds_ThisSurfaceStaysQuiet()
    {
        WireUp(UserWithPhone(), []);
        Services.GetRequiredService<ShellGateState>().SetHardGate(true, "disciplines");

        var cut = RenderBody();

        Assert.Empty(cut.FindAll(".sec-gate"));
    }
}
