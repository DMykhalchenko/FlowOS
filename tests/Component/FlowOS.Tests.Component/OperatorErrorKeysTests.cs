using System.Globalization;
using FlowOS.Web.Errors;
using FlowOS.Web.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace FlowOS.Tests.Component;

// #11443 — the code → text maps of PrivacyRequestsPage, SubscriptionDetailPage, FeedbackQueuePage and PaymentsSettingsBody were `switch` expressions of
// 9 to 15 rows (complexity 39 to 61 on the coverage report's Risk Hotspots, three of them with almost no test); they are tables now, and a table is
// tested row by row. The rows below are what those switches answered, written out here independently of the tables, so a row dropped or pointed at
// another key turns this red; every key a table names must exist in the neutral AND the Ukrainian resource file the page reads it from.
public sealed class OperatorErrorKeysTests : FlowOSTestContext
{
    private static readonly Dictionary<string, IReadOnlyDictionary<string, string>> Tables = new(StringComparer.Ordinal)
    {
        ["PrivacyRequest"] = OperatorErrorKeys.PrivacyRequest,
        ["SubscriptionAction"] = OperatorErrorKeys.SubscriptionAction,
        ["FeedbackQueue"] = OperatorErrorKeys.FeedbackQueue,
        ["SupportInbox"] = OperatorErrorKeys.SupportInbox,
        ["PaymentsSettings"] = OperatorErrorKeys.PaymentsSettings,
        ["SignInProvider"] = OperatorErrorKeys.SignInProvider,
    };

    private static readonly Dictionary<string, int> RecordedRowCounts = new(StringComparer.Ordinal)
    {
        ["PrivacyRequest"] = 10,
        ["SubscriptionAction"] = 21,
        ["FeedbackQueue"] = 12,
        ["SupportInbox"] = 12,
        ["PaymentsSettings"] = 12,
        ["SignInProvider"] = 4,
    };

