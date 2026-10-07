using Microsoft.AspNetCore.Components;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Claims;
using Xunit;

namespace FlowOS.Tests.Component;

// #2182 — the linked-account provider rows ride the shared AssistRow row-law (component-canon §6a):
// icon avatar · provider title · linked-state detail · native link/unlink POST form as the trailing
// action. No chevron-nav rows, no .flow-panel card.
public sealed class SecuritySettingsBodyTests : FlowOSTestContext
{
    // #7054 — a visit with no deep-link lands with both accordions expanded, so the shared helper is a plain
    // render; the deep-link tests at the bottom assert the other half (only the target accordion opens).
    private IRenderedComponent<SecuritySettingsBody> RenderBody() => Render<SecuritySettingsBody>();

    [Fact]
    public void RendersProviderRows_AsAssistRows_WithLinkUnlinkTrailingForms()
    {
        // Google linked, Facebook not — and both providers configured on this installation.
        WireUp(
            FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"),
            [new UserLoginInfo("Google", "g-123", "Google")],
            "Google", "Facebook");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            // Two provider rows on the AssistRow row-law — no chevron-nav, no boxed panel card.
            Assert.Equal(2, cut.FindAll(".sec-list .asr").Count);
            Assert.Empty(cut.FindAll(".flow-panel"));
            Assert.Empty(cut.FindAll(".asr-chev"));   // each chevron is replaced by a trailing form

            // Google is linked → its trailing action is the unlink POST in danger tone.
            var unlink = cut.Find("form[action=\"/account/unlink-google\"] button.sec-edit");
            Assert.Contains("sec-edit--danger", unlink.GetAttribute("class"));

            // Facebook is not linked → its trailing action is the (neutral) link POST.
            Assert.Single(cut.FindAll("form[action=\"/account/link-facebook\"] button.sec-edit"));
        });
    }

    [Fact]
    public void WhileLoading_ShowsLoadingLine_NoRows()
    {
        // GetUserAsync returns null → logins stay null → loading state, no rows.
        WireUp(user: null, logins: null);

        var cut = RenderBody();

        Assert.Single(cut.FindAll(".sec-loading"));
        Assert.Empty(cut.FindAll(".sec-list .asr"));
    }

    // #3842 — an unconfigured provider was still rendered as a live "Link Google" button. Clicking it
    // reached Results.Challenge for a scheme nobody registered, which throws: HTTP 500, empty body, blank
    // page. Configuration is what decides whether the door exists, so the row must ask.
    [Fact]
    public void UnconfiguredProvider_OffersNoLinkButton_AndReadsAsUnavailable()
    {
        // Neither scheme registered — exactly staging's state (Auth:Social:* unset).
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), []);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            // The rows stay — a vanished row reads as "no such feature" — but no link door is offered.
            Assert.Equal(2, cut.FindAll(".sec-list .asr").Count);
            Assert.Empty(cut.FindAll("form[action=\"/account/link-google\"]"));
            Assert.Empty(cut.FindAll("form[action=\"/account/link-facebook\"]"));
            Assert.DoesNotContain("Link Google", cut.Markup);
            Assert.DoesNotContain("Link Facebook", cut.Markup);

            // And it says so rather than sitting silently blank. Read the row's own state badge (#7147 —
            // it used to be a detail line) — the section header is "Linked accounts", so a substring
            // search over the whole markup would pass on the header alone and assert nothing.
            Assert.Equal(
                ["Unavailable", "Unavailable"],
                cut.FindAll(".sec-providers .sec-provider-state").Select(e => e.TextContent.Trim()));
        });
    }

    [Fact]
    public void OneConfiguredProvider_OffersOnlyThatLinkButton()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), [], "Google");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll("form[action=\"/account/link-google\"]"));
            Assert.Empty(cut.FindAll("form[action=\"/account/link-facebook\"]"));

            // Google connectable, Facebook absent from the deployment — in row order.
            Assert.Equal(
                ["Not linked", "Unavailable"],
                cut.FindAll(".sec-providers .sec-provider-state").Select(e => e.TextContent.Trim()));
        });
    }

    // Linked outranks unavailable. Pulling the credentials must not strand a binding the user already made:
    // unlinking removes a stored row and never talks to the provider, so it cannot fail for a missing scheme.
    [Fact]
    public void LinkedProvider_StaysUnlinkable_AfterItsCredentialsAreRemoved()
    {
        WireUp(
            FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"),
            [new UserLoginInfo("Google", "g-123", "Google")]);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll("form[action=\"/account/unlink-google\"] button.sec-edit"));
            Assert.Equal(
                ["Linked", "Unavailable"],
                cut.FindAll(".sec-providers .sec-provider-state").Select(e => e.TextContent.Trim()));
        });
    }

    // #4718 — the canon violation itself: three native `<form method="post">` + submit-button rows on a
    // surface whose page canon (#2132) ratified "no dock, each row saves itself inline." Two of the three
    // (Display name, Phone number) are fixed here to instant-apply, matching StudioSettingsBody (#2648);
    // Password stays native POST for a stated technical reason (SignInManager.RefreshSignInAsync's
    // auth-cookie write), not because "it was always the pattern" — see the component spec.
    [Fact]
    public void RemainingRows_HaveNoNativeFormOrSaveButton_WherePlainDataWrites()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), []);
        // #7147 — the password accordion is collapsed by default; the deep-link opens it so its form renders.
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/settings?active=security&ok=password");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            // #5323 — the display-name door was deleted outright (dead: instant-apply since #4718, no
            // caller). update-phone-number is untouched but has been unreachable since Phone went
            // read-only (#5138) — a disabled field fires no change event, so nothing posts to it either.
            Assert.Empty(cut.FindAll("form[action='/account/update-phone-number']"));
            // The field still renders — just disabled, with no submit control of its own.
            Assert.Single(cut.FindAll("input[name='PhoneNumber']"));
        });

        // The rows that stay native-POST, each for the SAME stated reason rather than by analogy: the write
        // bumps the Identity SecurityStamp, so RefreshSignInAsync must re-issue the auth cookie, which a
        // circuit cannot do past the handshake. Password since #4718, Email since #5015.
        Assert.Single(cut.FindAll("form[action='/account/change-password']"));
        Assert.Single(cut.FindAll("form[action='/account/change-email']"));
    }

    // #5015 — the row that did not exist. A host registered with a mistyped address and neither she nor
    // anyone else could correct it; the letter went, correctly, to an address she does not read.
    [Fact]
    public void EmailRow_RendersTheAccountsAddress_AsANativePostRow()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), []);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var field = cut.Find("form[action='/account/change-email'] input[name='Email']");
            Assert.Equal("someone@studio.test", field.GetAttribute("value"));
        });

        // #5378 — the submit step is revealed by the header-row «Змінити» trigger, not rendered up front:
        // it used to sit directly under the password field, reading as that field's own button rather than
        // Email's. A row you cannot submit AT ALL is the defect #5015 was filed to fix, one layer up — this
        // asserts the reveal makes it reachable, not that it renders unconditionally.
        cut.Find(".sec-email-toggle").Click();

        cut.WaitForAssertion(() =>
        {
            // :not([form]) excludes the resend note's button, which also renders as a type='submit'
            // descendant of this form but owns a DIFFERENT one (form="resend-confirmation") explicitly —
            // an unqualified selector would count it as this form's own and pass even if the real submit
            // button were missing.
            Assert.Single(cut.FindAll("form[action='/account/change-email'] button[type='submit']:not([form])"));
        });
    }

    // The visible half of the re-authentication gate found in review. The endpoint refuses without it
    // regardless, but a form that does not ASK for the password turns that refusal into a dead button —
    // the person presses «Підтвердити» and is told their password is wrong, having been asked for none.
    [Fact]
    public void EmailRow_AsksForTheCurrentPassword_WhenTheAccountHasOne()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), [],
            userStore: new PhoneCapableUserStore());

        var cut = RenderBody();

        // #5378 — the password step is gated behind the same reveal as the submit button above.
        cut.Find(".sec-email-toggle").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(
                "form[action='/account/change-email'] input[name='CurrentPassword']"));
            // The positive half in the same run: the row it guards is present, so a passing assertion
            // above cannot be a selector that matched nothing in a form that never rendered.
            Assert.Single(cut.FindAll("form[action='/account/change-email'] input[name='Email']"));
        });
    }

    // #5138, caught in review by Zenbook — asserted by RENDER, not by the handler: ASP.NET Core's Blazor
    // form-data mapper requires the CurrentPassword key present in the POST body regardless of C#-level
    // nullability or defaults on ChangePasswordRequest, so the fact that must hold is about the markup
    // this component emits, not about AccountEndpoints.HandleAddPassword's own binding. Before this, the
    // branch existed only as an inline comment a future reader could delete as dead-looking markup —
    // omitting the field entirely (what rendered before #5138) 400'd AddPasswordAsync on every submit for
    // exactly the account this branch exists for.
    [Fact]
    public void PasswordForm_CarriesAHiddenCurrentPasswordField_WhenTheAccountHasNone()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("social@studio.test"), "social@studio.test"), [],
            userStore: new NoPasswordUserStore());
        // #7147 — collapsed by default; the deep-link opens the accordion whose form this test inspects.
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/settings?active=security&ok=password");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var input = cut.Find("form[action='/account/change-password'] input[name='CurrentPassword']");
            Assert.Equal("hidden", input.GetAttribute("type"));
            Assert.Equal("", input.GetAttribute("value"));
        });
    }

    // The resend is the only way back through the #4787 booking gate once EmailConfirmed is false, so its
    // presence is the load-bearing half — a row that reports the state and offers no remedy is what the
    // verify-email page already had, and what this issue was filed to fix.
    [Fact]
    public void UnconfirmedEmail_SaysSo_AndOffersTheResend()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("unconfirmed@studio.test"), "unconfirmed@studio.test");
        user.EmailConfirmed = false;
        WireUp(user, []);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("sec-email-confirmed", cut.Markup);
            // The form is a sibling of the note, not its parent (a <form> inside a <p> is auto-closed by
            // the parser), so the two halves are asserted separately — and the button's form="…" must name
            // the form that exists, or the key submits nothing and looks exactly like a working one.
            var form = cut.Find("form[action='/account/resend-confirmation']");
            var button = cut.Find(".sec-email-verify button[type='submit']");
            Assert.Equal(form.GetAttribute("id"), button.GetAttribute("form"));
        });
    }

    // #5600 — the confirmed state is a badge in the field's own header row now, not a full-row sentence
    // under it (the shape UnconfirmedEmail_SaysSo_AndOffersTheResend above still asserts, unchanged).
    [Fact]
    public void ConfirmedEmail_ShowsTheBadgeBesideTheLabel_AndNoResend()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("confirmed@studio.test"), "confirmed@studio.test");
        user.EmailConfirmed = true;
        WireUp(user, []);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var badge = cut.Find(".sec-email-head .ctxbadge");
            Assert.Contains("sec-email-confirmed", badge.GetAttribute("class"));
            Assert.Empty(cut.FindAll(".sec-email-verify .sec-email-confirmed"));
            Assert.Empty(cut.FindAll("form[action='/account/resend-confirmation']"));
        });
    }

    // #5138 (DEC-116/DEC-117, reversed) — the row used to commit `Change` straight through
    // UserManager.SetPhoneNumberAsync; this is the control that proves the write path is actually gone,
    // not merely that a button is missing. A disabled input's own `disabled` attribute stops a real
    // browser from ever firing this event, but bUnit dispatches it directly against the component, which
    // is exactly why this is the test that would catch a write path silently left wired underneath.
    [Fact]
    public void PhoneNumberField_IsDisabled_AndCannotBeChangedThroughUserManager()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test");
        var store = new PhoneCapableUserStore();
        WireUp(user, [], userStore: store);

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name='PhoneNumber']")));

        var input = cut.Find("input[name='PhoneNumber']");
        Assert.True(input.HasAttribute("disabled"));

        input.Change("+380501234567");

        // Nothing happened: no write reached the store, and the row shows no success/error banner at all
        // — the control for "no write happened" rather than "a write happened and failed silently."
        cut.WaitForAssertion(() =>
        {
            Assert.Null(store.SavedPhoneNumber);
            Assert.DoesNotContain("flow-inline-message-success", cut.Markup);
        });
    }

    // #5138 — the case the read-only field would otherwise leave silent: no verification bot configured
    // (the WireUp default — see FlowOSTestContext's NullPlatformTelegramVerificationClient), so neither
    // the "verify via Telegram" line nor the "verified" line renders, and a disabled field with no stated
    // reason next to it is a hidden door (#3842), not a closed one.
    [Fact]
    public void PhoneNumberField_ShowsReadOnlyReason_WhenNoVerificationBotIsConfigured()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), []);

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sec-phone-verify")));
        Assert.DoesNotContain("sec-edit", cut.Find(".sec-phone-verify").InnerHtml);
    }

    // The verified state still renders correctly once the field can no longer be edited away from it —
    // there is no longer a "change drops verification" path to test, only that the state persists.
    // #5600 — and it now renders as a badge in the field's own header row, not a full-row sentence below
    // it (see .sec-phone-head in the component and the "Phone verification note" section of its spec).
    [Fact]
    public void PhoneNumberField_StaysVerified_WhenAlreadyConfirmed()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test");
        user.PhoneNumber = "+380501110000";
        user.PhoneNumberConfirmed = true;
        WireUp(user, [], userStore: new PhoneCapableUserStore());
        Services.AddScoped<FlowOS.Web.Telegram.IPlatformTelegramVerificationClient>(
            _ => new AvailablePhoneVerificationClient());

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var badge = cut.Find(".sec-phone-head .ctxbadge");
            Assert.Contains("sec-phone-verified", badge.GetAttribute("class"));
            Assert.Empty(cut.FindAll(".sec-phone-verify .sec-phone-verified"));
        });
    }

    // #5876 — the self-service escape a person whose Telegram is bound to a DIFFERENT actor never had:
    // renders independent of PhoneConfirmedWithNumber (this account's phone is confirmed via SMS OTP
    // here, not Telegram — DEC-126 ruling 2 — yet the platform binding is still active), because the
    // action frees the Telegram account regardless of which channel confirmed the number on screen.
    [Fact]
    public void TelegramDisconnect_Renders_WhenAnActivePlatformBindingExists_EvenIfPhoneConfirmedByOtherMeans()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test");
        user.PhoneNumber = "+380501110000";
        user.PhoneNumberConfirmed = true;
        WireUp(user, [], userStore: new PhoneCapableUserStore());
        Services.AddScoped<FlowOS.Web.Telegram.IPlatformTelegramVerificationClient>(
            _ => new AvailablePhoneVerificationClient(hasActiveBinding: true));

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains(
                "sec-edit--danger",
                cut.Find(".sec-phone-verify button.sec-edit").GetAttribute("class"));
        });
    }

    [Fact]
    public void TelegramDisconnect_IsAbsent_WhenNoActivePlatformBindingExists()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test");
        user.PhoneNumber = "+380501110000";
        user.PhoneNumberConfirmed = true;
        WireUp(user, [], userStore: new PhoneCapableUserStore());
        Services.AddScoped<FlowOS.Web.Telegram.IPlatformTelegramVerificationClient>(
            _ => new AvailablePhoneVerificationClient(hasActiveBinding: false));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sec-phone-head .ctxbadge")));
        Assert.Empty(cut.FindAll(".sec-phone-verify"));
    }

    [Fact]
    public void TelegramDisconnect_Click_RevokesTheBinding_AndTheActionDisappears()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test");
        user.PhoneNumber = "+380501110000";
        user.PhoneNumberConfirmed = true;
        WireUp(user, [], userStore: new PhoneCapableUserStore());
        var client = new AvailablePhoneVerificationClient(hasActiveBinding: true);
        Services.AddScoped<FlowOS.Web.Telegram.IPlatformTelegramVerificationClient>(_ => client);

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sec-phone-verify button.sec-edit")));

        cut.Find(".sec-phone-verify button.sec-edit").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.True(client.DisconnectCalled);
            Assert.Empty(cut.FindAll(".sec-phone-verify"));
        });
    }

    // #7147 — the confirmed badge rides the LABEL line (inside FlowLineField's <label>, via LabelAddon) and the
    // «Змінити номер» toggle sits on the input row as a direct child of the head, so the two no longer share a
    // line or a wrapper. Both halves asserted in one render: a badge that is merely present, or a toggle
    // that is merely present, would pass either alone.
    [Fact]
    public void PhoneBadge_RidesTheLabelLine_AndTheToggleSitsOnTheInputRow()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test");
        user.PhoneNumber = "+380501110000";
        user.PhoneNumberConfirmed = true;
        WireUp(user, [], userStore: new PhoneCapableUserStore());
        Services.AddScoped<FlowOS.Web.Telegram.IPlatformTelegramVerificationClient>(
            _ => new AvailablePhoneVerificationClient());

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var label = cut.Find(".sec-phone-head label.lf-label");
            Assert.Contains("ctxbadge", label.QuerySelector(".sec-phone-verified")!.GetAttribute("class"));
            Assert.Empty(label.QuerySelectorAll(".sec-phone-toggle"));
            Assert.NotNull(cut.Find(".sec-phone-head > .sec-phone-toggle"));
            Assert.Empty(cut.FindAll(".sec-phone-actions"));
        });
    }

    [Fact]
    public void EmailBadge_RidesTheLabelLine_AndTheToggleSitsOnTheInputRow()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test");
        user.EmailConfirmed = true;
        WireUp(user, []);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var label = cut.Find(".sec-email-head label.lf-label");
            Assert.Contains("ctxbadge", label.QuerySelector(".sec-email-confirmed")!.GetAttribute("class"));
            Assert.Empty(label.QuerySelectorAll(".sec-email-toggle"));
            Assert.NotNull(cut.Find(".sec-email-head > .sec-email-toggle"));
            Assert.Empty(cut.FindAll(".sec-email-actions"));
        });
    }

    // #7147 — an unconfirmed address carries no badge at all (the resend note says so instead).
    [Fact]
    public void EmailBadge_IsAbsent_WhenTheAddressIsNotConfirmed()
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test");
        user.EmailConfirmed = false;
        WireUp(user, []);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.NotNull(cut.Find(".sec-email-head > .sec-email-toggle"));
            Assert.Empty(cut.FindAll(".sec-email-head .ctxbadge"));
        });
    }

    // #7147 — a provider's state is a badge on the title line; no detail line is left under it, and the
    // action button is in the same row.
    [Fact]
    public void ProviderState_IsABadgeOnTheTitleLine_NotADetailLine()
    {
        WireUp(
            FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"),
            [new UserLoginInfo("Google", "g-123", "Google")],
            "Google", "Facebook");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var google = cut.FindAll(".sec-providers .asr")[0];
            Assert.Equal("Linked", google.QuerySelector(".asr-titleline .sec-provider-state")!.TextContent.Trim());
            Assert.Empty(google.QuerySelectorAll(".asr-detail"));
            Assert.NotNull(google.QuerySelector(".asr-trailing button.sec-edit"));
            Assert.Contains("sec-badge--muted",
                cut.FindAll(".sec-providers .asr")[1].QuerySelector(".sec-provider-state")!.GetAttribute("class"));
        });
    }

    // #7147 — with no passkey registered the section is the hint and the add button, nothing else.
    [Fact]
    public void Passkeys_HaveNoEmptyStateText()
    {
        _fakePasskeys = [];
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("free@studio.test"), "free@studio.test"), []);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".sec-passkeys [data-passkey='register']"));
            Assert.Empty(cut.FindAll(".sec-passkey-empty"));
            Assert.DoesNotContain("No passkeys yet", cut.Markup);
        });
    }

    // #7147 — the three form submits are the one row-action key, not a standalone primary button.
    [Fact]
    public void PasswordSubmit_IsTheRowActionKey_NotAPrimaryButton()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("free@studio.test"), "free@studio.test"), []);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/settings?active=security&ok=password");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var submit = cut.Find("form.sec-pw button[type='submit']");
            Assert.Contains("sec-edit", submit.GetAttribute("class"));
            Assert.Contains("sec-submit", submit.GetAttribute("class"));
            Assert.DoesNotContain("flow-button-primary", submit.GetAttribute("class"));
        });
    }

    // DEC-152 — the primary row's own button now opens the #5408/DEC-126 "Change number" form directly
    // (SMS is primary), replacing the pre-DEC-152 Telegram deep-link mint. Asserted on the label AND
    // the resulting form, because the label is what a person reads and the form appearing is what
    // actually happens — the same reasoning SignInDoorChannelsTests applies to the sign-in door's own
    // FormAction assertion.
    [Fact]
    public void PrimaryVerifyButton_IsLabelledSms_AndOpensTheChangeNumberForm()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), []);
        Services.AddScoped<FlowOS.Web.Telegram.IPlatformTelegramVerificationClient>(
            _ => new AvailablePhoneVerificationClient());

        var cut = RenderBody();

        var primary = cut.Find(".sec-phone-verify:not(.flow-muted)");
        var button = primary.QuerySelector("button.sec-edit")!;
        Assert.Contains("SMS", button.TextContent);

        button.Click();

        cut.WaitForAssertion(() =>
            Assert.Single(cut.FindAll("form[action='/account/change-phone-number'] input[name='NewPhoneNumber']")));
    }

    // #5877/DEC-152 — the refusal a person hits when their Telegram account already vouches for a
    // DIFFERENT FlowOS account happens inside the bot's webhook and never round-trips to this circuit,
    // so the pointer to the Telegram escape has to render unconditionally next to the SMS button rather
    // than react to a failure this component can never observe. DEC-152 swapped which channel this hint
    // names — it now points AT Telegram, not away from it.
    [Fact]
    public void TroubleWithSmsHint_RendersBesideTheVerifyButton_AndIsLabelledTelegram()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), []);
        Services.AddScoped<FlowOS.Web.Telegram.IPlatformTelegramVerificationClient>(
            _ => new AvailablePhoneVerificationClient());

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var hint = cut.Find(".sec-phone-verify.flow-muted");
            var button = hint.QuerySelector("button.sec-edit");
            Assert.NotNull(button);
            Assert.Contains("Telegram", button!.TextContent);
        });
    }

    // The hint must not appear once the read-only-no-bot branch takes over — it is a second line inside
    // the SAME @if as the SMS button, and the .Single assertion in
    // PhoneNumberField_ShowsReadOnlyReason_WhenNoVerificationBotIsConfigured above already guards that,
    // but this asserts the positive shape directly: exactly two lines while the branch is live (the
    // verify note itself, plus this hint), not one.
    [Fact]
    public void TroubleWithSmsHint_RendersAlongsideTheVerifyNote_NotInPlaceOfIt()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("someone@studio.test"), "someone@studio.test"), []);
        Services.AddScoped<FlowOS.Web.Telegram.IPlatformTelegramVerificationClient>(
            _ => new AvailablePhoneVerificationClient());

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".sec-phone-verify").Count));
    }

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
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "Someone")], "test"));
        var authState = Task.FromResult(new AuthenticationState(principal));
        Services.AddSingleton<AuthenticationStateProvider>(new FixedAuthStateProvider(authState));
        Services.AddSingleton<UserManager<FlowOSUser>>(new FakeUserManager(user, logins, userStore ?? new NullUserStore(), _fakePasskeys));
        Services.AddSingleton<IAuthenticationSchemeProvider>(
            new FakeAuthenticationSchemeProvider(configuredProviders));
        // #7054 — a visit with no deep-link expands «Приватність» too, which mounts PrivacySettingsBody.
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Privacy.IPrivacyRequestClient>());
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

    // #5153 — the gate owes an explanation, and it shipped without one. The owner's first live look
    // reported «не совсем понятно что требуется ввести номер телефона для разблокировки»: every
    // category dimmed, the dock locked, and nothing on screen saying those were one fact.
    [Fact]
    public void WhileTheKeyGateHolds_TheSurfaceExplainsWhy()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("held@studio.test"), "held@studio.test"), []);
        Services.GetRequiredService<FlowOS.Web.Components.ShellGateState>().SetHardGate(true, "security");

        var cut = RenderBody();

        Assert.NotEmpty(cut.FindAll(".sec-gate"));
    }

    // #6952/#7116 — the key gate's ONE required action is confirming the phone, so its section must be on
    // screen without a click: the phone section is flat now, so no «+» can sit between the person and it.
    [Fact]
    public void WhileTheKeyGateHolds_ThePhoneSectionIsOnScreen_SoTheNumberIsReachable()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("held@studio.test"), "held@studio.test"), []);
        Services.GetRequiredService<FlowOS.Web.Components.ShellGateState>().SetHardGate(true, "security");

        var cut = Render<SecuritySettingsBody>();

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll("input[name='PhoneNumber']"));
            Assert.DoesNotContain(cut.FindAll("button.fac-head"), b => b.TextContent.Contains("Phone number"));
        });
    }

    // The control, and it is the half that matters more here: a banner that shows ALWAYS would pass the
    // test above while telling every person who ever opens their own settings that the product is
    // locked — a worse defect than the silence it replaces, and one no screenshot of the gated state
    // would reveal.
    [Fact]
    public void WithNoGateHolding_TheSurfaceSaysNothingAboutBeingLocked()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("free@studio.test"), "free@studio.test"), []);

        var cut = RenderBody();

        Assert.Empty(cut.FindAll(".sec-gate"));
    }

    // The gate can also be held by the DISCIPLINES gate, which is satisfied elsewhere entirely. Showing
    // a phone-number instruction to someone held for disciplines would send them to the wrong control.
    [Fact]
    public void WhileANonKeyGateHolds_ThisSurfaceStaysQuiet()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("held@studio.test"), "held@studio.test"), []);
        Services.GetRequiredService<FlowOS.Web.Components.ShellGateState>().SetHardGate(true, "disciplines");

        var cut = RenderBody();

        Assert.Empty(cut.FindAll(".sec-gate"));
    }

    private static bool IsExpanded(IRenderedComponent<SecuritySettingsBody> cut, string label) =>
        cut.FindAll("button.fac-head").First(b => b.TextContent.Contains(label)).GetAttribute("aria-expanded") == "true";

    // #7116 — only «Пароль» and «Приватність» are accordions; phone, email, passkeys and linked accounts are
    // plain sections with no header button to open.
    [Fact]
    public void OnlyPasswordAndPrivacy_AreAccordions()
    {
        _fakePasskeys = [];
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("free@studio.test"), "free@studio.test"), [], "Google");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(
                ["Password", "Privacy"],
                cut.FindAll("button.fac-head").Select(b => b.TextContent.Replace("+", "").Replace("−", "").Trim()));
            Assert.Equal(2, cut.FindAll("section.sec-section h2.sec-h").Count);   // passkeys + linked accounts
        });
    }

    // #7147 — no deep-link: both accordions arrive COLLAPSED (reverses #7054/#7116's default-open).
    [Fact]
    public void WithNoDeepLink_BothAccordionsAreCollapsed()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("free@studio.test"), "free@studio.test"), []);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(2, cut.FindAll("button.fac-head").Count);
            Assert.False(IsExpanded(cut, "Password"));
            Assert.False(IsExpanded(cut, "Privacy"));
        });
    }

    // #7116 — phone → email → passkeys → linked accounts → password → privacy, in DOM order. Indices into
    // one render's markup, so a section that is merely present but misplaced fails.
    [Fact]
    public void SectionsRenderInTheRatifiedOrder_PasskeysUnderEmail()
    {
        _fakePasskeys = [];
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("free@studio.test"), "free@studio.test"), [], "Google");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var markup = cut.Markup;
            // #7147 — collapsed: the two accordion headers, not their bodies, mark the order.
            Assert.Equal(2, cut.FindAll("button.fac-head").Count);
            var firstHead = markup.IndexOf("fac-head", StringComparison.Ordinal);
            var secondHead = firstHead < 0 ? -1 : markup.IndexOf("fac-head", firstHead + 1, StringComparison.Ordinal);
            var order = new[]
            {
                markup.IndexOf("name=\"PhoneNumber\"", StringComparison.Ordinal),
                markup.IndexOf("name=\"Email\"", StringComparison.Ordinal),
                markup.IndexOf("data-passkey=\"register\"", StringComparison.Ordinal),
                markup.IndexOf("/account/link-google", StringComparison.Ordinal),
                firstHead,
                secondHead,
            };
            Assert.All(order, i => Assert.True(i >= 0));
            Assert.Equal(order.OrderBy(i => i), order);
        });
    }

    // #7116 — the control for the order test: with no passkey-capable store the whole section, heading
    // included, is absent, and the rest keeps its order.
    [Fact]
    public void WhenPasskeysAreUnsupported_TheSectionAndItsHeadingAreAbsent()
    {
        _fakePasskeys = null;
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("free@studio.test"), "free@studio.test"), [], "Google");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".sec-passkeys"));
            Assert.Empty(cut.FindAll("[data-passkey]"));
            Assert.Single(cut.FindAll("section.sec-section h2.sec-h"));   // linked accounts only
            Assert.NotEmpty(cut.FindAll("form[action=\"/account/link-google\"]"));
        });
    }

    // #7116 — the passkey hint is one sentence; the reserve-authenticator tail is gone.
    [Fact]
    public void PasskeyHint_IsTheShortSentence()
    {
        _fakePasskeys = [];
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("free@studio.test"), "free@studio.test"), []);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
            Assert.Equal(
                "Sign in with Face ID, Touch ID or your device PIN instead of a code",
                cut.Find(".sec-passkey-why").TextContent.Trim()));
    }

    // #7116 — a deep-link to Password opens ONLY that accordion. Positive half (Password open) and negative
    // half (Privacy closed) in the same render, so "the other is closed" cannot pass on a render that
    // simply opened nothing.
    [Fact]
    public void WithADeepLinkToPassword_OnlyThePasswordAccordionIsExpanded()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("free@studio.test"), "free@studio.test"), []);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/settings?active=security&ok=password");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.True(IsExpanded(cut, "Password"));
            Assert.False(IsExpanded(cut, "Privacy"));
        });
    }

    // #7116 — a deep-link to a flat section (email) collapses both accordions and leaves the flat section
    // on screen.
    [Fact]
    public void WithADeepLinkToEmail_BothAccordionsCollapse_AndTheEmailFieldIsStillThere()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("free@studio.test"), "free@studio.test"), []);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/settings?active=security&ok=email");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.False(IsExpanded(cut, "Password"));
            Assert.False(IsExpanded(cut, "Privacy"));
            Assert.Single(cut.FindAll("input[name='Email']"));
        });
    }

    // #7054 — the phone-change help sentence is gone; the form's own fields are the explanation.
    [Fact]
    public void ChangeNumberForm_CarriesNoHelpSentence()
    {
        WireUp(FlowOSUser.CreatePlatformUser(SeedPhones.For("free@studio.test"), "free@studio.test"), []);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/settings?active=security&error=phone_number_invalid");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll("input[name='NewPhoneNumber']"));
            Assert.Empty(cut.FindAll(".sec-phone-why"));
        });
    }
}
