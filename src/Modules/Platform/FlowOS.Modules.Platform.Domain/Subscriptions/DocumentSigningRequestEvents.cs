// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// Raised on the DocumentSigningRequest aggregate (#4507). Carry ids + subject, not the whole aggregate,
// matching every other Subscription-family event.

public sealed record DocumentSigningRequested(
    DocumentSigningRequestId RequestId, SubscriptionId SubscriptionId, SubscriptionSubject Subject,
    DocumentKind Kind, int DocumentVersion, SubscriptionInvoiceId? InvoiceId, DateTimeOffset RequestedAt);

public sealed record SigningSessionStarted(
    DocumentSigningRequestId RequestId, SubscriptionId SubscriptionId, SignatureProvider Provider, DateTimeOffset At);

public sealed record DocumentSigned(
    DocumentSigningRequestId RequestId, SubscriptionId SubscriptionId, SubscriptionSubject Subject,
    DocumentKind Kind, SubscriptionInvoiceId? InvoiceId, SignatureProvider Provider,
    string CertificateSubject, DateTimeOffset SignedAt);

public sealed record SignatureVerificationFailed(
    DocumentSigningRequestId RequestId, SubscriptionId SubscriptionId, string Reason, DateTimeOffset At);

public sealed record SigningRetryStarted(
    DocumentSigningRequestId RequestId, SubscriptionId SubscriptionId, SignatureProvider Provider,
    int AttemptCount, DateTimeOffset At);

public sealed record SigningRequestExpired(
    DocumentSigningRequestId RequestId, SubscriptionId SubscriptionId, DateTimeOffset At);

public sealed record SigningRequestCancelled(
    DocumentSigningRequestId RequestId, SubscriptionId SubscriptionId, string Reason, DateTimeOffset At);