    public static TheoryData<string, string, string> Recorded => new()
    {
        { "PrivacyRequest", "platform.audit_reason_required", "PrivacyQueue.ErrReasonRequired" },
        { "PrivacyRequest", "privacy.steps_incomplete", "PrivacyQueue.ErrStepsIncomplete" },
        { "PrivacyRequest", "privacy.step_already_done", "PrivacyQueue.ErrAlreadyResolved" },
        { "PrivacyRequest", "privacy.reminder_already_sent_today", "PrivacyQueue.ErrReminderHeld" },
        { "PrivacyRequest", "privacy.step_count_invalid", "PrivacyQueue.ErrStepCount" },
        { "PrivacyRequest", "privacy.step_count_regressed", "PrivacyQueue.ErrStepCount" },
        { "PrivacyRequest", "privacy.rejection_reason_required", "PrivacyQueue.ErrReasonRequired" },
        { "PrivacyRequest", "privacy.export_artifact_required", "PrivacyQueue.ErrArtifactRequired" },
        { "PrivacyRequest", "privacy.request_already_resolved", "PrivacyQueue.ErrAlreadyResolved" },
        { "PrivacyRequest", "privacy.request_not_found", "PrivacyQueue.ErrNotFound" },
        { "SubscriptionAction", "platform.subscription.not_found", "SubscriptionDetail.Sheet.ErrNotFound" },
        { "SubscriptionAction", "platform.subscription.invalid_transition", "SubscriptionDetail.Sheet.ErrInvalidTransition" },
        { "SubscriptionAction", "platform.subscription.reason_required", "SubscriptionDetail.Sheet.ErrReasonRequired" },
        { "SubscriptionAction", "platform.subscription.trial_already_extended", "SubscriptionDetail.Sheet.ErrTrialAlreadyExtended" },
        { "SubscriptionAction", "platform.subscription.trial_extension_days_invalid", "SubscriptionDetail.Sheet.ErrDaysInvalid" },
        { "SubscriptionAction", "platform.subscription.grace_already_granted", "SubscriptionDetail.Sheet.ErrGraceAlreadyGranted" },
        { "SubscriptionAction", "platform.subscription.grace_days_invalid", "SubscriptionDetail.Sheet.ErrGraceDaysInvalid" },
        { "SubscriptionAction", "platform.subscription.charge_already_in_flight", "SubscriptionDetail.Sheet.ErrChargeInFlight" },
        { "SubscriptionAction", "platform.subscription.dunning_held", "SubscriptionDetail.Sheet.ErrDunningHeld" },
        { "SubscriptionAction", "platform.subscription.dunning_already_held", "SubscriptionDetail.Sheet.ErrDunningAlreadyHeld" },
        { "SubscriptionAction", "platform.subscription.dunning_not_held", "SubscriptionDetail.Sheet.ErrDunningNotHeld" },
        { "SubscriptionAction", "platform.subscription.charge_changed", "SubscriptionDetail.Unanswered.ErrChanged" },
        { "SubscriptionAction", "platform.subscription.charge_still_awaited", "SubscriptionDetail.Unanswered.ErrStillAwaited" },
        { "SubscriptionAction", "platform.subscription.already_granted", "SubscriptionDetail.Sheet.ErrAlreadyGranted" },
        { "SubscriptionAction", "platform.subscription.cancellation_already_scheduled", "SubscriptionDetail.Sheet.ErrCancellationAlreadyScheduled" },
        { "SubscriptionAction", "platform.subscription.invoice_not_found", "SubscriptionDetail.Sheet.ErrInvoiceNotFound" },
        { "SubscriptionAction", "platform.subscription.invoice_already_confirmed", "SubscriptionDetail.Sheet.ErrInvoiceAlreadyConfirmed" },
        { "SubscriptionAction", "platform.subscription.cancelled_subscription_requires_resubscription", "SubscriptionDetail.Sheet.ErrCancelledRequiresResubscription" },
        { "SubscriptionAction", "platform.subscription.invoice_confirmer_required", "SubscriptionDetail.Sheet.ErrConfirmerRequired" },
        { "SubscriptionAction", "platform.subscription.suspended_by_operator", "SubscriptionDetail.Sheet.ErrSuspendedByOperator" },
        { "SubscriptionAction", "platform.subscription.not_suspended_by_operator", "SubscriptionDetail.Sheet.ErrNotSuspendedByOperator" },
        { "FeedbackQueue", "feedback.invalid_transition", "FeedbackQueue.ErrInvalidTransition" },
        { "FeedbackQueue", "feedback.not_found", "FeedbackQueue.ErrNotFound" },
        { "FeedbackQueue", "feedback.issue_number_invalid", "FeedbackQueue.ErrIssueNumber" },
        { "FeedbackQueue", "platform.audit_reason_required", "FeedbackQueue.ErrReasonRequired" },
        { "FeedbackQueue", "feedback.reply_not_wanted", "FeedbackQueue.ErrReplyNotWanted" },
        { "FeedbackQueue", "feedback.reply_no_channel", "FeedbackQueue.ErrReplyNoChannel" },
        { "FeedbackQueue", "feedback.reply_not_delivered", "FeedbackQueue.ErrReplyNotDelivered" },
        { "FeedbackQueue", "feedback.reply_text_required", "FeedbackQueue.ErrReplyText" },
        { "FeedbackQueue", "feedback.reply_text_too_long", "FeedbackQueue.ErrReplyTooLong" },
        { "FeedbackQueue", "feedback.hand_over_not_allowed", "FeedbackQueue.ErrHandOverNotAllowed" },
        { "FeedbackQueue", "feedback.already_handed_over", "FeedbackQueue.ErrAlreadyHandedOver" },
        { "FeedbackQueue", "feedback.hand_over_no_recipient", "FeedbackQueue.ErrHandOverNoRecipient" },
        { "SupportInbox", "tenant.reason_required", "SupportInbox.ErrReasonRequired" },
        { "SupportInbox", "conversations.message_empty", "SupportInbox.ErrMessageEmpty" },
        { "SupportInbox", "conversations.message_too_long", "SupportInbox.ErrMessageTooLong" },
        { "SupportInbox", "conversations.not_a_participant", "SupportInbox.ErrNotFound" },
        { "SupportInbox", "conversations.participant_deleted", "SupportInbox.ErrParticipantDeleted" },
        { "SupportInbox", "conversations.invalid_task_number", "SupportInbox.ErrTaskNumber" },
        { "SupportInbox", "operator.audit_failed", "SupportInbox.ErrAuditFailed" },
        { "SupportInbox", "platform.audit_reason_required", "SupportInbox.ErrReasonRequired" },
        { "SupportInbox", "feedback.not_found", "SupportInbox.ErrNotFound" },
        { "SupportInbox", "feedback.hand_over_not_allowed", "SupportInbox.ErrHandOverNotAllowed" },
        { "SupportInbox", "feedback.already_handed_over", "SupportInbox.ErrAlreadyHandedOver" },
        { "SupportInbox", "feedback.hand_over_no_recipient", "SupportInbox.ErrHandOverNoRecipient" },
        { "PaymentsSettings", "platform.pro_required", "PaymentsSettings.ErrProRequired" },
        { "PaymentsSettings", "payment.provider_already_connected", "PaymentsSettings.ErrAlreadyConnected" },
        { "PaymentsSettings", "payment.provider_not_connected", "PaymentsSettings.ErrNotConnected" },
        { "PaymentsSettings", "payment.credential_required", "PaymentsSettings.ErrCredentialRequired" },
        { "PaymentsSettings", "payment.liqpay_credential_invalid", "PaymentsSettings.ErrLiqPayCredentialInvalid" },
        { "PaymentsSettings", "payment.monobank_terminal_credential_invalid", "PaymentsSettings.ErrMonobankTerminalCredentialInvalid" },
        { "PaymentsSettings", "payment.monobank_terminal_token_rejected", "PaymentsSettings.ErrMonobankTerminalTokenRejected" },
        { "PaymentsSettings", "payment.monobank_terminal_verification_unavailable", "PaymentsSettings.ErrMonobankTerminalVerificationUnavailable" },
        { "PaymentsSettings", "payment.monobank_terminal_none_registered", "PaymentsSettings.ErrMonobankTerminalNoneRegistered" },
        { "PaymentsSettings", "payment.monobank_terminal_multiple_registered", "PaymentsSettings.ErrMonobankTerminalMultipleRegistered" },
        { "PaymentsSettings", "payment.payout_destination_invalid", "PaymentsSettings.ErrPayoutInvalid" },
        { "PaymentsSettings", "payment.provider_disconnect_blocked_pending_payments", "PaymentsSettings.ErrPendingPayments" },
        { "SignInProvider", "sign_in_provider.reason_required", "PlatformProviders.ErrReasonRequired" },
        { "SignInProvider", "sign_in_provider.already_verified", "PlatformProviders.ErrChanged" },
        { "SignInProvider", "sign_in_provider.not_verified", "PlatformProviders.ErrChanged" },
        { "SignInProvider", "sign_in_provider.concurrent_change", "PlatformProviders.ErrChanged" },
    };

