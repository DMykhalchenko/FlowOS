// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Audit;

// The dot-namespaced action keys of the operator audit trail (ADR-0022 §1). One place, so the key an
// action WRITES and the key the audit-log page FILTERS BY cannot drift apart. `platform.<area>.<verb>`.
public static class OperatorAuditActions
{
    public const string UsersLookup = "platform.users.lookup";
    public const string UsersOpen = "platform.users.open";
    public const string UsersLock = "platform.users.lock";
    public const string UsersUnlock = "platform.users.unlock";
    // #10222 / DEC-401 — the review account, made and ended by an operator through the host command.
    public const string UsersReviewAccountCreate = "platform.users.review_account_create";
    public const string UsersReviewAccountRevoke = "platform.users.review_account_revoke";
    public const string UsersSessionsEnd = "platform.users.sessions_end";
    public const string UsersInternalMark = "platform.users.internal_mark";
    public const string UsersInternalClear = "platform.users.internal_clear";
    // #5975, action B — the independent Telegram-binding revoke, distinct from the merge (A).
    public const string UsersTelegramRevoke = "platform.users.telegram_revoke";
    // #5975, action A / DEC-137 — the account merge itself (the Platform-local step of it).
    public const string UsersMerge = "platform.users.merge";
    // #7005 / DEC-137 §4a — releasing the phone key of a proven-empty, role-less duplicate.
    public const string UsersReleaseKeys = "platform.users.release_keys";
    public const string StudiosSearch = "platform.studios.search";
    public const string StudiosOpen = "platform.studios.open";
    // #7555, D52-X40, DEC-425 — an operator wrote to a studio's owners and administrators in the space's thread «Підтримка FlowOS»; the reason is the entry's.
    public const string StudiosWriteToOwner = "platform.studios.write_to_owner";

    // D52-X41, DEC-425 — an operator answered, closed, or linked an issue to a support thread «Підтримка FlowOS»; the reason is the entry's.
    public const string SupportReply = "platform.support.reply";
    public const string SupportClose = "platform.support.close";
    public const string SupportLinkTask = "platform.support.link_task";

    public const string TenantsSuspend = "platform.tenants.suspend";
    public const string TenantsActivate = "platform.tenants.activate";
    public const string TenantsDeactivate = "platform.tenants.deactivate";
    public const string TenantsSettingsUpdate = "platform.tenants.settings_update";

    public const string PractitionersSearch = "platform.practitioners.search";
    public const string PractitionersSuspend = "platform.practitioners.suspend";
    // #12075 — the exit from a suspension (Suspended → Draft).
    public const string PractitionersReinstate = "platform.practitioners.reinstate";

    // #13552, DEC-425 — an operator wrote to a teacher in their thread «Підтримка FlowOS»; the reason is the entry's.
    public const string PractitionersWrite = "platform.practitioners.write";

    // #12136 — an operator deleted a person-scoped media file no stored row named; one entry per file, the person as subject.
    public const string MediaOrphansDelete = "platform.media.orphans_delete";
    public const string PractitionersCatalogueHide = "platform.practitioners.catalogue_hide";
    public const string PractitionersCatalogueClear = "platform.practitioners.catalogue_clear";
    public const string PractitionersOwnDisciplineTakedown = "platform.practitioners.own_discipline_takedown";

    // DEC-321 (#7585) — the platform flag «verified» of an outside sign-in provider, set and taken back with a reason.
    public const string SignInProviderVerify = "platform.integrations.sign_in_verify";
    public const string SignInProviderWithdraw = "platform.integrations.sign_in_withdraw";

    // DEC-321 (#7585 layer 4) — «Перевірити зʼєднання» asked an outside service; light by the owner's ruling: who, which service, when.
    public const string ProviderConnectionCheck = "platform.integrations.connection_check";

    public const string PrivacyComplete = "platform.privacy.complete";
    public const string PrivacyReject = "platform.privacy.reject";

    // DEC-326 (#7594): the person withdrew their own request; the entry's actor is that person.
    public const string PrivacyCancel = "platform.privacy.cancel";

