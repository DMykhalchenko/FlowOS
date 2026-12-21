// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Platform;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Billing;

/// <summary>
/// The platform operator's end of the subscription ledger — read every subscription, grant a discount on
/// one (#4571), and lift one (#4575). Separate from <see cref="ISubscriptionBillingClient"/>, which is a
/// SUBJECT's read of its own subscription: mixing the two on one client would put a PlatformAdmin-only
/// write next to a self-service read, the split <c>PrivacyRequestAdminClient</c> already draws for the
/// same reason.
/// </summary>
public interface ISubscriptionAdminClient
{
    Task<SubscriptionLedgerView> ListAsync(CancellationToken cancellationToken);

    Task<SubscriptionDiscountResult> GrantDiscountAsync(
        SubscriptionSubjectKind subjectKind,
        Guid subjectId,
        int percentOff,
        string reason,
        int? validForPeriods,
        OperatorContext @operator,
        CancellationToken cancellationToken);

    Task<SubscriptionDiscountResult> RemoveDiscountAsync(
        SubscriptionSubjectKind subjectKind,
        Guid subjectId,
        string reason,
        OperatorContext @operator,
        CancellationToken cancellationToken);

    // #5202 — issues a first-purchase or renewal invoice for the no-acquirer settlement path (ADR-0020,
    // #5163). The accepted-terms editions are resolved from IN FORCE here, never taken from the caller:
    // IssueSubscriptionInvoiceHandler's ShowsExactly rule requires an exact match, and the operator issuing
    // this invoice did not show the subject anything — a bank-transfer conversation did.
    Task<SubscriptionInvoiceResult> IssueInvoiceAsync(
        SubscriptionSubjectKind subjectKind,
        Guid subjectId,
        BillingPeriod period,
        string reference,
        OperatorContext @operator,
        CancellationToken cancellationToken);

    // ConfirmedBy is the caller's own identity, resolved by the page from AuthenticationState — never a
    // parameter a page could pass through unauthenticated (#5163's own authorization-boundary comment).
    Task<SubscriptionInvoiceResult> ConfirmInvoiceSettlementAsync(
        SubscriptionSubjectKind subjectKind,
        Guid subjectId,
        SubscriptionInvoiceId invoiceId,
        string confirmedBy,
        string reason,
        OperatorContext @operator,
        CancellationToken cancellationToken);

    // DEC-415 (#10646) — «Видати Pro» / «Призупинити Pro»: Admin only (the caller's gate), the reason mandatory and written to the audit in the same unit of work. A subject with no row is granted
    // by creating one; the domain's own refusals (platform.subscription.already_granted, invalid_transition, not_found, reason_required) come back as the code.
    Task<SubscriptionActionResult> GrantProAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, string reason, int? validForPeriods,
        OperatorContext @operator, CancellationToken cancellationToken);

    Task<SubscriptionActionResult> SuspendProAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, string reason,
        OperatorContext @operator, CancellationToken cancellationToken);

    // DEC-415 (#12388) — «Зняти призупинення»: the row an operator suspended returns by what is left of it, with no discount.
    Task<SubscriptionActionResult> LiftProSuspensionAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, string reason,
        OperatorContext @operator, CancellationToken cancellationToken);

    // #5983 — the invoice detail. Builds its own OperatorContext from operatorId (like
    // IStudiosAdminClient's per-section reads do): opening the detail is itself audited, unlike ListAsync.
    Task<SubscriptionReadResult<SubscriptionDetailView>> GetDetailAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, string operatorId, CancellationToken cancellationToken);

    // #5985/DEC-140 — the operator lifecycle actions on the detail page. Every one is Operator+, reason
    // required, and notifies the subject through the outbox (the domain event each already raises) — no
    // notify parameter here, unlike ConfirmInvoiceSettlementAsync's ConfirmedBy which the command itself needs.
    Task<SubscriptionActionResult> ExtendTrialAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, int days, string reason,
        OperatorContext @operator, CancellationToken cancellationToken);

    /// <summary>DEC-320 — the one «відстрочка» of a case of non-payment, 1–7 days, with a reason and an audit entry.</summary>
    Task<SubscriptionActionResult> GrantGraceAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, int days, string reason,
        OperatorContext @operator, CancellationToken cancellationToken);

    /// <summary>#12379 — records what happened to a charge the acquirer never answered.</summary>
    Task<SubscriptionActionResult> ResolveUnansweredChargeAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, string orderId, bool wentThrough, string reason,
        OperatorContext @operator, CancellationToken cancellationToken);

    Task<SubscriptionActionResult> RetryChargeAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, string reason,
        OperatorContext @operator, CancellationToken cancellationToken);

    Task<SubscriptionActionResult> StopDunningAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, string reason,
        OperatorContext @operator, CancellationToken cancellationToken);

    Task<SubscriptionActionResult> RestartDunningAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, string reason,
        OperatorContext @operator, CancellationToken cancellationToken);

    // Cancel — Operator+, but only on the subject's own written request (DEC-140); the reason's label
    // carries that requirement (the domain cannot verify it), same as CancelSubscriptionByOperatorCommand.
    Task<SubscriptionActionResult> CancelAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, string reason,
        OperatorContext @operator, CancellationToken cancellationToken);
}

