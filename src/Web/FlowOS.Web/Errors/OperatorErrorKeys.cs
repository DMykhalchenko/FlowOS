// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Errors;

// #11443 — the code → text maps of the operator and settings screens, as data. PrivacyRequestsPage.MapError, SubscriptionDetailPage.MapActionError,
// FeedbackQueuePage.MapError and PaymentsSettingsBody.MapError were `switch` expressions whose arms were rows, not decisions (complexity 39 to 61 on
// the coverage report's Risk Hotspots, three of them at 0 to 30 % coverage), and a code nobody tested fell to a default nobody named. A table is read
// by OperatorErrorKeysTests row by row; the page asks it for the key of a code and then for the text of that key, and a code it does not name
// takes the page's generic text, as before.
//
// The value is a key of the resource the page reads it from: AdminResource for the first three, SharedResource for the payments body.
internal static class OperatorErrorKeys
{
    // The defaults the pages fall back to when a code has no row of its own.
    internal const string UnexpectedError = "Common.UnexpectedError";        // SharedResource — PrivacyRequestsPage, FeedbackQueuePage
    internal const string SubscriptionActionGeneric = "SubscriptionDetail.Sheet.ErrGeneric";  // AdminResource
    internal const string PaymentsGeneric = "PaymentsSettings.ErrGeneric";  // SharedResource

    internal static string? KeyFor(IReadOnlyDictionary<string, string> table, string? code) =>
        code is not null && table.TryGetValue(code, out var key) ? key : null;