    // DEC-303 / DEC-306 (#7556) — every step of an account-deletion request is an entry of its own.
    public const string PrivacyStepConfirmed = "platform.privacy.step_confirmed";
    public const string PrivacyStepFound = "platform.privacy.step_found";
    public const string PrivacyStepSpacesNotified = "platform.privacy.step_spaces_notified";
    public const string PrivacySpacesReminded = "platform.privacy.spaces_reminded";
    public const string PrivacyStepExecuted = "platform.privacy.step_executed";

    public const string ConversionLeadsAnswer = "platform.conversion_leads.answer";
    public const string ConversionLeadsDismiss = "platform.conversion_leads.dismiss";
    public const string ConversionLeadsScheduleMoved = "platform.conversion_leads.schedule_moved";
    public const string ConversionLeadsBookingShown = "platform.conversion_leads.booking_shown";
    public const string ConversionLeadsSpaceCreated = "platform.conversion_leads.space_created";
    public const string ConversionLeadsRevealContact = "platform.conversion_leads.reveal_contact";

    public const string FeedbackStart = "platform.feedback.start";
    public const string FeedbackResolve = "platform.feedback.resolve";
    public const string FeedbackLinkIssue = "platform.feedback.link_issue";
    public const string FeedbackReply = "platform.feedback.reply";
    public const string FeedbackHandOver = "platform.feedback.hand_over";

    public const string SubscriptionsDiscountGrant = "platform.subscriptions.discount_grant";
    public const string SubscriptionsDiscountRemove = "platform.subscriptions.discount_remove";
    public const string SubscriptionsInvoiceIssue = "platform.subscriptions.invoice_issue";
    public const string SubscriptionsInvoiceConfirm = "platform.subscriptions.invoice_confirm";
    public const string SubscriptionsOpen = "platform.subscriptions.open";

    // #5985/DEC-140 — the operator lifecycle actions on a subscription.
    public const string SubscriptionsTrialExtend = "platform.subscriptions.trial_extend";
    public const string SubscriptionsChargeRetry = "platform.subscriptions.charge_retry";
    public const string SubscriptionsGraceGrant = "platform.subscriptions.grace_grant";
    public const string SubscriptionsDunningStop = "platform.subscriptions.dunning_stop";
    public const string SubscriptionsDunningRestart = "platform.subscriptions.dunning_restart";
    public const string SubscriptionsCancel = "platform.subscriptions.cancel";
    // #12379 — the operator records what happened to a charge the acquirer never answered.
    public const string SubscriptionsChargeSettle = "platform.subscriptions.charge_settle";
    public const string SubscriptionsChargeReject = "platform.subscriptions.charge_reject";

    // DEC-415 (#10646) — the operator grants and suspends Pro.
    public const string SubscriptionsProGrant = "platform.subscriptions.pro_grant";
    public const string SubscriptionsProSuspend = "platform.subscriptions.pro_suspend";
    public const string SubscriptionsProLift = "platform.subscriptions.pro_lift";

    // #13021 — the operator's acts on a third-party developer account.
    public const string DevelopersVerify = "platform.developers.verify";
    public const string DevelopersSuspend = "platform.developers.suspend";
    public const string DevelopersReinstate = "platform.developers.reinstate";

    // #13021 — the operator's decisions on a submitted app version.
    public const string AppsVersionApprove = "platform.apps.version_approve";
    public const string AppsVersionReject = "platform.apps.version_reject";

    // #13021 — the operator's violation reports and decisions on an app.
    public const string AppsReportFile = "platform.apps.report_file";
    public const string AppsReportDismiss = "platform.apps.report_dismiss";
    public const string AppsReportClear = "platform.apps.report_clear";
    public const string AppsReportRevoke = "platform.apps.report_revoke";

    public const string LegalPublish = "platform.legal.publish";

    public const string RolesGrant = "platform.roles.grant";
    public const string RolesRevoke = "platform.roles.revoke";
    public const string RolesOpen = "platform.roles.open";

    public const string AuditView = "platform.audit.view";
    public const string RetentionSweep = "platform.audit.retention_sweep";

    // #5987 — operator-initiated requeue of a stuck outbox message.
    public const string OutboxRequeue = "platform.outbox.requeue";

    // DEC-305 / DEC-306 (#7559) — «Повторити зараз» and «Відкинути» on a failed notification delivery.
    public const string NotificationRetry = "platform.notifications.retry";
    public const string NotificationDiscard = "platform.notifications.discard";
}
