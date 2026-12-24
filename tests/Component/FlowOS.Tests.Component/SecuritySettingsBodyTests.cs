using Microsoft.AspNetCore.Components;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Student;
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
        {
            Assert.Equal("not confirmed", cut.Find(".sec-methods .sec-phone-unconfirmed").TextContent.Trim());
            Assert.Equal("Confirm", cut.Find(".sec-phone-toggle").TextContent.Trim());   // board row variant: «Підтвердити»
        });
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
        Services.GetRequiredService<NavigationManager>().NavigateTo("/settings?active=security&phase=code");

        // #11917 — the number the code went to rides the sealed cookie of the send, never the address.
        var http = CodeStepCookieHttp.For(Services, FlowOS.Web.Account.CodeStepPhoneCookie.PhoneChange, "+380501112233");
        AttachRequest(http);
        var cut = Render<SecuritySettingsBody>();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("+380501112233", cut.Find(".spc-why").TextContent, StringComparison.Ordinal);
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
            Assert.Equal("connected", cut.FindAll(".sec-methods .asr")[1].QuerySelector(".asr-detail")!.TextContent.Trim());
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

    // DEC-295 item 1 (#7538) — Telegram is a way to sign in and the last one is not removed: the refusal is said in the status line, the row stays connected.
    [Fact]
    public void TelegramRow_WhenItIsTheOnlyWay_RefusesTheDisconnect_AndSaysSo()
    {
        WireUp(UserWithPhone(), [], userStore: new PhoneCapableUserStore());
        var client = new AvailablePhoneVerificationClient(hasActiveBinding: true, refuseDisconnectWith: "sign_in.last_way");
        Services.AddScoped<FlowOS.Web.Telegram.IPlatformTelegramVerificationClient>(_ => client);

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sec-telegram-disconnect")));

        cut.Find(".sec-telegram-disconnect").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Cannot remove — this is your only way to sign in.", cut.Find(".flow-inline-message-error").TextContent, StringComparison.Ordinal);
            Assert.Single(cut.FindAll(".sec-telegram-disconnect"));
            Assert.Empty(cut.FindAll(".sec-telegram-connect"));
        });
    }

    // DEC-432 / D52-X63j, board SecurityTelegramKey — an account born by its Telegram id: that row is «основний» with no action, and the rule
    // under the list says why. The twin above (a phone-keyed account) keeps «Відключити».
    [Fact]
    public void TelegramRow_OnAnAccountKeyedByTelegram_IsThePrimaryWay_WithNoDisconnect()
    {
        var user = FlowOSUser.CreateTelegramKeyedUser(7_120_400_001);
        user.PhoneNumber = "+380501112233";
        user.PhoneNumberConfirmed = true;
        WireUp(user, [], userStore: new PhoneCapableUserStore());
        Services.AddScoped<FlowOS.Web.Telegram.IPlatformTelegramVerificationClient>(
            _ => new AvailablePhoneVerificationClient(hasActiveBinding: true));

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("primary", cut.Find(".sec-primary-way").TextContent.Trim());
            Assert.Empty(cut.FindAll(".sec-telegram-disconnect"));
            Assert.StartsWith("The primary way is the one the account was created with", cut.Find(".sec-rule").TextContent.Trim(), StringComparison.Ordinal);
        });
    }

    // D52-X63k — an account created with Google: the Google row is «основний» and offers no «Прибрати»; Facebook beside it still does.
    [Fact]
    public void GoogleRow_OnAnAccountCreatedWithGoogle_IsThePrimaryWay_WithNoRemove()
    {
        var user = FlowOSUser.CreateEmailKeyedUser("born@flowos.test", signedUpWith: FlowOS.Modules.Platform.Domain.Identity.SignInWay.Google);
        WireUp(user, [new UserLoginInfo("Google", "g-1", "Google"), new UserLoginInfo("Facebook", "f-1", "Facebook")], "Google", "Facebook");
        Services.AddScoped<FlowOS.Web.Telegram.IPlatformTelegramVerificationClient>(
            _ => new AvailablePhoneVerificationClient(hasActiveBinding: false));

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".sec-primary-way"));
            Assert.Empty(cut.FindAll("form[action='/account/unlink-google']"));
            Assert.Single(cut.FindAll("form[action='/account/unlink-facebook']"));
            Assert.StartsWith("The primary way is the one the account was created with", cut.Find(".sec-rule").TextContent.Trim(), StringComparison.Ordinal);
        });
    }

    // D52-X63k — an old account with an e-mail and a password: «основний» on «E-mail і пароль», whose «Змінити» stays (the door to the password).
    [Fact]
    public void EmailRow_OnAnOldAccountWithEmailAndPassword_IsThePrimaryWay_AndKeepsItsChange()
    {
        var user = FlowOSUser.CreateEmailKeyedUser("old@flowos.test");
        WireUp(user, [], userStore: new PhoneCapableUserStore());
        Services.AddScoped<FlowOS.Web.Telegram.IPlatformTelegramVerificationClient>(
            _ => new AvailablePhoneVerificationClient(hasActiveBinding: false));

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var badge = Assert.Single(cut.FindAll(".sec-primary-way"));
            Assert.NotNull(badge.Closest(".asr")!.QuerySelector(".sec-email-toggle"));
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

    // #11449 L5: the keys read oldest first, the order they were added; two added at the same moment fall back to their credential id.
    [Fact]
    public void Passkeys_ListOldestFirst_ThenByCredentialId()
    {
        static UserPasskeyInfo Key(byte id, int day) =>
            new([id], [4], new DateTimeOffset(2026, 10, day, 0, 0, 0, TimeSpan.Zero), 0, null, false, false, false, [5], [6]);
        _fakePasskeys = [Key(9, 1), Key(1, 3), Key(5, 1)];
        WireUp(UserWithPhone(), []);

        var cut = RenderBody();

        string[] expected = [.. new byte[] { 5, 9, 1 }.Select(id => System.Buffers.Text.Base64Url.EncodeToString([id]))];
        cut.WaitForAssertion(() => Assert.Equal(
            expected,
            cut.FindAll("form[action='/account/passkey/remove'] input[name='CredentialId']").Select(i => i.GetAttribute("value")!).ToArray()));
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
        Assert.Empty(cut.FindAll(".sec-email-nopassword"));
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

    // Owner 2026-10-23, DEC-378 (#8379): an account with no password confirms an e-mail change by a code in SMS to its confirmed
    // number — the same address form without the password field, and «Save» on.
    [Fact]
    public void EmailSheet_OfAnAccountWithNoPassword_AndAConfirmedNumber_AsksNoPassword_AndSendsACode()
    {
        WireUp(UserWithPhone(), [], userStore: new NoPasswordUserStore());

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sec-email-toggle")));
        cut.Find(".sec-email-toggle").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll("form[action='/account/change-email']"));
            Assert.Empty(cut.FindAll("input[name='CurrentPassword']"));
            Assert.Equal(
                "There is no password — a code in SMS goes to the number of the account.",
                cut.Find(".sec-why").TextContent.Trim());
            Assert.True(DockKeys()[1].Enabled);
        });
    }

    // DEC-432 ruling B (#12166), board SecurityTelegramKeyEmailAdd — a Telegram-keyed account with no password and no address: «Додати» opens the
    // address alone, with no password field, no SMS line and no «Задати пароль ›», and the dock sends a code.
    [Fact]
    public void EmailSheet_OfATelegramKeyedAccountWithNoAddress_AsksForTheAddressAlone_AndSendsACode()
    {
        WireUp(FlowOSUser.CreateTelegramKeyedUser(7_120_400_011), [], userStore: new NoPasswordUserStore());

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Equal("not added", RowDetail(cut, "E-mail and password")));
        cut.Find(".sec-email-toggle").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll("form.sec-email-add[action='/account/change-email'] input[name='Email']"));
            Assert.Empty(cut.FindAll("input[name='CurrentPassword']"));
            Assert.Empty(cut.FindAll(".sec-password-entry"));
            Assert.Equal(
                "Letters will come to this address. To sign in with it, set a password once it is confirmed.",
                cut.Find(".sec-why").TextContent.Trim());
            Assert.Contains("We will send a confirmation code to this address.", cut.Find("form.sec-email-add").TextContent, StringComparison.Ordinal);
            Assert.Equal(["Cancel", "Send code"], DockKeys().Select(k => k.Label));
            Assert.True(DockKeys()[1].Enabled);
        });
    }

    // Board SecurityTelegramKeyEmailCode — the redirect back carries phase=email-letter-code and the sealed address: «Код із листа», «надіслали на …»,
    // the code posts to the confirm door, and another letter is asked for through its own form.
    [Fact]
    public void EmailSheet_OpensOnTheLetterCodeStep_NamingTheAddressFromTheSealedCookie()
    {
        WireUp(FlowOSUser.CreateTelegramKeyedUser(7_120_400_012), [], userStore: new NoPasswordUserStore());
        Services.GetRequiredService<NavigationManager>().NavigateTo("/settings?active=security&phase=email-letter-code");
        var http = CodeStepCookieHttp.ForLetter(Services, "tg-added@flowos.test", new DateTimeOffset(2026, 12, 5, 9, 0, 0, TimeSpan.Zero));

        AttachRequest(http);
        var cut = Render<SecuritySettingsBody>();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Code from the letter", cut.Find(".sec-title").TextContent.Trim());
            Assert.Equal("sent to tg-added@flowos.test", cut.Find(".sec-email-letter-code .sec-why").TextContent.Trim());
            Assert.Single(cut.FindAll("form[action='/account/change-email/confirm'] input[name='Code']"));
            Assert.Single(cut.FindAll("form[action='/account/change-email/resend-code']"));
            Assert.Single(cut.FindAll("[data-testid='phone-code-resend']"));
            Assert.Equal(["Cancel", "Confirm"], DockKeys().Select(k => k.Label));
        });
    }

    // The control of the test above: without the sealed address there is nothing to name, so the sheet is back on its address step.
    [Fact]
    public void EmailSheet_OnTheLetterCodePhase_WithNoSealedAddress_FallsBackToTheAddressStep()
    {
        WireUp(FlowOSUser.CreateTelegramKeyedUser(7_120_400_013), [], userStore: new NoPasswordUserStore());
        Services.GetRequiredService<NavigationManager>().NavigateTo("/settings?active=security&phase=email-letter-code");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll("form.sec-email-add input[name='Email']"));
            Assert.Empty(cut.FindAll("input[name='Code']"));
        });
    }

    // Board SecurityTelegramKeyEmailAdded — the address is confirmed and there is no password: the row says so, and «Змінити» opens the ordinary
    // sheet (with «Задати пароль ›»), not the add-by-letter one, because a confirmed address is replaced only behind the SMS code or a password.
    [Fact]
    public void EmailRow_OfATelegramKeyedAccountWithAConfirmedAddressAndNoPassword_SaysNoPasswordIsSet()
    {
        var user = FlowOSUser.CreateTelegramKeyedUser(7_120_400_014);
        user.Email = "tg-added@flowos.test";
        user.EmailConfirmed = true;
        WireUp(user, [], userStore: new NoPasswordUserStore());

        var cut = RenderBody();
        // Two lines (owner 05.12, layer 6): the address alone, so a long one ends in «…», and the note under it.
        cut.WaitForAssertion(() =>
        {
            var detail = Row(cut, "E-mail and password").QuerySelector(".asr-detail")!;
            Assert.Equal("tg-added@flowos.test", detail.QuerySelector(".sec-email-address")!.TextContent.Trim());
            Assert.Equal("no password set", detail.QuerySelector(".sec-email-nopassword")!.TextContent.Trim());
        });
        cut.Find(".sec-email-toggle").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll("form.sec-email-add"));
            Assert.Single(cut.FindAll(".sec-password-entry"));
        });
    }

    // The control of the test above: with no confirmed number there is nothing to confirm with, so the sheet offers no field it would
    // not accept and «Save» is off.
    [Fact]
    public void EmailSheet_OfAnAccountWithNoPassword_AndNoConfirmedNumber_SaysWhy_AndSavesNothing()
    {
        WireUp(UserWithPhone(confirmed: false), [], userStore: new NoPasswordUserStore());

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sec-email-toggle")));
        cut.Find(".sec-email-toggle").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll("form[action='/account/change-email']"));
            Assert.Equal(
                "Set a password or confirm your number first — then a code in SMS confirms the change.",
                cut.Find(".sec-why").TextContent.Trim());
            Assert.False(DockKeys()[1].Enabled);
        });
    }

    // Board SecurityFull, row variants: the password is reached from the e-mail sheet — «Задати пароль ›» / «Змінити пароль ›».
    [Fact]
    public void TheEmailSheet_OffersTheLinkRowToThePasswordSheet_AndItOpensIt()
    {
        WireUp(UserWithPhone(), []);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sec-email-toggle")));
        cut.Find(".sec-email-toggle").Click();
        cut.WaitForAssertion(() => Assert.Equal("Change password", cut.Find(".sec-password-entry").TextContent.Replace("›", "").Trim()));

        cut.Find(".sec-password-entry").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll("form[action='/account/change-email']"));                       // one sheet closes, the other opens
            Assert.Equal("Change password", cut.Find(".sps-title").TextContent.Trim());
            Assert.Single(cut.FindAll("form[action='/account/change-password'] input[name='CurrentPassword'][type='password']"));
            Assert.Single(cut.FindAll("input[name='NewPassword']"));
            Assert.Single(cut.FindAll("input[name='ConfirmPassword']"));
            Assert.Equal(["Cancel", "Save"], DockKeys().Select(k => k.Label));
        });
    }

    // «Задати пароль» for an account with no password: no «current» field, only the hidden key the form-data mapper needs.
    [Fact]
    public void ThePasswordSheet_OfAnAccountWithNoPassword_SetsOne_WithAHiddenCurrentPasswordField()
    {
        WireUp(UserWithPhone(), [], userStore: new NoPasswordUserStore());
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sec-email-toggle")));
        cut.Find(".sec-email-toggle").Click();
        cut.WaitForAssertion(() => Assert.Equal("Set a password", cut.Find(".sec-password-entry").TextContent.Replace("›", "").Trim()));

        cut.Find(".sec-password-entry").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Set a password", cut.Find(".sps-title").TextContent.Trim());
            var input = cut.Find("form[action='/account/change-password'] input[name='CurrentPassword']");
            Assert.Equal("hidden", input.GetAttribute("type"));
            Assert.Equal("at least 10 characters", cut.Find(".sps-form .lf-hint").TextContent.Trim());
        });
    }

    [Fact]
    public void ThePasswordDockSaveKey_SubmitsThePasswordForm()
    {
        WireUp(UserWithPhone(), []);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sec-email-toggle")));
        cut.Find(".sec-email-toggle").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sec-password-entry")));
        cut.Find(".sec-password-entry").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("form[action='/account/change-password']")));
        var formId = cut.Find("form[action='/account/change-password']").GetAttribute("id");

        cut.InvokeAsync(() => DockKeys()[1].OnClick.InvokeAsync());

        cut.WaitForAssertion(() =>
            Assert.Contains(JSInterop.Invocations, i => i.Identifier == "flowosSubmitForm" && formId!.Equals(i.Arguments[0]?.ToString(), StringComparison.Ordinal)));
    }

    // A failed password change comes back to its sheet with the reason drawn in it. A code no row recognises is Identity's own
    // refusal (free text in error=): said in the product's words, never echoed.
    [Theory]
    [InlineData("password_mismatch", "The passwords do not match.")]
    [InlineData("Passwords%20must%20have%20at%20least%20one%20digit", "The password was not changed.")]
    public void AFailedPasswordChange_ReopensThePasswordSheet_WithTheReasonInIt(string error, string message)
    {
        WireUp(UserWithPhone(), []);
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/settings?active=security&error={error}");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll("form[action='/account/change-password']"));
            Assert.Contains(message, cut.Find(".sps .flow-inline-message-error").TextContent);
            Assert.DoesNotContain("digit", cut.Find(".sps .flow-inline-message-error").TextContent.Replace("with a digit", string.Empty));
        });
    }

    [Fact]
    public void ASuccessfulPasswordChange_ShowsTheStatusOnTheList_AndNoSheet()
    {
        WireUp(UserWithPhone(), []);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/settings?active=security&ok=password");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll("form[action='/account/change-password']"));
            Assert.NotEmpty(cut.FindAll(".flow-inline-message-success"));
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
            Assert.Empty(cut.FindAll("button.fac-head"));      // no accordion is left on this screen
        });
    }

    // #7626, board SecurityNotMe: the letter's key asks before anything is signed out; the one dock key submits the sign-out form.
    [Fact]
    public void TheNotMeKeyOfTheLetter_OpensTheQuestion_AndTheSignOutIsOneFormItPosts()
    {
        WireUp(UserWithPhone(), []);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/settings?active=security&not-me=1");

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal("Was it not you?", cut.Find(".snm-title").TextContent));
        Assert.Equal("/account/sign-out-others", cut.Find("#sec-not-me").GetAttribute("action"));
        Assert.Equal(["Sign out the others"], DockKeys().Select(k => k.Label));
    }

    [Fact]
    public void ClosingTheQuestion_TakesItOutOfTheAddress()
    {
        WireUp(UserWithPhone(), []);
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/settings?active=security&not-me=1");
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".snm-title")));

        cut.Find(".fsh-scrim").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".snm-title")));
        Assert.DoesNotContain("not-me", nav.Uri);
    }

    private static string RowDetail(IRenderedComponent<SecuritySettingsBody> cut, string title) =>
        Row(cut, title).QuerySelector(".asr-detail")!.TextContent.Trim();

    private static AngleSharp.Dom.IElement Row(IRenderedComponent<SecuritySettingsBody> cut, string title) =>
        cut.FindAll(".sec-methods .asr").First(r => r.QuerySelector(".asr-title")!.TextContent.Trim() == title);

    private sealed class AvailablePhoneVerificationClient(bool hasActiveBinding = false, string? refuseDisconnectWith = null)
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
            if (refuseDisconnectWith is not null)
                throw new InvalidOperationException(refuseDisconnectWith);

            DisconnectCalled = true;
            return Task.FromResult(hasActiveBinding);
        }
    }

    // #7116 — null = the store cannot hold a passkey at all (UserManager throws NotSupportedException, the
    // _passkeysSupported=false branch); a list = a passkey-capable store holding exactly those rows.
    private IList<UserPasskeyInfo>? _fakePasskeys;

    // DEC-391 — boards SecurityFull / SecurityFullShareOff: a «Показувати викладачам» switch under the phone and under the e-mail.
    [Fact]
    public void WithoutAStudentProfile_NoSharingSwitchIsDrawn()
    {
        WireUp(UserWithPhone(), []);

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sec-methods .asr")));
        Assert.Empty(cut.FindAll(".sec-share"));
    }

    [Fact]
    public void WithAProfile_ThePhoneAndTheEmailEachGetASwitch_OnByDefault()
    {
        WireUp(UserWithPhone(), []);
        var sharing = new FakeContactSharing(new ContactSharingDto(true, true, true));
        Services.AddSingleton<IContactSharingClient>(sharing);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var rows = cut.FindAll(".sec-share");
            Assert.Equal(2, rows.Count);
            Assert.All(rows, r => Assert.Equal("true", r.QuerySelector("button[role=switch]")!.GetAttribute("aria-checked")));
            Assert.Equal(["Phone", "Email"], rows.Select(r => r.GetAttribute("data-channel")!).ToArray());
            Assert.All(rows, r => Assert.Equal("Teachers can see it", r.QuerySelector(".sec-share-title")!.TextContent.Trim()));
            Assert.All(rows, r => Assert.Equal("Teachers", r.GetAttribute("data-audience")));
        });
    }

    // D52-X7b (boards SecurityFull, SecurityFullShareOff): behind the spaces flag a channel has TWO switches, «Бачать викладачі» and «Бачать простори» — one for both audiences showed «on» while teachers could not see the contact.
    [Fact]
    public void WithTheSpaceFlagOn_EachChannelHasTwoSwitches_OneForTeachersAndOneForSpaces_EachWhereItIs()
    {
        WireUp(UserWithPhone(), []);
        Services.AddSingleton<IContactSharingClient>(new FakeContactSharing(new ContactSharingDto(true, false, false, PhoneWithSpaces: true, EmailWithSpaces: false, SpacesSwitches: true)));

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var rows = cut.FindAll(".sec-share");
            Assert.Equal(4, rows.Count);
            Assert.Equal(["Phone/Teachers", "Phone/Spaces", "Email/Teachers", "Email/Spaces"], rows.Select(r => r.GetAttribute("data-channel") + "/" + r.GetAttribute("data-audience")).ToArray());
            Assert.Equal(["Teachers can see it", "Spaces can see it", "Teachers can see it", "Spaces can see it"], rows.Select(r => r.QuerySelector(".sec-share-title")!.TextContent.Trim()).ToArray());
            Assert.Equal(["false", "true", "false", "false"], rows.Select(r => r.QuerySelector("button[role=switch]")!.GetAttribute("aria-checked")!).ToArray());
        });
    }

    [Fact]
    public void TheSpacesSwitch_WritesTheSpacesAudience_AndLeavesTheTeachersSwitchAlone()
    {
        WireUp(UserWithPhone(), []);
        var sharing = new FakeContactSharing(new ContactSharingDto(true, false, false, PhoneWithSpaces: true, EmailWithSpaces: false, SpacesSwitches: true));
        Services.AddSingleton<IContactSharingClient>(sharing);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Equal(4, cut.FindAll(".sec-share").Count));

        cut.Find(".sec-share[data-channel=Phone][data-audience=Spaces] button[role=switch]").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal((TeacherContactDisclosureKind.Phone, FlowOS.Modules.Relationships.Domain.ValueObjects.ContactAudience.Spaces, false), Assert.Single(sharing.Writes));
            Assert.Equal("false", cut.Find(".sec-share[data-channel=Phone][data-audience=Spaces] button[role=switch]").GetAttribute("aria-checked"));
            Assert.Equal("false", cut.Find(".sec-share[data-channel=Phone][data-audience=Teachers] button[role=switch]").GetAttribute("aria-checked"));
        });
    }

    [Fact]
    public void AChannelTheAccountLacks_ShowsNoSwitch()
    {
        var user = UserWithoutPhone();
        user.Email = "someone@studio.test";
        WireUp(user, []);
        Services.AddSingleton<IContactSharingClient>(new FakeContactSharing(new ContactSharingDto(true, true, true)));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal(["Email"], cut.FindAll(".sec-share").Select(r => r.GetAttribute("data-channel")!).ToArray()));
    }

    [Fact]
    public void ClickingTheSwitch_StoresTheOppositeChoiceForThatChannel_AndReadsItBack()
    {
        WireUp(UserWithPhone(), []);
        var sharing = new FakeContactSharing(new ContactSharingDto(true, true, true));
        Services.AddSingleton<IContactSharingClient>(sharing);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".sec-share").Count));

        cut.Find(".sec-share[data-channel=Phone] button[role=switch]").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal((TeacherContactDisclosureKind.Phone, FlowOS.Modules.Relationships.Domain.ValueObjects.ContactAudience.Teachers, false), Assert.Single(sharing.Writes));
            Assert.Equal("false", cut.Find(".sec-share[data-channel=Phone] button[role=switch]").GetAttribute("aria-checked"));
            Assert.Equal("true", cut.Find(".sec-share[data-channel=Email] button[role=switch]").GetAttribute("aria-checked"));
        });
    }

    [Fact]
    public void ARefusedWrite_KeepsTheSwitchWhereItWas_AndSaysSo()
    {
        WireUp(UserWithPhone(), []);
        Services.AddSingleton<IContactSharingClient>(new FakeContactSharing(new ContactSharingDto(true, true, true)) { Refuse = true });
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".sec-share").Count));

        cut.Find(".sec-share[data-channel=Phone] button[role=switch]").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".flow-inline-message-error"));
            Assert.Equal("true", cut.Find(".sec-share[data-channel=Phone] button[role=switch]").GetAttribute("aria-checked"));
        });
    }

    private sealed class FakeContactSharing(ContactSharingDto state) : IContactSharingClient
    {
        public bool Refuse { get; init; }
        public List<(TeacherContactDisclosureKind Channel, FlowOS.Modules.Relationships.Domain.ValueObjects.ContactAudience Audience, bool Shared)> Writes { get; } = [];
        private ContactSharingDto _state = state;

        public Task<ContactSharingDto> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken) => Task.FromResult(_state);

        public Task SetAsync(PlatformActorId actorId, TeacherContactDisclosureKind channel, FlowOS.Modules.Relationships.Domain.ValueObjects.ContactAudience audience, bool shared, CancellationToken cancellationToken)
        {
            if (Refuse) throw new InvalidOperationException("student.profile_not_found");
            Writes.Add((channel, audience, shared));
            var spaces = audience == FlowOS.Modules.Relationships.Domain.ValueObjects.ContactAudience.Spaces;
            _state = (channel, spaces) switch
            {
                (TeacherContactDisclosureKind.Phone, false) => _state with { Phone = shared },
                (TeacherContactDisclosureKind.Phone, true) => _state with { PhoneWithSpaces = shared },
                (_, false) => _state with { Email = shared },
                _ => _state with { EmailWithSpaces = shared },
            };
            return Task.CompletedTask;
        }
    }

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

    [Fact]
    public void OtherDevices_PostsToSignOutOthers()
    {
        WireUp(UserWithPhone(), []);

        var cut = RenderBody();

        var form = cut.Find(".sec-others form");
        Assert.Equal("post", form.GetAttribute("method"));
        Assert.Equal("/account/sign-out-others", form.GetAttribute("action"));
        Assert.Equal("submit", form.QuerySelector("button")!.GetAttribute("type"));
    }
}
