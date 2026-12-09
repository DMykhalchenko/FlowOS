using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Web.Billing;

namespace FlowOS.Tests.Component;

// Shared by SubscriptionLedgerPageTests and SubscriptionDetailPageTests — one fake for both surfaces this
// client serves, rather than two near-identical copies (moved out of SubscriptionLedgerPageTests, #5983).
internal sealed class FakeSubscriptionAdminClient : ISubscriptionAdminClient
{
    public IReadOnlyList<SubscriptionLedgerRow> Rows { get; set; } = [];
    public bool Truncated { get; set; }
    public bool ListThrows { get; set; }
    public int ListCalls { get; private set; }
    public OperatorContext? LastOperator { get; private set; }
    public List<(SubscriptionSubjectKind Kind, Guid SubjectId, int PercentOff, string Reason, int? ValidForPeriods)> Granted { get; } = [];
    public SubscriptionDiscountResult GrantResult { get; set; } = SubscriptionDiscountResult.Ok();
    public List<(SubscriptionSubjectKind Kind, Guid SubjectId)> Removed { get; } = [];
    public SubscriptionDiscountResult RemoveResult { get; set; } = SubscriptionDiscountResult.Ok();
    // A second operator acting between this page's read and its write — the only way the
    // no_discount_to_remove refusal is reachable.
    public Action? OnRemove { get; set; }
    public List<(SubscriptionSubjectKind Kind, Guid SubjectId, BillingPeriod Period, string Reference)> Issued { get; } = [];
    public SubscriptionInvoiceResult IssueResult { get; set; } = SubscriptionInvoiceResult.Ok();
    public List<(SubscriptionSubjectKind Kind, Guid SubjectId, SubscriptionInvoiceId InvoiceId, string ConfirmedBy)> Confirmed { get; } = [];
    public SubscriptionInvoiceResult ConfirmResult { get; set; } = SubscriptionInvoiceResult.Ok();

    // #5983 — the invoice detail's own read.
    public SubscriptionReadResult<SubscriptionDetailView> Detail { get; set; } = SubscriptionReadResult<SubscriptionDetailView>.Success(null);
    public int DetailCalls { get; private set; }
    public (SubscriptionSubjectKind Kind, Guid SubjectId)? LastDetailRequest { get; private set; }

    // #5985/DEC-140 — the five operator lifecycle actions. One recorded-call list and one settable result
    // per action, same shape as Granted/GrantResult above.
    public List<(SubscriptionSubjectKind Kind, Guid SubjectId, int Days, string Reason)> ExtendedTrial { get; } = [];
    public SubscriptionActionResult ExtendTrialResult { get; set; } = SubscriptionActionResult.Ok();
    public List<(SubscriptionSubjectKind Kind, Guid SubjectId, int Days, string Reason)> GrantedGrace { get; } = [];
    public SubscriptionActionResult GrantGraceResult { get; set; } = SubscriptionActionResult.Ok();
    public List<(SubscriptionSubjectKind Kind, Guid SubjectId, string Reason)> RetriedCharge { get; } = [];
    public SubscriptionActionResult RetryChargeResult { get; set; } = SubscriptionActionResult.Ok();
    public List<(Guid SubjectId, string OrderId, bool WentThrough, string Reason)> ResolvedCharges { get; } = [];
    public SubscriptionActionResult ResolveChargeResult { get; set; } = SubscriptionActionResult.Ok();