    [Theory]
    [MemberData(nameof(Recorded))]
    public void EveryRecordedCode_ResolvesToItsRecordedKey(string table, string code, string key)
    {
        Assert.Equal(key, OperatorErrorKeys.KeyFor(Tables[table], code));
    }

    [Theory]
    [InlineData("PrivacyRequest")]
    [InlineData("SubscriptionAction")]
    [InlineData("FeedbackQueue")]
    [InlineData("SupportInbox")]
    [InlineData("PaymentsSettings")]
    [InlineData("SignInProvider")]
    public void ATable_HasNoRowThatWasNotRecorded(string table)
    {
        Assert.Equal(RecordedRowCounts[table], Tables[table].Count);
    }

    [Theory]
    [InlineData("PrivacyRequest")]
    [InlineData("SubscriptionAction")]
    [InlineData("FeedbackQueue")]
    [InlineData("SupportInbox")]
    [InlineData("PaymentsSettings")]
    [InlineData("SignInProvider")]
    public void AnUnknownEmptyOrMissingCode_HasNoKey_SoThePageTakesItsGenericText(string table)
    {
        Assert.Null(OperatorErrorKeys.KeyFor(Tables[table], "not_a_code"));
        Assert.Null(OperatorErrorKeys.KeyFor(Tables[table], ""));
        Assert.Null(OperatorErrorKeys.KeyFor(Tables[table], null));
    }

    [Fact]
    public void EveryKeyOfEveryTable_ExistsInTheNeutralAndTheUkrainianResourceItsPageReads()
    {
        var admin = Services.GetRequiredService<IStringLocalizer<AdminResource>>();
        var shared = Services.GetRequiredService<IStringLocalizer<SharedResource>>();
        var adminKeys = new[] { "PrivacyRequest", "SubscriptionAction", "FeedbackQueue", "SupportInbox", "SignInProvider" }
            .SelectMany(t => Tables[t].Values).Append(OperatorErrorKeys.SubscriptionActionGeneric).Distinct(StringComparer.Ordinal).ToList();
        var sharedKeys = Tables["PaymentsSettings"].Values.Append(OperatorErrorKeys.UnexpectedError).Append(OperatorErrorKeys.PaymentsGeneric)
            .Distinct(StringComparer.Ordinal).ToList();

        var previous = CultureInfo.CurrentUICulture;
        try
        {
            var missing = new List<string>();
            foreach (var (culture, label) in new[] { (CultureInfo.InvariantCulture, "neutral"), (new CultureInfo("uk"), "uk") })
            {
                CultureInfo.CurrentUICulture = culture;
                var inAdmin = admin.GetAllStrings(includeParentCultures: false).Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
                var inShared = shared.GetAllStrings(includeParentCultures: false).Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
                missing.AddRange(adminKeys.Where(k => !inAdmin.Contains(k)).Select(k => $"{label} AdminResource: {k}"));
                missing.AddRange(sharedKeys.Where(k => !inShared.Contains(k)).Select(k => $"{label} SharedResource: {k}"));
            }

            Assert.Empty(missing);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