/// <summary>
/// A read that can be a legitimate absence (<c>Value is null</c>, <c>Ok</c>) as well as a failure
/// (<c>Error</c>) — the same three-way shape <c>StudiosResult&lt;T&gt;</c> gives the studio detail's own
/// section reads.
/// </summary>
public sealed record SubscriptionReadResult<T>(T? Value, string? Error)
{
    public bool Ok => Error is null;

    public static SubscriptionReadResult<T> Success(T? value) => new(value, null);

    public static SubscriptionReadResult<T> Fail(string error) => new(default, error);
}

/// <summary>The masked card-on-file, for display only — never the token or its hash (#5983).</summary>
public sealed record SubscriptionDetailPaymentMethod(
    BillingProvider Provider, string Brand, string Last4, BillingPaymentMethodStatus Status,
    DateTimeOffset SavedAt, DateTimeOffset? RevokedAt);

/// <summary>One invoice, flattened for display — same fields the ledger's own pending-invoice line uses.</summary>
public sealed record SubscriptionDetailInvoice(
    SubscriptionInvoiceId Id, string Reference, long AmountKopecks, BillingPeriod Period,
    SubscriptionInvoiceStatus Status, DateTimeOffset IssuedAt, string? ConfirmedBy, DateTimeOffset? ConfirmedAt);

/// <summary>One signing request, masked — never the signature proof or the signer's tax id (#5983).</summary>
public sealed record SubscriptionDetailSigningRequest(
    DocumentKind Kind, SigningStatus Status, DateTimeOffset RequestedAt, DateTimeOffset? FinalizedAt, string? FailureReason);

public sealed record SubscriptionDetailView(
    SubscriptionSubjectKind SubjectKind,
    Guid SubjectId,
    string? SubjectLabel,
    SubscriptionViewState State,
    SubscriptionPlan Plan,
    BillingPeriod Period,
    DateTimeOffset StartedAt,
    DateTimeOffset? TrialEndsAt,
    DateTimeOffset? CurrentPeriodEndsAt,
    DateTimeOffset? CancelledAt,
    bool CancelRequested,
    int DunningAttempt,
    DateTimeOffset? NextChargeAt,
    bool ChargeInFlight,
    string? InFlightCallbackStatus,
    DateTimeOffset? InFlightCallbackAt,
    IReadOnlyList<SubscriptionDetailInvoice> Invoices,
    bool InvoicesTruncated,
    SubscriptionDetailPaymentMethod? PaymentMethod,
    IReadOnlyList<SubscriptionDetailSigningRequest> SigningRequests,
    bool SigningRequestsTruncated,
    // #5985/DEC-140 — the two facts that decide which operator action keys the page can even offer:
    // ExtendTrial refuses a second call, and Stop/RestartDunning are mutually exclusive on this flag.
    bool TrialExtended,
    bool DunningHeld,
    // DEC-320 — the «відстрочка»: the day it ends (kept after it lapses, so the page can say it was given), whether this case of non-payment has used its one,
    // and whether the operator took Pro back by hand (a grace does not answer that).
    DateTimeOffset? GraceUntil = null,
    bool GraceGrantedInCase = false,
    bool SuspendedByOperator = false,
    // #12379 — the charge now in flight: the order the operator looks up in the acquirer's cabinet, and when it was started.
    string? PendingChargeOrderId = null,
    DateTimeOffset? ChargeInitiatedAt = null)
{
    public bool HasPaymentMethod => PaymentMethod is not null;
}

