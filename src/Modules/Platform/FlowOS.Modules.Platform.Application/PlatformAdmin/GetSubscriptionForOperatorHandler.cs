// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.PlatformAdmin;

public sealed record GetSubscriptionForOperatorQuery(OperatorContext Operator, SubscriptionSubjectKind SubjectKind, Guid SubjectId);

/// <summary>The invoice detail's read model (#5983) — everything the ledger row's one line cannot show.</summary>
/// <remarks>
/// <paramref name="PaymentMethod"/> is null when the subject never saved a card (a no-card trial, or one
/// that lapsed before converting) — a fact, not a failed lookup. <paramref name="InFlightCallback"/> is
/// null whenever no charge is currently in flight, OR one is but nothing has been recorded for its order id
/// yet; it is never a history — see the spec's own *Discrepancies* for why <c>ProcessedBillingCallback</c>
/// cannot support one.
/// </remarks>
public sealed record SubscriptionOperatorDetail(
    Subscription Subscription,
    IReadOnlyList<SubscriptionInvoice> Invoices,
    bool InvoicesTruncated,
    BillingPaymentMethod? PaymentMethod,
    IReadOnlyList<DocumentSigningRequest> SigningRequests,
    bool SigningRequestsTruncated,
    BillingCallbackRecord? InFlightCallback);

/// <summary>
/// One subscription, composed entirely from the Platform module's own aggregates (#5983) — unlike the
/// studio detail, nothing here crosses a module boundary, so this is one query, not several the Web layer
/// composes. A subject with no subscription writes NO audit entry: nothing was opened.
/// </summary>
public sealed class GetSubscriptionForOperatorHandler
{
    public const int InvoiceCap = 100;
    public const int SigningRequestCap = 100;

    private readonly ISubscriptionRepository _subscriptions;
    private readonly IBillingPaymentMethodRepository _paymentMethods;
    private readonly IDocumentSigningRequestRepository _signingRequests;
    private readonly IBillingCallbackLog _callbacks;
    private readonly OperatorAuditTrail _trail;

    public GetSubscriptionForOperatorHandler(
        ISubscriptionRepository subscriptions,
        IBillingPaymentMethodRepository paymentMethods,
        IDocumentSigningRequestRepository signingRequests,
        IBillingCallbackLog callbacks,
        OperatorAuditTrail trail)
    {
        _subscriptions = subscriptions;
        _paymentMethods = paymentMethods;
        _signingRequests = signingRequests;
        _callbacks = callbacks;
        _trail = trail;
    }

    public async Task<SubscriptionOperatorDetail?> HandleAsync(
        GetSubscriptionForOperatorQuery query, CancellationToken cancellationToken)
    {
        var subject = new SubscriptionSubject(query.SubjectKind, query.SubjectId);
        var subscription = await _subscriptions.FindBySubjectAsync(subject, cancellationToken).ConfigureAwait(false);
        if (subscription is null)
            return null;

        var invoices = subscription.Invoices.OrderByDescending(i => i.IssuedAt).ThenBy(i => i.Id).ToList(); // #11449
        var invoicesTruncated = invoices.Count > InvoiceCap;
        if (invoicesTruncated)
            invoices = invoices.Take(InvoiceCap).ToList();

        var paymentMethod = subscription.PaymentMethodId is { } methodId
            ? await _paymentMethods.FindByIdAsync(methodId, cancellationToken).ConfigureAwait(false)
            : null;

        var allSigning = await _signingRequests
            .ListBySubscriptionIdAsync(subscription.Id, SigningRequestCap + 1, cancellationToken)
            .ConfigureAwait(false);
        var signingTruncated = allSigning.Count > SigningRequestCap;
        var signing = signingTruncated ? allSigning.Take(SigningRequestCap).ToList() : allSigning;

        // Only while a charge is armed right now — PendingChargeOrderId is cleared the moment it resolves,
        // so there is nothing to look up once it has (the whole reason this is a proxy, not a history).
        var callback = subscription.PendingChargeOrderId is { } orderId
            ? await _callbacks.FindLatestByOrderIdAsync(orderId, cancellationToken).ConfigureAwait(false)
            : null;

        // Every read has succeeded and nothing has been returned yet: the opening is recorded now, so a
        // failed read leaves no entry for a view the operator never saw (ADR-0022's fail-closed rule).
        await ReadAudit.RunAsync(() => _trail.RecordOpenAsync(
            query.Operator,
            OperatorAuditActions.SubscriptionsOpen,
            OperatorAuditSubjectKind.Subscription,
            subject.Id,
            subject.Kind == SubscriptionSubjectKind.Studio ? subject.Id : null,
            cancellationToken)).ConfigureAwait(false);

        return new SubscriptionOperatorDetail(
            subscription, invoices, invoicesTruncated, paymentMethod, signing, signingTruncated, callback);
    }
}
