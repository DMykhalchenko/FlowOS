using System.Globalization;
using FlowOS.Web.Account;
using FlowOS.Web.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace FlowOS.Tests.Component;

// #11443 — the code → text maps of SignInPage, CompletePhoneSignupPage and SecuritySettingsBody were `switch` expressions of 13 to 54
// arms (complexity 56 to 244 on the coverage report's Risk Hotspots); they are tables now, and a table is tested row by row. The rows
// below are what those switches answered, written out here independently of the tables, so a row dropped or pointed at another key
// turns this red; every key a table names must exist in the neutral AND the Ukrainian resource file, or a person reads a raw key.
public sealed class AccountErrorKeysTests : FlowOSTestContext
{
    private static readonly Dictionary<string, IReadOnlyDictionary<string, string>> Tables = new(StringComparer.Ordinal)
    {
        ["CompletePhoneSignup"] = AccountErrorKeys.CompletePhoneSignup,
        ["SignIn"] = AccountErrorKeys.SignIn,
        ["SecurityOk"] = AccountErrorKeys.SecurityOk,
        ["SecuritySuccess"] = AccountErrorKeys.SecuritySuccess,
        ["SecurityError"] = AccountErrorKeys.SecurityError,
        ["SecurityInfo"] = AccountErrorKeys.SecurityInfo,
    };

    private static readonly Dictionary<string, int> RecordedRowCounts = new(StringComparer.Ordinal)
    {
        ["CompletePhoneSignup"] = 13,
        ["SignIn"] = 55,
        ["SecurityOk"] = 6,
        ["SecuritySuccess"] = 4,
        ["SecurityError"] = 35,
        ["SecurityInfo"] = 5,
    };

