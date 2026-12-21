// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Errors;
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

// ADR-0014: every operation resolves what it needs from a FRESH IServiceScopeFactory child scope rather
// than constructor-injecting it, so this page never shares (and races on) the circuit-scoped
// PlatformDbContext with the shell's own gate query — the #2453 hazard.
public sealed class SubscriptionAdminClient : ISubscriptionAdminClient
{
    public const string ErrorAuditFailed = "subscriptions.audit_failed";
    public const string ErrorReadFailed = "subscriptions.read_failed";
    public const string ErrorNoOperator = "subscriptions.no_operator";

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SubscriptionAdminClient> _logger;
    private readonly TimeProvider _clock;

    public SubscriptionAdminClient(IServiceScopeFactory scopeFactory, ILogger<SubscriptionAdminClient> logger, TimeProvider clock)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _clock = clock;
    }

    public async Task<SubscriptionLedgerView> ListAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ListSubscriptionsQueryHandler>();
        var ledger = await handler.HandleAsync(new ListSubscriptionsQuery(), cancellationToken).ConfigureAwait(false);

        // One label lookup per row, sequentially — the DbContext in this scope is not concurrent, so
        // these cannot be fanned out, and a batched read would mean a new method on ITenantRepository
        // (eleven implementations, most of them test fakes) to save round-trips on a page bounded at 200
        // rows that only a platform operator opens. Stated rather than silently accepted: if this ledger
        // ever grows a pagination story, batch the labels in the same change.
        var rows = new List<SubscriptionLedgerRow>(ledger.Items.Count);
        foreach (var item in ledger.Items)
        {
            rows.Add(new SubscriptionLedgerRow(
                item.SubjectKind,
                item.SubjectId,
                await ResolveLabelAsync(scope, item.SubjectKind, item.SubjectId, cancellationToken).ConfigureAwait(false),
                MapState(item.Status),
                item.TrialEndsAt,
                item.CurrentPeriodEndsAt,
                item.CancelledAt,
                item.DiscountPercentOff,
                item.DiscountReason,
                item.DiscountRemainingPeriods,
                item.AcceptedTerms,
                item.TermsAcceptedAt,
                item.TermsAcceptanceOrderId,
                item.PendingInvoiceId,
                item.PendingInvoiceReference,
                item.PendingInvoiceAmountKopecks,
                item.ChargeInitiatedAt));
        }

        return new SubscriptionLedgerView(rows, ledger.Truncated);
    }

    public async Task<SubscriptionDiscountResult> GrantDiscountAsync(
        SubscriptionSubjectKind subjectKind,
        Guid subjectId,
        int percentOff,
        string reason,
        int? validForPeriods,
        OperatorContext @operator,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GrantSubscriptionDiscountHandler>();
        try
        {
            await handler
                .HandleAsync(
                    new GrantSubscriptionDiscountCommand(
                        new SubscriptionSubject(subjectKind, subjectId), percentOff, reason, validForPeriods, @operator),
                    cancellationToken)
                .ConfigureAwait(false);
            return SubscriptionDiscountResult.Ok();
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // platform.subscription.{not_found,invalid_transition,discount_percent_invalid,
            // discount_reason_required,discount_periods_invalid} reach the page as codes it localizes —
            // never as a raw exception message.
            //
            // FILTERED, not a bare catch of the type: EF's circuit-shared-DbContext failure ("A second
            // operation was started on this context instance" — the #2453 hazard this class exists to
            // avoid) and a failed GetRequiredService are BOTH InvalidOperationException, so catching the
            // type turned a real database fault into a Fail() the page rendered as its generic error, and
            // the page's own catch never ran, so Logger.LogError never did either. The predicate is the
            // SHARED one (DomainErrorLocalizer, the HTTP net's twin), not a local prefix test — a local
            // one drifts from what the rest of the app counts as a domain code, which is what
            // DomainRejectionGuardTests refuses.
            return SubscriptionDiscountResult.Fail(ex.Message);
        }
    }

    public async Task<SubscriptionDiscountResult> RemoveDiscountAsync(
        SubscriptionSubjectKind subjectKind,
        Guid subjectId,
        string reason,
        OperatorContext @operator,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<RemoveSubscriptionDiscountHandler>();
        try
        {
            await handler
                .HandleAsync(
                    new RemoveSubscriptionDiscountCommand(new SubscriptionSubject(subjectKind, subjectId), @operator, reason),
                    cancellationToken)
                .ConfigureAwait(false);
            return SubscriptionDiscountResult.Ok();
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // platform.subscription.{not_found,no_discount_to_remove} reach the page as codes it localizes.
            return SubscriptionDiscountResult.Fail(ex.Message);
        }
    }

    public async Task<SubscriptionInvoiceResult> IssueInvoiceAsync(
        SubscriptionSubjectKind subjectKind,
        Guid subjectId,
        BillingPeriod period,
        string reference,
        OperatorContext @operator,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<IssueSubscriptionInvoiceHandler>();
        var termsResolver = scope.ServiceProvider.GetRequiredService<IAcceptedTermsResolver>();

        try
        {
            // Resolved here, not taken from a caller-supplied list: ShowsExactly requires an exact match
            // to what is in force, and this operator did not show the subject anything — a bank-transfer
            // conversation did. Mirrors SubscriptionBillingClient.GetTermsInForceAsync's own resolution.
            // Resolved unconditionally, even on the renewal branch that never reads it (Issue
            // SubscriptionInvoiceHandler only checks AcceptedTermsShown when the subject has no existing
            // subscription) — this admin action is rare enough that the one extra read costs nothing, and
            // branching on "does a subscription already exist" here would duplicate the handler's own
            // lookup rather than save it.
            var inForce = await termsResolver.ResolveInForceAsync(cancellationToken).ConfigureAwait(false);
            var accepted = inForce.Select(d => new AcceptedTermsEdition(d.Kind, d.Version)).ToList();

            await handler
                .HandleAsync(
                    new IssueSubscriptionInvoiceCommand(
                        new SubscriptionSubject(subjectKind, subjectId), period, reference, accepted, @operator),
                    DateTimeOffset.UtcNow,
                    cancellationToken)
                .ConfigureAwait(false);
            return SubscriptionInvoiceResult.Ok();
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // platform.subscription.{invoice_reference_required,invoice_amount_invalid,invoice_already_open,
            // terms_not_published,terms_changed} reach the page as codes it localizes. Filtered the same
            // way GrantDiscountAsync is (#2453): the type alone also matches a shared-DbContext fault.
            return SubscriptionInvoiceResult.Fail(ex.Message);
        }
    }

    public async Task<SubscriptionInvoiceResult> ConfirmInvoiceSettlementAsync(
        SubscriptionSubjectKind subjectKind,
        Guid subjectId,
        SubscriptionInvoiceId invoiceId,
        string confirmedBy,
        string reason,
        OperatorContext @operator,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ConfirmSubscriptionInvoiceSettlementHandler>();
        try
        {
            await handler
                .HandleAsync(
                    new ConfirmSubscriptionInvoiceSettlementCommand(
                        new SubscriptionSubject(subjectKind, subjectId), invoiceId, confirmedBy, @operator, reason),
                    DateTimeOffset.UtcNow,
                    cancellationToken)
                .ConfigureAwait(false);
            return SubscriptionInvoiceResult.Ok();
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // platform.subscription.{not_found,invoice_not_found,invoice_already_confirmed,
            // cancelled_subscription_requires_resubscription} reach the page as codes it localizes.
            return SubscriptionInvoiceResult.Fail(ex.Message);
        }
    }

    // #5985/DEC-140 — the five operator lifecycle actions. Same shape throughout: a scope, the handler,
    // the domain's own refusal filtered by DomainErrorLocalizer (the #2453 shared-DbContext hazard every
    // other action on this client already guards against).
    public async Task<SubscriptionActionResult> ExtendTrialAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, int days, string reason,
        OperatorContext @operator, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SubscriptionOperatorActionHandler>();
        try
        {
            await handler
                .ExtendTrialAsync(
                    new ExtendSubscriptionTrialCommand(@operator, new SubscriptionSubject(subjectKind, subjectId), days, reason),
                    DateTimeOffset.UtcNow, cancellationToken)
                .ConfigureAwait(false);
            return SubscriptionActionResult.Ok();
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // platform.subscription.{not_found,invalid_transition,trial_already_extended,
            // trial_extension_days_invalid,reason_required} reach the page as codes it localizes.
            return SubscriptionActionResult.Fail(ex.Message);
        }
    }

    public async Task<SubscriptionActionResult> GrantGraceAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, int days, string reason,
        OperatorContext @operator, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SubscriptionOperatorActionHandler>();
        try
        {
            await handler
                .GrantGraceAsync(
                    new GrantSubscriptionGraceCommand(@operator, new SubscriptionSubject(subjectKind, subjectId), days, reason),
                    scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow(), cancellationToken)
                .ConfigureAwait(false);
            return SubscriptionActionResult.Ok();
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // platform.subscription.{not_found,invalid_transition,grace_already_granted,grace_days_invalid,
            // reason_required} reach the page as codes it localizes.
            return SubscriptionActionResult.Fail(ex.Message);
        }
    }

    public async Task<SubscriptionActionResult> ResolveUnansweredChargeAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, string orderId, bool wentThrough, string reason,
        OperatorContext @operator, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ResolveUnansweredChargeHandler>();
        try
        {
            await handler
                .HandleAsync(
                    new ResolveUnansweredChargeCommand(
                        @operator, new SubscriptionSubject(subjectKind, subjectId), orderId, wentThrough, reason),
                    _clock.GetUtcNow(), cancellationToken)
                .ConfigureAwait(false);
            return SubscriptionActionResult.Ok();
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // platform.subscription.{charge_changed,charge_still_awaited,reason_required} reach the page as codes.
            return SubscriptionActionResult.Fail(ex.Message);
        }
    }

    public async Task<SubscriptionActionResult> RetryChargeAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, string reason,
        OperatorContext @operator, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SubscriptionOperatorActionHandler>();
        try
        {
            await handler
                .RetryChargeAsync(
                    new RetrySubscriptionChargeCommand(@operator, new SubscriptionSubject(subjectKind, subjectId), reason),
                    DateTimeOffset.UtcNow, cancellationToken)
                .ConfigureAwait(false);
            return SubscriptionActionResult.Ok();
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // platform.subscription.{not_found,invalid_transition,charge_already_in_flight,dunning_held,
            // reason_required} reach the page as codes it localizes.
            return SubscriptionActionResult.Fail(ex.Message);
        }
    }

    public async Task<SubscriptionActionResult> StopDunningAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, string reason,
        OperatorContext @operator, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SubscriptionOperatorActionHandler>();
        try
        {
            await handler
                .StopDunningAsync(
                    new StopSubscriptionDunningCommand(@operator, new SubscriptionSubject(subjectKind, subjectId), reason),
                    DateTimeOffset.UtcNow, cancellationToken)
                .ConfigureAwait(false);
            return SubscriptionActionResult.Ok();
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // platform.subscription.{not_found,invalid_transition,dunning_already_held,reason_required}
            // reach the page as codes it localizes.
            return SubscriptionActionResult.Fail(ex.Message);
        }
    }

    public async Task<SubscriptionActionResult> RestartDunningAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, string reason,
        OperatorContext @operator, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SubscriptionOperatorActionHandler>();
        try
        {
            await handler
                .RestartDunningAsync(
                    new RestartSubscriptionDunningCommand(@operator, new SubscriptionSubject(subjectKind, subjectId), reason),
                    DateTimeOffset.UtcNow, cancellationToken)
                .ConfigureAwait(false);
            return SubscriptionActionResult.Ok();
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // platform.subscription.{not_found,dunning_not_held,reason_required} reach the page as codes
            // it localizes.
            return SubscriptionActionResult.Fail(ex.Message);
        }
    }

    public async Task<SubscriptionActionResult> CancelAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, string reason,
        OperatorContext @operator, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SubscriptionOperatorActionHandler>();
        try
        {
            await handler
                .CancelAsync(
                    new CancelSubscriptionByOperatorCommand(@operator, new SubscriptionSubject(subjectKind, subjectId), reason),
                    DateTimeOffset.UtcNow, cancellationToken)
                .ConfigureAwait(false);
            return SubscriptionActionResult.Ok();
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // platform.subscription.{not_found,invalid_transition,cancellation_already_scheduled,
            // charge_already_in_flight,reason_required} reach the page as codes it localizes.
            return SubscriptionActionResult.Fail(ex.Message);
        }
    }

    public async Task<SubscriptionActionResult> GrantProAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, string reason, int? validForPeriods,
        OperatorContext @operator, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<OperatorProHandler>();
        try
        {
            await handler
                .GrantAsync(new GrantProByOperatorCommand(new SubscriptionSubject(subjectKind, subjectId), reason, validForPeriods, @operator), scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow(), cancellationToken)
                .ConfigureAwait(false);
            return SubscriptionActionResult.Ok();
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return SubscriptionActionResult.Fail(ex.Message);
        }
    }

    public async Task<SubscriptionActionResult> SuspendProAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, string reason,
        OperatorContext @operator, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<OperatorProHandler>();
        try
        {
            await handler
                .SuspendAsync(new SuspendProByOperatorCommand(new SubscriptionSubject(subjectKind, subjectId), reason, @operator), scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow(), cancellationToken)
                .ConfigureAwait(false);
            return SubscriptionActionResult.Ok();
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return SubscriptionActionResult.Fail(ex.Message);
        }
    }

    public async Task<SubscriptionActionResult> LiftProSuspensionAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, string reason,
        OperatorContext @operator, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<OperatorProHandler>();
        try
        {
            await handler
                .LiftSuspensionAsync(new LiftProSuspensionByOperatorCommand(new SubscriptionSubject(subjectKind, subjectId), reason, @operator), scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow(), cancellationToken)
                .ConfigureAwait(false);
            return SubscriptionActionResult.Ok();
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return SubscriptionActionResult.Fail(ex.Message);
        }
    }

    // #5983 — the invoice detail. Opening it is audited (GetSubscriptionForOperatorHandler), unlike
    // ListAsync, so this needs an OperatorContext built from the caller's own identity — the same shape
    // IStudiosAdminClient's per-section reads use, distinguishing an audit-write failure (fail closed, no
    // data) from an ordinary read failure.
    public async Task<SubscriptionReadResult<SubscriptionDetailView>> GetDetailAsync(
        SubscriptionSubjectKind subjectKind, Guid subjectId, string operatorId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(operatorId, out var actor))
            return SubscriptionReadResult<SubscriptionDetailView>.Fail(ErrorNoOperator);

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<GetSubscriptionForOperatorHandler>();
            var context = new OperatorContext(
                PlatformActorId.From(actor), System.Diagnostics.Activity.Current?.TraceId.ToString());

            var detail = await handler
                .HandleAsync(new GetSubscriptionForOperatorQuery(context, subjectKind, subjectId), cancellationToken)
                .ConfigureAwait(false);
            if (detail is null)
                return SubscriptionReadResult<SubscriptionDetailView>.Success(null);

            var label = await ResolveLabelAsync(scope, subjectKind, subjectId, cancellationToken).ConfigureAwait(false);
            var subscription = detail.Subscription;

            var paymentMethod = detail.PaymentMethod is { } method
                ? new SubscriptionDetailPaymentMethod(
                    method.Provider, method.Display.Brand, method.Display.Last4, method.Status, method.SavedAt, method.RevokedAt)
                : null;

            var invoices = detail.Invoices
                .Select(i => new SubscriptionDetailInvoice(i.Id, i.Reference, i.AmountKopecks, i.Period, i.Status, i.IssuedAt, i.ConfirmedBy, i.ConfirmedAt))
                .ToList();

            var signing = detail.SigningRequests
                .Select(r => new SubscriptionDetailSigningRequest(r.Kind, r.Status, r.RequestedAt, r.FinalizedAt, r.FailureReason))
                .ToList();

            var view = new SubscriptionDetailView(
                subjectKind,
                subjectId,
                label,
                MapState(subscription.Status),
                subscription.Plan,
                subscription.Period,
                subscription.StartedAt,
                subscription.TrialEndsAt,
                subscription.CurrentPeriodEndsAt,
                subscription.CancelledAt,
                subscription.CancelRequested,
                subscription.DunningAttempt,
                subscription.NextChargeAt,
                subscription.ChargeInitiatedAt is not null,
                detail.InFlightCallback?.Status,
                detail.InFlightCallback?.ProcessedAt,
                invoices,
                detail.InvoicesTruncated,
                paymentMethod,
                signing,
                detail.SigningRequestsTruncated,
                subscription.TrialExtended,
                subscription.DunningHeldAt is not null,
                subscription.GraceUntil,
                subscription.GraceGrantedInCase,
                subscription.SuspendedByOperator,
                subscription.PendingChargeOrderId,
                subscription.ChargeInitiatedAt);

            return SubscriptionReadResult<SubscriptionDetailView>.Success(view);
        }
        catch (OperatorAuditFailedException ex)
        {
            _logger.LogError(ex, "The operator audit entry for a subscription detail read could not be written");
            return SubscriptionReadResult<SubscriptionDetailView>.Fail(ErrorAuditFailed);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "A subscription detail read failed");
            return SubscriptionReadResult<SubscriptionDetailView>.Fail(ErrorReadFailed);
        }
    }

    // A subject is an opaque (Kind, Guid) by design — it is deliberately not a foreign key into either
    // identity (SubscriptionSubject). A studio's name comes from this module's own Tenant aggregate; a
    // practitioner has no tenant at all, so their address comes from Identity, which only a Web class may
    // read (#3142). Either may be gone: a null label is a state the page renders, not a failure.
    private static async Task<string?> ResolveLabelAsync(
        AsyncServiceScope scope, SubscriptionSubjectKind kind, Guid subjectId, CancellationToken cancellationToken)
    {
        switch (kind)
        {
            case SubscriptionSubjectKind.Studio:
                var tenants = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
                var tenant = await tenants.FindAsync(new TenantId(subjectId), cancellationToken).ConfigureAwait(false);
                return string.IsNullOrWhiteSpace(tenant?.Name) ? null : tenant.Name;

            case SubscriptionSubjectKind.Practitioner:
                return await PractitionerSubjectLabel.ResolveAsync(
                    scope.ServiceProvider.GetRequiredService<IActorAddressResolver>(),
                    scope.ServiceProvider.GetRequiredService<IPractitionerProfileRepository>(),
                    new PlatformActorId(subjectId),
                    cancellationToken).ConfigureAwait(false);

            // SubscriptionSubjectKind is append-only: a third subject added later must force a decision
            // here rather than decaying into an unlabelled row that reads as a deleted one.
            default:
                throw new InvalidOperationException($"platform.subscription.unmapped_subject_kind:{kind}");
        }
    }

    // Free is unreachable here by construction — a ledger row IS a Subscription row, and the free product
    // is the ABSENCE of one (Subscription.cs:11). Same fail-loud stance as SubscriptionBillingClient.
    private static SubscriptionViewState MapState(SubscriptionStatus status) => status switch
    {
        SubscriptionStatus.Trialing => SubscriptionViewState.Trialing,
        SubscriptionStatus.Active => SubscriptionViewState.Active,
        SubscriptionStatus.PastDue => SubscriptionViewState.PastDue,
        SubscriptionStatus.Suspended => SubscriptionViewState.Suspended,
        SubscriptionStatus.Cancelled => SubscriptionViewState.Cancelled,
        _ => throw new InvalidOperationException($"platform.subscription.unmapped_status:{status}"),
    };
}
