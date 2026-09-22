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
}