    public static TheoryData<string, string, string> Recorded => new()
    {
        { "CompletePhoneSignup", "phone_number_required", "CompletePhoneSignup.Error.PhoneRequired" },
        { "CompletePhoneSignup", "phone_number_invalid", "CompletePhoneSignup.Error.InvalidPhone" },
        { "CompletePhoneSignup", "otp_unavailable", "CompletePhoneSignup.Error.OtpChannelUnavailable" },
        { "CompletePhoneSignup", "otp_send_failed", "CompletePhoneSignup.Error.OtpSendFailed" },
        { "CompletePhoneSignup", "otp_code_required", "CompletePhoneSignup.Error.OtpCodeRequired" },
        { "CompletePhoneSignup", "otp_incorrect", "CompletePhoneSignup.Error.OtpIncorrect" },
        { "CompletePhoneSignup", "otp_expired", "CompletePhoneSignup.Error.OtpExpired" },
        { "CompletePhoneSignup", "otp_already_used", "CompletePhoneSignup.Error.OtpAlreadyUsed" },
        { "CompletePhoneSignup", "otp_attempts_exceeded", "CompletePhoneSignup.Error.OtpAttemptsExceeded" },
        { "CompletePhoneSignup", "otp_not_found", "CompletePhoneSignup.Error.OtpNotFound" },
        { "CompletePhoneSignup", "create_failed", "CompletePhoneSignup.Error.CreateFailed" },
        { "CompletePhoneSignup", "display_name_required", "CompletePhoneSignup.Error.NameRequired" },
        { "CompletePhoneSignup", "display_name_too_long", "CompletePhoneSignup.Error.NameTooLong" },
        { "SignIn", "invalid", "SignIn.Error.Invalid" },
        { "SignIn", "display_name_required", "CompletePhoneSignup.Error.NameRequired" },
        { "SignIn", "display_name_looks_like_email", "SignIn.Error.DisplayNameLooksLikeEmail" },
        { "SignIn", "locked", "SignIn.Error.Locked" },
        { "SignIn", "missing", "SignIn.Error.Missing" },
        { "SignIn", "google_failed", "SignIn.Error.GoogleFailed" },
        { "SignIn", "google_disabled", "SignIn.Error.GoogleDisabled" },
        { "SignIn", "google_unavailable", "SignIn.Error.GoogleUnavailable" },
        { "SignIn", "facebook_unavailable", "SignIn.Error.FacebookUnavailable" },
        { "SignIn", "telegram_unavailable", "SignIn.Error.TelegramUnavailable" },
        { "SignIn", "telegram_session_lost", "SignIn.Error.TelegramSessionLost" },
        { "SignIn", "telegram_link_expired", "SignIn.Error.TelegramLinkExpired" },
        { "SignIn", "telegram_no_account", "SignIn.Error.TelegramNoAccount" },
        { "SignIn", "google_no_email", "SignIn.Error.GoogleNoEmail" },
        { "SignIn", "google_link_failed", "SignIn.Error.GoogleLinkFailed" },
        { "SignIn", "google_create_failed", "SignIn.Error.GoogleCreateFailed" },
        { "SignIn", "facebook_failed", "SignIn.Error.FacebookFailed" },
        { "SignIn", "facebook_disabled", "SignIn.Error.FacebookDisabled" },
        { "SignIn", "facebook_link_failed", "SignIn.Error.FacebookLinkFailed" },
        { "SignIn", "facebook_create_failed", "SignIn.Error.FacebookCreateFailed" },
        { "SignIn", "facebook_no_email", "SignIn.Error.FacebookNoEmail" },
        { "SignIn", "facebook_session_expired", "SignIn.Error.FacebookSessionExpired" },
        { "SignIn", "phone_session_expired", "SignIn.Error.PhoneSessionExpired" },
        { "SignIn", "phone_no_email", "SignIn.Error.PhoneNoEmail" },
        { "SignIn", "email_not_confirmed", "SignIn.Error.EmailNotConfirmed" },
        { "SignIn", "phone_already_registered", "SignIn.Error.PhoneAlreadyRegistered" },
        { "SignIn", "phone_held_by_another_sign_in", "SignIn.Error.PhoneHeldByAnotherSignIn" },
        { "SignIn", "phone_split_across_accounts", "SignIn.Error.PhoneSplitAcrossAccounts" },
        { "SignIn", "register_session_expired", "SignIn.Error.RegisterSessionExpired" },
        { "SignIn", "otp_code_required", "CompletePhoneSignup.Error.OtpCodeRequired" },
        { "SignIn", "otp_incorrect", "CompletePhoneSignup.Error.OtpIncorrect" },
        { "SignIn", "otp_expired", "CompletePhoneSignup.Error.OtpExpired" },
        { "SignIn", "otp_already_used", "CompletePhoneSignup.Error.OtpAlreadyUsed" },
        { "SignIn", "otp_attempts_exceeded", "CompletePhoneSignup.Error.OtpAttemptsExceeded" },
        { "SignIn", "otp_not_found", "CompletePhoneSignup.Error.OtpNotFound" },
        { "SignIn", "otp_unavailable", "CompletePhoneSignup.Error.OtpChannelUnavailable" },
        { "SignIn", "otp_send_failed", "CompletePhoneSignup.Error.OtpSendFailed" },
        { "SignIn", "register_fields_required", "SignIn.Error.RegisterFieldsRequired" },
        { "SignIn", "display_name_too_long", "SignIn.Error.DisplayNameTooLong" },
        { "SignIn", "password_mismatch", "SignIn.Error.PasswordMismatch" },
        { "SignIn", "phone_number_invalid", "SignIn.Error.PhoneNumberInvalid" },
        { "SignIn", "email_taken", "SignIn.Error.EmailTaken" },
        { "SignIn", "email_invalid", "SignIn.Error.EmailInvalid" },
        { "SignIn", "password_too_weak", "SignIn.Error.PasswordTooWeak" },
        { "SignIn", "register_failed", "SignIn.Error.RegisterFailed" },
        { "SignIn", "invite_unknown", "Auth.Invite.Unknown" },
        { "SignIn", "crm.invitation_expired", "Auth.Invite.Expired" },
        { "SignIn", "crm.invitation_already_accepted", "Auth.Invite.AlreadyAccepted" },
        { "SignIn", "crm.invitation_revoked", "Auth.Invite.Revoked" },
        { "SignIn", "relationships.invitation_expired", "Auth.Invite.TeacherExpired" },
        { "SignIn", "relationships.invitation_already_accepted", "Auth.Invite.AlreadyAccepted" },
        { "SignIn", "relationships.invitation_revoked", "Auth.Invite.TeacherRevoked" },
        { "SignIn", "relationships.self_edge_forbidden", "Auth.Invite.OwnLink" },
        { "SignIn", "relationships.invitation_rate_limited", "Auth.Invite.RateLimited" },
        { "SignIn", "crm.client_already_linked_to_different_actor", "Auth.Invite.LinkedElsewhere" },
        { "SecurityOk", "password", "SecuritySettings.Status.PasswordChanged" },
        { "SecurityOk", "signed_out_others", "SecuritySettings.Status.SignedOutOthers" },
        { "SecurityOk", "phone_number_changed", "SecuritySettings.Status.PhoneNumberChanged" },
        { "SecurityOk", "email", "SecuritySettings.Status.EmailChanged" },
        { "SecurityOk", "email_added", "SecuritySettings.Status.EmailAdded" },
        { "SecurityOk", "confirmation_sent", "SecuritySettings.Status.ConfirmationSent" },
        { "SecuritySuccess", "unlinked", "SecuritySettings.Status.Unlinked" },
        { "SecuritySuccess", "facebook_unlinked", "SecuritySettings.Status.FacebookUnlinked" },
        { "SecuritySuccess", "linked", "SecuritySettings.Status.Linked" },
        { "SecuritySuccess", "facebook_linked", "SecuritySettings.Status.FacebookLinked" },
        { "SecurityError", "last_credential", "SecuritySettings.Status.LastCredential" },
        { "SecurityError", "primary_way", "SecuritySettings.Status.PrimaryWay" },
        { "SecurityError", "email_is_key", "SecuritySettings.Status.EmailIsKey" },
        { "SecurityError", "link_failed", "SecuritySettings.Status.LinkFailed" },
        { "SecurityError", "facebook_link_failed", "SecuritySettings.Status.FacebookLinkFailed" },
        { "SecurityError", "link_unavailable", "SecuritySettings.Status.LinkUnavailable" },
        { "SecurityError", "facebook_link_unavailable", "SecuritySettings.Status.FacebookLinkUnavailable" },
        { "SecurityError", "phone_number_required", "SecuritySettings.Status.PhoneNumberRequired" },
        { "SecurityError", "phone_number_invalid", "SecuritySettings.Status.PhoneNumberInvalid" },
        { "SecurityError", "phone_number_unchanged", "SecuritySettings.Status.PhoneNumberUnchanged" },
        { "SecurityError", "phone_number_taken", "SecuritySettings.Status.PhoneNumberTaken" },
        { "SecurityError", "phone_confirmed_by_another_account", "SecuritySettings.Status.PhoneConfirmedByAnotherAccount" },
        { "SecurityError", "phone_number_change_failed", "SecuritySettings.Status.PhoneNumberChangeFailed" },
        { "SecurityError", "phone_change_session_expired", "SecuritySettings.Status.PhoneChangeSessionExpired" },
        { "SecurityError", "phone_password_incorrect", "SecuritySettings.Status.PhonePasswordIncorrect" },
        { "SecurityError", "otp_code_required", "CompletePhoneSignup.Error.OtpCodeRequired" },
        { "SecurityError", "otp_incorrect", "CompletePhoneSignup.Error.OtpIncorrect" },
        { "SecurityError", "otp_expired", "CompletePhoneSignup.Error.OtpExpired" },
        { "SecurityError", "otp_already_used", "CompletePhoneSignup.Error.OtpAlreadyUsed" },
        { "SecurityError", "otp_attempts_exceeded", "CompletePhoneSignup.Error.OtpAttemptsExceeded" },
        { "SecurityError", "otp_not_found", "CompletePhoneSignup.Error.OtpNotFound" },
        { "SecurityError", "otp_unavailable", "CompletePhoneSignup.Error.OtpChannelUnavailable" },
        { "SecurityError", "otp_send_failed", "CompletePhoneSignup.Error.OtpSendFailed" },
        { "SecurityError", "email_required", "SecuritySettings.Status.EmailRequired" },
        { "SecurityError", "email_invalid", "SecuritySettings.Status.EmailInvalid" },
        { "SecurityError", "email_taken", "SecuritySettings.Status.EmailTaken" },
        { "SecurityError", "email_unchanged", "SecuritySettings.Status.EmailUnchanged" },
        { "SecurityError", "password_incorrect", "SecuritySettings.Status.PasswordIncorrect" },
        { "SecurityError", "email_password_required", "SecuritySettings.EmailNeedsPasswordFirst" },
        { "SecurityError", "email_change_session_expired", "SecuritySettings.Status.EmailChangeSessionExpired" },
        { "SecurityError", "email_code_unavailable", "CompletePhoneSignup.Error.OtpChannelUnavailable" },
        { "SecurityError", "email_code_send_failed", "CompletePhoneSignup.Error.OtpSendFailed" },
        { "SecurityError", "password_mismatch", "SecuritySettings.Status.PasswordMismatch" },
        { "SecurityError", "account_locked_out", "SecuritySettings.Status.AccountLockedOut" },
        { "SecurityError", "confirmation_send_failed", "SecuritySettings.Status.ConfirmationSendFailed" },
        { "SecurityInfo", "already_confirmed", "SecuritySettings.Status.EmailAlreadyConfirmed" },
        { "SecurityInfo", "already_linked", "SecuritySettings.Status.AlreadyLinked" },
        { "SecurityInfo", "not_linked", "SecuritySettings.Status.NotLinked" },
        { "SecurityInfo", "facebook_already_linked", "SecuritySettings.Status.FacebookAlreadyLinked" },
        { "SecurityInfo", "facebook_not_linked", "SecuritySettings.Status.FacebookNotLinked" },
    };

