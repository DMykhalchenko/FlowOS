// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Account;

// #11443 — the code → text maps of the account screens, as data. They were three `switch` expressions of 13 to 54 arms, one of them
// nested four deep (SignInPage.ErrorMessage, SecuritySettingsBody.StatusMessage, CompletePhoneSignupPage.ErrorMessage): every arm was
// a row, not a decision, so each scored a complexity of 56 to 244 on the coverage report's Risk Hotspots and no test said which
// row was missing. A table is read by AccountErrorKeysTests row by row, and the page asks it for the key of a code and
// then for the text of that key.
//
// The value is a key of PublicResource. A code the table does not name has no text: the page shows no banner, never the echo of
// the code (SignInPage: «there is deliberately NO arm echoing an unrecognised value» — the banner renders only strings this
// product authored, #5201).
internal static class AccountErrorKeys
{
    internal static string? KeyFor(IReadOnlyDictionary<string, string> table, string? code) =>
        code is not null && table.TryGetValue(code, out var key) ? key : null;

    // The outcomes of a one-time code, said once for the three screens that send one.
    // #5236 — the registration code step's own refusals. Reusing the CompletePhoneSignup.* strings
    // rather than minting a second set: they are the same seven OTP outcomes, in the same resource,
    // and a duplicate would be one more copy to keep in step with the Ukrainian one. Without these
    // arms every OTP failure fell to the default (no text) and the code step came back with an empty
    // box and NO message — indistinguishable from the submit having done nothing.
    internal static readonly IReadOnlyDictionary<string, string> Otp = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["otp_unavailable"] = "CompletePhoneSignup.Error.OtpChannelUnavailable",
        ["otp_send_failed"] = "CompletePhoneSignup.Error.OtpSendFailed",
        ["otp_code_required"] = "CompletePhoneSignup.Error.OtpCodeRequired",
        ["otp_incorrect"] = "CompletePhoneSignup.Error.OtpIncorrect",
        ["otp_expired"] = "CompletePhoneSignup.Error.OtpExpired",
        ["otp_already_used"] = "CompletePhoneSignup.Error.OtpAlreadyUsed",
        ["otp_attempts_exceeded"] = "CompletePhoneSignup.Error.OtpAttemptsExceeded",
        ["otp_not_found"] = "CompletePhoneSignup.Error.OtpNotFound",
    };

    internal static readonly IReadOnlyDictionary<string, string> CompletePhoneSignup = With(Otp, new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["phone_number_required"] = "CompletePhoneSignup.Error.PhoneRequired",
        ["phone_number_invalid"] = "CompletePhoneSignup.Error.InvalidPhone",
        ["create_failed"] = "CompletePhoneSignup.Error.CreateFailed",
        // #5205 — the name is required here because it is the account's real name from this point on,
        // and the alternative this replaced was naming the person after their email address.
        ["display_name_required"] = "CompletePhoneSignup.Error.NameRequired",
        ["display_name_too_long"] = "CompletePhoneSignup.Error.NameTooLong",
    });

    internal static readonly IReadOnlyDictionary<string, string> SignIn = With(Otp, new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["invalid"] = "SignIn.Error.Invalid",
        ["locked"] = "SignIn.Error.Locked",
        ["missing"] = "SignIn.Error.Missing",
        ["google_failed"] = "SignIn.Error.GoogleFailed",
        ["google_disabled"] = "SignIn.Error.GoogleDisabled",
        // #3842 — NOT the same as *_disabled, which is a tenant's own policy switch. This is the provider
        // missing from the deployment entirely, reachable because the challenge URL is anonymous and live
        // whether or not this page renders a button for it.
        ["google_unavailable"] = "SignIn.Error.GoogleUnavailable",
        ["facebook_unavailable"] = "SignIn.Error.FacebookUnavailable",
        // #5286 — the Telegram door redirects here with these two, and neither had copy, which under
        // the `_ => null` arm below meant NO banner at all: a person came back from Telegram to a door
        // that said nothing. Kept apart rather than collapsed — «unavailable» is nobody's doing and
        // nothing retries it, «session lost» is recoverable by starting again in this browser.
        ["telegram_unavailable"] = "SignIn.Error.TelegramUnavailable",
        ["telegram_session_lost"] = "SignIn.Error.TelegramSessionLost",
        // #5304 — the OTHER two the same endpoint has always emitted, and #5286 missed both: under
        // that same `_ => null` arm they were silent too. The waiting page's poll now sends a dead
        // code here deliberately rather than rewriting its own copy, so this arm is load-bearing.
        ["telegram_link_expired"] = "SignIn.Error.TelegramLinkExpired",
        ["telegram_no_account"] = "SignIn.Error.TelegramNoAccount",
        ["google_no_email"] = "SignIn.Error.GoogleNoEmail",
        ["google_link_failed"] = "SignIn.Error.GoogleLinkFailed",
        ["google_create_failed"] = "SignIn.Error.GoogleCreateFailed",
        ["facebook_failed"] = "SignIn.Error.FacebookFailed",
        ["facebook_disabled"] = "SignIn.Error.FacebookDisabled",
        ["facebook_link_failed"] = "SignIn.Error.FacebookLinkFailed",
        ["facebook_create_failed"] = "SignIn.Error.FacebookCreateFailed",
        ["facebook_no_email"] = "SignIn.Error.FacebookNoEmail",
        ["facebook_session_expired"] = "SignIn.Error.FacebookSessionExpired",
        ["phone_session_expired"] = "SignIn.Error.PhoneSessionExpired",
        ["phone_no_email"] = "SignIn.Error.PhoneNoEmail",
        // #5191 — an external login matched an account by an address that account never PROVED, so it was
        // refused rather than let in, and a confirmation letter was sent to the address. Deliberately says
        // "confirm the address and try again" and NOT which account or provider matched: this door is
        // reachable by anyone with any Google account, so naming what was found would make it an oracle
        // for which addresses are registered.
        ["email_not_confirmed"] = "SignIn.Error.EmailNotConfirmed",
        // #5143/DEC-117 — the typed number is already someone else's account key (UserName is the
        // canonical phone, unique). Sent to sign-in rather than back to the phone form: retyping a
        // different number is not the fix, since this genuinely IS the person's own number.
        ["phone_already_registered"] = "SignIn.Error.PhoneAlreadyRegistered",
        // #5403 — NOT the same situation as the line above, which tells a person their number is
        // someone else's account key. This one fires when the number IS theirs and is already held by
        // their own account, which signs in another way (an email-shaped UserName from before #5135).
        // Wording it as "taken" would be a lie to the one person who owns it, so it names the way out.
        ["phone_held_by_another_sign_in"] = "SignIn.Error.PhoneHeldByAnotherSignIn",
        // #5520 — a THIRD situation, and the reason it is not folded into the line above: there the
        // number is held by one account that signs in another way, and the way out is that other sign-in.
        // Here it is held by TWO, so "sign in the other way" would send the person round a loop — the
        // door genuinely cannot choose, and saying so is the only honest copy.
        ["phone_split_across_accounts"] = "SignIn.Error.PhoneSplitAcrossAccounts",
        // #5201 — the register POST's own rejections. They used to travel as English SENTENCES and reach
        // the banner through the echo arm below; they are codes now, so the arm could go and Ukrainian
        // finally gets these five messages in Ukrainian.
        ["register_session_expired"] = "SignIn.Error.RegisterSessionExpired",
        ["register_fields_required"] = "SignIn.Error.RegisterFieldsRequired",
        ["display_name_too_long"] = "SignIn.Error.DisplayNameTooLong",
        // D52-X95 (#12891) — the name a «Шукаю» form's sheet asks for beside the number, refused by the same rules as the new-account gate.
        ["display_name_required"] = "CompletePhoneSignup.Error.NameRequired",
        ["display_name_looks_like_email"] = "SignIn.Error.DisplayNameLooksLikeEmail",
        ["password_mismatch"] = "SignIn.Error.PasswordMismatch",
        ["phone_number_invalid"] = "SignIn.Error.PhoneNumberInvalid",
        ["email_taken"] = "SignIn.Error.EmailTaken",
        ["email_invalid"] = "SignIn.Error.EmailInvalid",
        ["password_too_weak"] = "SignIn.Error.PasswordTooWeak",
        ["register_failed"] = "SignIn.Error.RegisterFailed",
        // #2168 — an invite link that no longer works must say WHICH way it failed. "This link doesn't work"
        // sends the person to ask the practitioner a question the practitioner also cannot answer.
        ["invite_unknown"] = "Auth.Invite.Unknown",
        ["crm.invitation_expired"] = "Auth.Invite.Expired",
        ["crm.invitation_already_accepted"] = "Auth.Invite.AlreadyAccepted",
        ["crm.invitation_revoked"] = "Auth.Invite.Revoked",
        // #6652 — a teacher's personal invitation, same token-space split as the studio one.
        ["relationships.invitation_expired"] = "Auth.Invite.TeacherExpired",
        ["relationships.invitation_already_accepted"] = "Auth.Invite.AlreadyAccepted",
        ["relationships.invitation_revoked"] = "Auth.Invite.TeacherRevoked",
        ["relationships.self_edge_forbidden"] = "Auth.Invite.OwnLink",
        ["relationships.invitation_rate_limited"] = "Auth.Invite.RateLimited",
        ["crm.client_already_linked_to_different_actor"] = "Auth.Invite.LinkedElsewhere",
    });

    // SecuritySettingsBody reads four of its own query parameters, in this order: ok, success, error, info.
    internal static readonly IReadOnlyDictionary<string, string> SecurityOk = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["password"] = "SecuritySettings.Status.PasswordChanged",
        ["signed_out_others"] = "SecuritySettings.Status.SignedOutOthers",
        // #5408/DEC-126 — ok=phone_number_changed. The old ok=phone_number code (HandleUpdatePhoneNumber)
        // was deleted along with the endpoint that produced it; no live path answers with it any more.
        ["phone_number_changed"] = "SecuritySettings.Status.PhoneNumberChanged",
        // #5015 — the change also clears EmailConfirmed and sends a fresh letter, so the message says
        // BOTH: a person told only "email updated" has no reason to go looking for the letter that is now
        // the only way back through the #4787 booking gate.
        ["email"] = "SecuritySettings.Status.EmailChanged",
        ["confirmation_sent"] = "SecuritySettings.Status.ConfirmationSent",
        // DEC-432 ruling B (#12166) — an address added by a code in a letter to it: confirmed at once, no link sent, and not yet a way in.
        ["email_added"] = "SecuritySettings.Status.EmailAdded",
    };

    internal static readonly IReadOnlyDictionary<string, string> SecuritySuccess = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["unlinked"] = "SecuritySettings.Status.Unlinked",
        ["facebook_unlinked"] = "SecuritySettings.Status.FacebookUnlinked",
        // #3349 — there was no success code for linking, because linking never completed: the callback
        // route it returns to was mapped nowhere and the round trip ended on a 404.
        ["linked"] = "SecuritySettings.Status.Linked",
        ["facebook_linked"] = "SecuritySettings.Status.FacebookLinked",
    };

    internal static readonly IReadOnlyDictionary<string, string> SecurityError = With(Otp, new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["last_credential"] = "SecuritySettings.Status.LastCredential",
        // DEC-432 / D52-X63k — the way the account was created with is not removed (a forged unlink POST; the row shows no button).
        ["primary_way"] = "SecuritySettings.Status.PrimaryWay",
        ["email_is_key"] = "SecuritySettings.Status.EmailIsKey",
        ["link_failed"] = "SecuritySettings.Status.LinkFailed",
        ["facebook_link_failed"] = "SecuritySettings.Status.FacebookLinkFailed",
        // #3842 — reachable by URL even when the row hides its button.
        ["link_unavailable"] = "SecuritySettings.Status.LinkUnavailable",
        ["facebook_link_unavailable"] = "SecuritySettings.Status.FacebookLinkUnavailable",
        ["phone_number_required"] = "SecuritySettings.Status.PhoneNumberRequired",
        ["phone_number_invalid"] = "SecuritySettings.Status.PhoneNumberInvalid",
        // #5408/DEC-126 — the change-phone-number send/confirm round trip. password_incorrect
        // below is shared with the email row's own re-authentication gate; the otp_* codes reuse
        // CompletePhoneSignupPage's own OTP-error copy rather than a second translation of the
        // same facts (SignInPage already does the same reuse).
        ["phone_number_unchanged"] = "SecuritySettings.Status.PhoneNumberUnchanged",
        ["phone_number_taken"] = "SecuritySettings.Status.PhoneNumberTaken",
        // #5523 — NOT the same situation as the line above, which means the number is somebody
        // else's KEY. This one means the number is CONFIRMED on some other account that isn't
        // keyed by it (e.g. a Telegram-vouched contact) — proving it here would create a split,
        // not a takeover, so the remedy is a merge and the copy says so.
        ["phone_confirmed_by_another_account"] = "SecuritySettings.Status.PhoneConfirmedByAnotherAccount",
        ["phone_number_change_failed"] = "SecuritySettings.Status.PhoneNumberChangeFailed",
        ["phone_change_session_expired"] = "SecuritySettings.Status.PhoneChangeSessionExpired",
        ["phone_password_incorrect"] = "SecuritySettings.Status.PhonePasswordIncorrect",
        // #5015
        ["email_required"] = "SecuritySettings.Status.EmailRequired",
        ["email_invalid"] = "SecuritySettings.Status.EmailInvalid",
        ["email_taken"] = "SecuritySettings.Status.EmailTaken",
        ["email_unchanged"] = "SecuritySettings.Status.EmailUnchanged",
        ["password_incorrect"] = "SecuritySettings.Status.PasswordIncorrect",
        ["email_password_required"] = "SecuritySettings.EmailNeedsPasswordFirst",
        ["email_change_session_expired"] = "SecuritySettings.Status.EmailChangeSessionExpired",
        ["email_code_unavailable"] = "CompletePhoneSignup.Error.OtpChannelUnavailable",
        ["email_code_send_failed"] = "CompletePhoneSignup.Error.OtpSendFailed",
        ["password_mismatch"] = "SecuritySettings.Status.PasswordMismatch",
        // #5063 — Identity's own lockout (5 attempts / 15 minutes) now guards this guess, wired
        // through SignInManager.CheckPasswordSignInAsync; a locked-out account reads distinctly
        // from a single wrong password rather than the same "try again" copy.
        ["account_locked_out"] = "SecuritySettings.Status.AccountLockedOut",
        ["confirmation_send_failed"] = "SecuritySettings.Status.ConfirmationSendFailed",
    });

    internal static readonly IReadOnlyDictionary<string, string> SecurityInfo = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["already_confirmed"] = "SecuritySettings.Status.EmailAlreadyConfirmed",
        ["already_linked"] = "SecuritySettings.Status.AlreadyLinked",
        ["not_linked"] = "SecuritySettings.Status.NotLinked",
        ["facebook_already_linked"] = "SecuritySettings.Status.FacebookAlreadyLinked",
        ["facebook_not_linked"] = "SecuritySettings.Status.FacebookNotLinked",
    };

    private static Dictionary<string, string> With(IReadOnlyDictionary<string, string> shared, Dictionary<string, string> own)
    {
        foreach (var (code, key) in shared)
        {
            own.Add(code, key);
        }

        return own;
    }
}