    // AdminResource
    internal static readonly IReadOnlyDictionary<string, string> PrivacyRequest = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["platform.audit_reason_required"] = "PrivacyQueue.ErrReasonRequired",
        ["privacy.steps_incomplete"] = "PrivacyQueue.ErrStepsIncomplete",
        ["privacy.step_already_done"] = "PrivacyQueue.ErrAlreadyResolved",
        ["privacy.reminder_already_sent_today"] = "PrivacyQueue.ErrReminderHeld",
        ["privacy.step_count_invalid"] = "PrivacyQueue.ErrStepCount",
        ["privacy.step_count_regressed"] = "PrivacyQueue.ErrStepCount",
        ["privacy.rejection_reason_required"] = "PrivacyQueue.ErrReasonRequired",
        ["privacy.export_artifact_required"] = "PrivacyQueue.ErrArtifactRequired",
        ["privacy.request_already_resolved"] = "PrivacyQueue.ErrAlreadyResolved",
        ["privacy.request_not_found"] = "PrivacyQueue.ErrNotFound",
    };

    // AdminResource. Same shape as SubscriptionsPage.MapError: an explicit mapping per code this UI can actually provoke, never a generic
    // "Errors.<code>" lookup — a code this UI cannot cause falls through to the generic key.
    internal static readonly IReadOnlyDictionary<string, string> SubscriptionAction = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["platform.subscription.not_found"] = "SubscriptionDetail.Sheet.ErrNotFound",
        ["platform.subscription.invalid_transition"] = "SubscriptionDetail.Sheet.ErrInvalidTransition",
        ["platform.subscription.reason_required"] = "SubscriptionDetail.Sheet.ErrReasonRequired",
        ["platform.subscription.trial_already_extended"] = "SubscriptionDetail.Sheet.ErrTrialAlreadyExtended",
        ["platform.subscription.trial_extension_days_invalid"] = "SubscriptionDetail.Sheet.ErrDaysInvalid",
        ["platform.subscription.grace_already_granted"] = "SubscriptionDetail.Sheet.ErrGraceAlreadyGranted",
        ["platform.subscription.grace_days_invalid"] = "SubscriptionDetail.Sheet.ErrGraceDaysInvalid",
        ["platform.subscription.charge_already_in_flight"] = "SubscriptionDetail.Sheet.ErrChargeInFlight",
        ["platform.subscription.dunning_held"] = "SubscriptionDetail.Sheet.ErrDunningHeld",
        ["platform.subscription.dunning_already_held"] = "SubscriptionDetail.Sheet.ErrDunningAlreadyHeld",
        ["platform.subscription.dunning_not_held"] = "SubscriptionDetail.Sheet.ErrDunningNotHeld",
        ["platform.subscription.charge_changed"] = "SubscriptionDetail.Unanswered.ErrChanged",
        ["platform.subscription.charge_still_awaited"] = "SubscriptionDetail.Unanswered.ErrStillAwaited",
        ["platform.subscription.already_granted"] = "SubscriptionDetail.Sheet.ErrAlreadyGranted",
        ["platform.subscription.cancellation_already_scheduled"] = "SubscriptionDetail.Sheet.ErrCancellationAlreadyScheduled",
        // #6063 — ConfirmInvoiceSettlementAsync's own refusals, reachable only through ConfirmSettlement.
        ["platform.subscription.invoice_not_found"] = "SubscriptionDetail.Sheet.ErrInvoiceNotFound",
        ["platform.subscription.invoice_already_confirmed"] = "SubscriptionDetail.Sheet.ErrInvoiceAlreadyConfirmed",
        ["platform.subscription.cancelled_subscription_requires_resubscription"] = "SubscriptionDetail.Sheet.ErrCancelledRequiresResubscription",
        ["platform.subscription.invoice_confirmer_required"] = "SubscriptionDetail.Sheet.ErrConfirmerRequired",
        ["platform.subscription.suspended_by_operator"] = "SubscriptionDetail.Sheet.ErrSuspendedByOperator",
        ["platform.subscription.not_suspended_by_operator"] = "SubscriptionDetail.Sheet.ErrNotSuspendedByOperator",
    };

    // AdminResource
    internal static readonly IReadOnlyDictionary<string, string> FeedbackQueue = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["feedback.invalid_transition"] = "FeedbackQueue.ErrInvalidTransition",
        ["feedback.not_found"] = "FeedbackQueue.ErrNotFound",
        ["feedback.issue_number_invalid"] = "FeedbackQueue.ErrIssueNumber",
        ["platform.audit_reason_required"] = "FeedbackQueue.ErrReasonRequired",
        ["feedback.reply_not_wanted"] = "FeedbackQueue.ErrReplyNotWanted",
        ["feedback.reply_no_channel"] = "FeedbackQueue.ErrReplyNoChannel",
        ["feedback.reply_not_delivered"] = "FeedbackQueue.ErrReplyNotDelivered",
        ["feedback.reply_text_required"] = "FeedbackQueue.ErrReplyText",
        ["feedback.reply_text_too_long"] = "FeedbackQueue.ErrReplyTooLong",
        ["feedback.hand_over_not_allowed"] = "FeedbackQueue.ErrHandOverNotAllowed",
        ["feedback.already_handed_over"] = "FeedbackQueue.ErrAlreadyHandedOver",
        ["feedback.hand_over_no_recipient"] = "FeedbackQueue.ErrHandOverNoRecipient",
    };

    // AdminResource — the acts of the «Звернення» queue (D52-X41): a code this screen can provoke, one row each.
    internal static readonly IReadOnlyDictionary<string, string> SupportInbox = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["tenant.reason_required"] = "SupportInbox.ErrReasonRequired",
        ["conversations.message_empty"] = "SupportInbox.ErrMessageEmpty",
        ["conversations.message_too_long"] = "SupportInbox.ErrMessageTooLong",
        ["conversations.not_a_participant"] = "SupportInbox.ErrNotFound",
        ["conversations.participant_deleted"] = "SupportInbox.ErrParticipantDeleted",
        ["conversations.invalid_task_number"] = "SupportInbox.ErrTaskNumber",
        ["operator.audit_failed"] = "SupportInbox.ErrAuditFailed",
        ["platform.audit_reason_required"] = "SupportInbox.ErrReasonRequired",
        ["feedback.not_found"] = "SupportInbox.ErrNotFound",
        ["feedback.hand_over_not_allowed"] = "SupportInbox.ErrHandOverNotAllowed",
        ["feedback.already_handed_over"] = "SupportInbox.ErrAlreadyHandedOver",
        ["feedback.hand_over_no_recipient"] = "SupportInbox.ErrHandOverNoRecipient",
    };

    // SharedResource
    internal static readonly IReadOnlyDictionary<string, string> PaymentsSettings = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        // #4337 — the client's own Pro refusal. Reachable only if the entitlement changed between the render
        // and the click (or if a caller reached the client past this body), so it is an honest inline error
        // rather than a state the UI is expected to show.
        ["platform.pro_required"] = "PaymentsSettings.ErrProRequired",
        ["payment.provider_already_connected"] = "PaymentsSettings.ErrAlreadyConnected",
        ["payment.provider_not_connected"] = "PaymentsSettings.ErrNotConnected",
        ["payment.credential_required"] = "PaymentsSettings.ErrCredentialRequired",
        ["payment.liqpay_credential_invalid"] = "PaymentsSettings.ErrLiqPayCredentialInvalid",
        ["payment.monobank_terminal_credential_invalid"] = "PaymentsSettings.ErrMonobankTerminalCredentialInvalid",
        ["payment.monobank_terminal_token_rejected"] = "PaymentsSettings.ErrMonobankTerminalTokenRejected",
        ["payment.monobank_terminal_verification_unavailable"] = "PaymentsSettings.ErrMonobankTerminalVerificationUnavailable",
        ["payment.monobank_terminal_none_registered"] = "PaymentsSettings.ErrMonobankTerminalNoneRegistered",
        ["payment.monobank_terminal_multiple_registered"] = "PaymentsSettings.ErrMonobankTerminalMultipleRegistered",
        ["payment.payout_destination_invalid"] = "PaymentsSettings.ErrPayoutInvalid",
        ["payment.provider_disconnect_blocked_pending_payments"] = "PaymentsSettings.ErrPendingPayments",
    };

    // AdminResource — «Позначити перевіреним» / «Зняти перевірку» on /platform/integrations (DEC-321, #7585).
    internal static readonly IReadOnlyDictionary<string, string> SignInProvider = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["sign_in_provider.reason_required"] = "PlatformProviders.ErrReasonRequired",
        ["sign_in_provider.already_verified"] = "PlatformProviders.ErrChanged",
        ["sign_in_provider.not_verified"] = "PlatformProviders.ErrChanged",
        ["sign_in_provider.concurrent_change"] = "PlatformProviders.ErrChanged",
    };
}