    [Theory]
    [MemberData(nameof(Recorded))]
    public void EveryRecordedCode_ResolvesToItsRecordedKey(string table, string code, string key)
    {
        Assert.Equal(key, AccountErrorKeys.KeyFor(Tables[table], code));
    }

    [Theory]
    [InlineData("CompletePhoneSignup")]
    [InlineData("SignIn")]
    [InlineData("SecurityOk")]
    [InlineData("SecuritySuccess")]
    [InlineData("SecurityError")]
    [InlineData("SecurityInfo")]
    public void ATable_HasNoRowThatWasNotRecorded(string table)
    {
        Assert.Equal(RecordedRowCounts[table], Tables[table].Count);
    }

    [Theory]
    [InlineData("CompletePhoneSignup")]
    [InlineData("SignIn")]
    [InlineData("SecurityError")]
    [InlineData("SecurityOk")]
    public void AnUnknownCode_HasNoKey_AndAnEmptyOrMissingOneNeither(string table)
    {
        Assert.Null(AccountErrorKeys.KeyFor(Tables[table], "not_a_code"));
        Assert.Null(AccountErrorKeys.KeyFor(Tables[table], ""));
        Assert.Null(AccountErrorKeys.KeyFor(Tables[table], null));
    }

    [Fact]
    public void EveryKeyOfEveryTable_ExistsInTheNeutralAndTheUkrainianResource()
    {
        var localizer = Services.GetRequiredService<IStringLocalizer<PublicResource>>();
        var keys = Tables.Values.SelectMany(t => t.Values).Distinct(StringComparer.Ordinal).ToList();

        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
            var neutral = localizer.GetAllStrings(includeParentCultures: false).Select(s => s.Name).ToHashSet(StringComparer.Ordinal);

            CultureInfo.CurrentUICulture = new CultureInfo("uk");
            var ukrainian = localizer.GetAllStrings(includeParentCultures: false).Select(s => s.Name).ToHashSet(StringComparer.Ordinal);

            Assert.Empty(keys.Where(k => !neutral.Contains(k)).Select(k => "neutral: " + k));
            Assert.Empty(keys.Where(k => !ukrainian.Contains(k)).Select(k => "uk: " + k));
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    // #11910 — a number that keys another account was refused with «already uses» and nothing else: a person who booked as a guest and later signs in with
    // Google holds two accounts and had no way to join them. The refusal now names the way out, as its sibling for a number CONFIRMED elsewhere already did.
    [Theory]
    [InlineData("", "Write to us and we will merge them")]
    [InlineData("uk", "Напишіть нам, і ми об’єднаємо їх")]
    public void ANumberKeyingAnotherAccount_NamesTheWayToJoinThem(string culture, string expected)
    {
        var localizer = Services.GetRequiredService<IStringLocalizer<PublicResource>>();
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);

            Assert.Contains(expected, localizer["SecuritySettings.Status.PhoneNumberTaken"].Value, StringComparison.Ordinal);
            Assert.Contains(expected, localizer["SecuritySettings.Status.PhoneConfirmedByAnotherAccount"].Value, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