/// <summary>
/// The ledger rows, and whether the query's bound cut the list short — carried through rather than
/// dropped here, so the page can say «showing the first N» instead of reporting a truncated count as a
/// total (a dropped row is most likely an old comp).
/// </summary>
public sealed record SubscriptionLedgerView(IReadOnlyList<SubscriptionLedgerRow> Rows, bool Truncated);

/// <summary>Either the grant landed, or the aggregate's own dot-namespaced key the page localizes.</summary>
public sealed record SubscriptionDiscountResult(bool Success, string? ErrorCode)
{
    public static SubscriptionDiscountResult Ok() => new(true, null);

    public static SubscriptionDiscountResult Fail(string errorCode) => new(false, errorCode);
}

/// <summary>#5202 — either the issue/confirm landed, or the aggregate's own dot-namespaced key.</summary>
public sealed record SubscriptionInvoiceResult(bool Success, string? ErrorCode)
{
    public static SubscriptionInvoiceResult Ok() => new(true, null);

    public static SubscriptionInvoiceResult Fail(string errorCode) => new(false, errorCode);
}

/// <summary>#5985/DEC-140 — either an operator lifecycle action landed, or the domain's own dot-namespaced key.</summary>
public sealed record SubscriptionActionResult(bool Success, string? ErrorCode)
{
    public static SubscriptionActionResult Ok() => new(true, null);

    public static SubscriptionActionResult Fail(string errorCode) => new(false, errorCode);
}

/// <summary>
/// One ledger row: the subscription, plus the label that says WHOSE it is.
/// </summary>
/// <remarks>
/// <see cref="SubjectLabel"/> is null when the subject can no longer be resolved — a deleted studio or
/// account. The page renders its own italic «видалений суб'єкт» for that; the raw <see cref="SubjectId"/>
/// is carried only so the grant can address the row, and is never rendered (page-canon §8).
/// </remarks>
public sealed record SubscriptionLedgerRow(
    SubscriptionSubjectKind SubjectKind,
    Guid SubjectId,
    string? SubjectLabel,
    SubscriptionViewState State,
    DateTimeOffset? TrialEndsAt,
    DateTimeOffset? CurrentPeriodEndsAt,
    DateTimeOffset? CancelledAt,
    int? DiscountPercentOff,
    string? DiscountReason,
    int? DiscountRemainingPeriods,
    IReadOnlyList<AcceptedLegalDocument> AcceptedTerms,
    DateTimeOffset? TermsAcceptedAt,
    string? TermsAcceptanceOrderId,
    // #5202 — the one Issued-and-unconfirmed invoice, if any (IssueInvoice refuses a second open one).
    SubscriptionInvoiceId? PendingInvoiceId,
    string? PendingInvoiceReference,
    long? PendingInvoiceAmountKopecks,
    DateTimeOffset? ChargeInitiatedAt = null)
{
    public bool HasDiscount => DiscountPercentOff is not null;

    // #4917 — empty (never null) on a historical row: no acceptance to show is honest, not a gap.
    public bool HasAcceptedTerms => AcceptedTerms.Count > 0;

    public bool HasPendingInvoice => PendingInvoiceId is not null;
}
