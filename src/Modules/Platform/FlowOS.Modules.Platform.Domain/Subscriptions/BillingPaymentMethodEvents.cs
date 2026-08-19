// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// Raised on the BillingPaymentMethod aggregate (#3180b). Like every card-on-file event, they carry NO
// RecurringToken — the token must never leave the aggregate via an event, query, DTO or log (the platform
// mirror of Payments' INV-PAY-006). Only the id, subject and safe display cross the boundary.

public sealed record BillingMethodSaved(
    BillingPaymentMethodId MethodId, SubscriptionSubject Subject, BillingProvider Provider,
    CardDisplay Display, DateTimeOffset At);

public sealed record BillingMethodRevoked(
    BillingPaymentMethodId MethodId, SubscriptionSubject Subject, DateTimeOffset At);

// GDPR erasure — the token is destroyed while the audit row (who, when, which brand) is preserved.
public sealed record BillingMethodTokenErased(
    BillingPaymentMethodId MethodId, SubscriptionSubject Subject, DateTimeOffset At);
