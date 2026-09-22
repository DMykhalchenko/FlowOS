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

    public Task<SubscriptionDiscountResult> RemoveDiscountAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, OperatorContext @operator, CancellationToken cancellationToken)
    {
        Removed.Add((subjectKind, subjectId));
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
        string confirmedBy, OperatorContext @operator, CancellationToken cancellationToken)
    {
        Confirmed.Add((subjectKind, subjectId, invoiceId, confirmedBy));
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
}
