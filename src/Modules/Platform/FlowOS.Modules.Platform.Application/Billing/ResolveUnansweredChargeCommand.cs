// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Billing;

// #12379 — a charge the acquirer never answered stays in flight for ever when it cannot be re-queried. The operator reads
// the merchant cabinet and records what happened (board PlatformSubsChargeStuck). OrderId is the charge on the operator's
// screen, so a charge started since then is never resolved by an old look.
public sealed record ResolveUnansweredChargeCommand(
    OperatorContext Operator, SubscriptionSubject Subject, string OrderId, bool WentThrough, string Reason);

public sealed class ResolveUnansweredChargeHandler
{
    // The operator's halves of the (order_id, status) dedup key, apart from every acquirer status word.
    internal const string WentThroughKey = "operator:went_through";
    private const string DidNotGoThroughKey = "operator:did_not_go_through";

    private readonly ReconcileBillingWebhookHandler _reconcile;
    private readonly OperatorAuditTrail _audit;

    public ResolveUnansweredChargeHandler(ReconcileBillingWebhookHandler reconcile, OperatorAuditTrail audit)
    {
        _reconcile = reconcile;
        _audit = audit;
    }

    public Task HandleAsync(ResolveUnansweredChargeCommand command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var reason = SubscriptionOperatorActionRules.RequireReason(command.Reason);
        var result = command.WentThrough
            ? new BillingCallbackResult(command.OrderId, WentThroughKey, BillingChargeOutcome.Success)
            : new BillingCallbackResult(command.OrderId, DidNotGoThroughKey, BillingChargeOutcome.Failure);
        var action = command.WentThrough
            ? OperatorAuditActions.SubscriptionsChargeSettle
            : OperatorAuditActions.SubscriptionsChargeReject;

        return _reconcile.ReconcileOperatorWordAsync(
            result,
            subscription =>
            {
                if (subscription.Subject != command.Subject || subscription.PendingChargeOrderId != command.OrderId)
                    throw new InvalidOperationException("platform.subscription.charge_changed");
                if (!SubscriptionOperatorActionRules.IsChargeUnanswered(subscription.ChargeInitiatedAt, now))
                    throw new InvalidOperationException("platform.subscription.charge_still_awaited");

                _audit.StageSubscriptionChange(command.Operator, action, command.Subject, reason);
            },
            cancellationToken);
    }
}