    public Task<SubscriptionActionResult> ResolveUnansweredChargeAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, string orderId, bool wentThrough, string reason,
        FlowOS.BuildingBlocks.Application.Platform.OperatorContext @operator, CancellationToken cancellationToken)
    {
        ResolvedCharges.Add((subjectId, orderId, wentThrough, reason));
        return Task.FromResult(ResolveChargeResult);
    }

    public List<(SubscriptionSubjectKind Kind, Guid SubjectId, string Reason)> StoppedDunning { get; } = [];
    public SubscriptionActionResult StopDunningResult { get; set; } = SubscriptionActionResult.Ok();
    public List<(SubscriptionSubjectKind Kind, Guid SubjectId, string Reason)> RestartedDunning { get; } = [];
    public SubscriptionActionResult RestartDunningResult { get; set; } = SubscriptionActionResult.Ok();
    public List<(SubscriptionSubjectKind Kind, Guid SubjectId, string Reason)> Cancelled { get; } = [];
    public SubscriptionActionResult CancelResult { get; set; } = SubscriptionActionResult.Ok();

    public Task<SubscriptionLedgerView> ListAsync(CancellationToken cancellationToken)
    {
        ListCalls++;
        if (ListThrows)
            throw new InvalidOperationException("the ledger could not be read");
        return Task.FromResult(new SubscriptionLedgerView(Rows, Truncated));
    }

    public Task<SubscriptionDiscountResult> GrantDiscountAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, int percentOff, string reason,
        int? validForPeriods, OperatorContext @operator, CancellationToken cancellationToken)
    {
        LastOperator = @operator;
        Granted.Add((subjectKind, subjectId, percentOff, reason, validForPeriods));
        return Task.FromResult(GrantResult);
    }

    public string? LastRemoveReason { get; private set; }

    public string? LastConfirmReason { get; private set; }

    public Task<SubscriptionDiscountResult> RemoveDiscountAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, string reason, OperatorContext @operator, CancellationToken cancellationToken)
    {
        Removed.Add((subjectKind, subjectId));
        LastRemoveReason = reason;
        OnRemove?.Invoke();
        // The fake must actually LOSE the discount on success, or the page's re-read hands back the
        // same rows and «the discount line disappearing is the feedback» is asserted by a call count
        // — which stays green if the re-read were wired to the wrong state.
        if (RemoveResult.Success)
            Rows = [.. Rows.Select(r => r.SubjectId == subjectId
                ? r with { DiscountPercentOff = null, DiscountReason = null, DiscountRemainingPeriods = null }
                : r)];
        return Task.FromResult(RemoveResult);
    }

    public Task<SubscriptionInvoiceResult> IssueInvoiceAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, BillingPeriod period, string reference,
        OperatorContext @operator, CancellationToken cancellationToken)
    {
        Issued.Add((subjectKind, subjectId, period, reference));
        return Task.FromResult(IssueResult);
    }

    public Task<SubscriptionInvoiceResult> ConfirmInvoiceSettlementAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, SubscriptionInvoiceId invoiceId,
        string confirmedBy, string reason, OperatorContext @operator, CancellationToken cancellationToken)
    {
        Confirmed.Add((subjectKind, subjectId, invoiceId, confirmedBy));
        LastConfirmReason = reason;
        // The fake must actually CLEAR the pending invoice on success, for the same reason RemoveDiscount
        // does above — the page's re-read must find a real state change, not the same rows back.
        if (ConfirmResult.Success)
            Rows = [.. Rows.Select(r => r.SubjectId == subjectId
                ? r with { PendingInvoiceId = null, PendingInvoiceReference = null, PendingInvoiceAmountKopecks = null }
                : r)];
        return Task.FromResult(ConfirmResult);
    }

    public Task<SubscriptionReadResult<SubscriptionDetailView>> GetDetailAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, string operatorId, CancellationToken cancellationToken)
    {
        DetailCalls++;
        LastDetailRequest = (subjectKind, subjectId);
        return Task.FromResult(Detail);
    }

    public Task<SubscriptionActionResult> ExtendTrialAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, int days, string reason,
        OperatorContext @operator, CancellationToken cancellationToken)
    {
        LastOperator = @operator;
        ExtendedTrial.Add((subjectKind, subjectId, days, reason));
        return Task.FromResult(ExtendTrialResult);
    }

    public Task<SubscriptionActionResult> GrantGraceAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, int days, string reason,
        OperatorContext @operator, CancellationToken cancellationToken)
    {
        LastOperator = @operator;
        GrantedGrace.Add((subjectKind, subjectId, days, reason));
        return Task.FromResult(GrantGraceResult);
    }

    public Task<SubscriptionActionResult> RetryChargeAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, string reason,
        OperatorContext @operator, CancellationToken cancellationToken)
    {
        LastOperator = @operator;
        RetriedCharge.Add((subjectKind, subjectId, reason));
        return Task.FromResult(RetryChargeResult);
    }

    public Task<SubscriptionActionResult> StopDunningAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, string reason,
        OperatorContext @operator, CancellationToken cancellationToken)
    {
        LastOperator = @operator;
        StoppedDunning.Add((subjectKind, subjectId, reason));
        return Task.FromResult(StopDunningResult);
    }

    public Task<SubscriptionActionResult> RestartDunningAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, string reason,
        OperatorContext @operator, CancellationToken cancellationToken)
    {
        LastOperator = @operator;
        RestartedDunning.Add((subjectKind, subjectId, reason));
        return Task.FromResult(RestartDunningResult);
    }

    public Task<SubscriptionActionResult> CancelAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, string reason,
        OperatorContext @operator, CancellationToken cancellationToken)
    {
        LastOperator = @operator;
        Cancelled.Add((subjectKind, subjectId, reason));
        return Task.FromResult(CancelResult);
    }

    // DEC-415 (#10646) — the operator's «Видати Pro» / «Призупинити Pro».
    public List<(SubscriptionSubjectKind Kind, Guid SubjectId, string Reason, int? Periods)> ProGranted { get; } = [];

    public List<(SubscriptionSubjectKind Kind, Guid SubjectId, string Reason)> ProSuspended { get; } = [];

    public SubscriptionActionResult GrantProResult { get; set; } = SubscriptionActionResult.Ok();

    public SubscriptionActionResult SuspendProResult { get; set; } = SubscriptionActionResult.Ok();

    public List<(SubscriptionSubjectKind Kind, Guid SubjectId, string Reason)> ProSuspensionsLifted { get; } = [];

    public Task<SubscriptionActionResult> GrantProAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, string reason, int? validForPeriods,
        OperatorContext @operator, CancellationToken cancellationToken)
    {
        LastOperator = @operator;
        ProGranted.Add((subjectKind, subjectId, reason, validForPeriods));
        return Task.FromResult(GrantProResult);
    }

    public Task<SubscriptionActionResult> SuspendProAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, string reason,
        OperatorContext @operator, CancellationToken cancellationToken)
    {
        LastOperator = @operator;
        ProSuspended.Add((subjectKind, subjectId, reason));
        return Task.FromResult(SuspendProResult);
    }

    public Task<SubscriptionActionResult> LiftProSuspensionAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, string reason,
        OperatorContext @operator, CancellationToken cancellationToken)
    {
        LastOperator = @operator;
        ProSuspensionsLifted.Add((subjectKind, subjectId, reason));
        return Task.FromResult(SubscriptionActionResult.Ok());
    }
}
