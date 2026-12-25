// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Audit;

// What an operator audit entry is about. Persisted as a STRING (see PlatformDbContext), so adding or
// reordering a value is not a storage contract — unlike an ordinal enum, nothing here is append-only.
public enum OperatorAuditSubjectKind
{
    User,
    Studio,
    Practitioner,
    PrivacyRequest,
    ConversionLead,
    FeedbackSubmission,
    Subscription,
    SubscriptionInvoice,
    LegalDocument,
    Role,
    AuditLog,
    // #5987 — an operator-initiated outbox requeue.
    OutboxMessage,
    // D52-X41 — a support thread «Підтримка FlowOS» an operator answered, closed or linked to an issue.
    SupportThread,
    // DEC-305 (#7559) — one notification delivery an operator retried or discarded.
    NotificationRequest,
    // DEC-321 (#7585) — an outside sign-in provider whose platform flag «verified» an operator changed.
    SignInProvider,
    // DEC-321 (#7585 layer 4) — an outside service an operator checked the connection to.
    IntegrationProvider,
    // #13021 — a third-party developer account.
    Developer,
    // #13021 — a third-party app.
    App,
}
