using FlowOS.BuildingBlocks.Domain.Platform;
using System.Text;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Billing;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #3180d — the authoritative async result path. Reconciles a signed LiqPay callback into the correct
// Subscription / BillingPaymentMethod transition, rejects a forgery before any mutation, and is idempotent
// under replay. Driven through the real Subscription aggregate (no mocking of domain logic) with hand-fakes
// for the infrastructure ports.
public sealed class ReconcileBillingWebhookHandlerTests
{
    private static readonly SubscriptionSubject Subject = SubscriptionSubject.Studio(new TenantId(Guid.NewGuid()));

    // --- signature is the gate ---

    [Fact]
    public async Task InvalidSignature_Throws_AndAppliesNoTransition()
    {
        var sub = ActiveSubscription();
        var env = Env(sub, signatureValid: false);
        var order = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject, BillingPeriod.Month);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            env.Handler.HandleAsync(Command(order, "success"), CancellationToken.None));

        Assert.Equal("platform.billing.invalid_signature", ex.Message);
        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Equal(KnownPeriodEnd, sub.CurrentPeriodEndsAt); // Renew never ran (it would advance the period)
        Assert.Empty(env.Callbacks.Recorded);     // nothing deduped
    }

    [Fact]
    public async Task UnrecognizedOrder_Throws()
    {
        var env = Env(ActiveSubscription());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            env.Handler.HandleAsync(new ReconcileBillingWebhookCommand(EncodeData("garbage-order", "success"), "sig"), CancellationToken.None));

        Assert.Equal("platform.billing.order_unrecognized", ex.Message);
    }

    // --- capture (add card + convert) ---

    [Fact]
    public async Task CaptureSuccess_SavesTheCard_Attaches_AndConvertsTheTrial()
    {
        var sub = TrialingSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Capture, Subject, BillingPeriod.Month);

        // LiqPay's sender_card_mask2 discloses only the last TWO digits: "473118*50".
        await env.Handler.HandleAsync(
            Command(order, "success", token: "card_tok_1", mask: "473118*50", brand: "Visa"), CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Active, sub.Status);          // trial converted
        Assert.NotNull(sub.PaymentMethodId);
        var method = Assert.Single(env.Methods.Saved);
        Assert.Equal(method.Id, sub.PaymentMethodId);
        Assert.Equal("50", method.Display.Last4);
        Assert.Equal("Visa", method.Display.Brand);
        Assert.Equal(BillingProvider.LiqPay, method.Provider);
        Assert.True(env.Callbacks.IsRecorded(order.ToOrderId(), "success"));
    }

    [Fact]
    public async Task CaptureFailure_LeavesTheTrialUntouched_ButDedups()
    {
        var sub = TrialingSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Capture, Subject, BillingPeriod.Month);

        await env.Handler.HandleAsync(Command(order, "failure"), CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Trialing, sub.Status);   // trial can still be retried
        Assert.Null(sub.PaymentMethodId);
        Assert.Empty(env.Methods.Saved);
        Assert.True(env.Callbacks.IsRecorded(order.ToOrderId(), "failure")); // retries of this failure no-op
    }

    // #5204 — the plans page promises automatic renewal before the buyer clicks; a hosted capture that
    // reports Success but discloses no reusable card token cannot keep that promise, so it must fail rather
    // than activate. CaptureSuccess_SavesTheCard_Attaches_AndConvertsTheTrial (above, token supplied) is the
    // control that proves this refusal is specific to a missing token, not a door that refuses every capture.
    [Fact]
    public async Task CaptureSuccess_WithNoCardToken_ThrowsAndAppliesNoTransition()
    {
        var sub = TrialingSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Capture, Subject, BillingPeriod.Month);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            env.Handler.HandleAsync(Command(order, "success"), CancellationToken.None)); // no token: arg

        Assert.Equal("platform.billing.capture_token_missing", ex.Message);
        Assert.Equal(SubscriptionStatus.Trialing, sub.Status);   // not converted
        Assert.Null(sub.PaymentMethodId);
        Assert.Empty(env.Methods.Saved);
        Assert.False(env.Callbacks.IsRecorded(order.ToOrderId(), "success")); // never deduped — throw precedes RecordAsync
    }

    // --- #12369: money the provider confirms is applied, or recorded ---

    // A second paid checkout on a row the first one already made Active buys its own period after the first.
    [Fact]
    public async Task CaptureSuccess_OnAnActiveSubscription_GrantsThePaidPeriodAfterTheCurrentOne()
    {
        var periodEnd = new DateTimeOffset(2099, 6, 1, 9, 0, 0, TimeSpan.Zero);
        var sub = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, periodEnd.AddMonths(-2), TimeSpan.FromDays(14));
        sub.Activate(periodEnd.AddMonths(-1), periodEnd);
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Capture, Subject, BillingPeriod.Month);

        await env.Handler.HandleAsync(Command(order, "success", token: "card_tok_2"), CancellationToken.None);

        Assert.Equal(periodEnd.AddMonths(1), sub.CurrentPeriodEndsAt);
    }

    [Fact]
    public async Task ExtensionSuccess_AfterTheTrialWasSwept_ActivatesThePaidPeriod()
    {
        var sub = TrialingSubscription();
        sub.ExpireTrial(sub.TrialEndsAt!.Value);
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Extension, Subject, BillingPeriod.Year);

        await env.Handler.HandleAsync(Command(order, "success", token: "card_tok_3"), CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Equal(BillingPeriod.Year, sub.Period);
    }

    [Theory]
    [InlineData(BillingChargePurpose.Capture)]
    [InlineData(BillingChargePurpose.Extension)]
    [InlineData(BillingChargePurpose.Renewal)]
    [InlineData(BillingChargePurpose.Conversion)]
    public async Task ASuccessThatCannotBeApplied_IsRecordedOnTheSubscription(BillingChargePurpose purpose)
    {
        var sub = ActiveSubscription();
        sub.Cancel(KnownPeriodEnd.AddDays(-1));
        var env = Env(sub);
        var order = BillingOrderReference.New(purpose, Subject, BillingPeriod.Month);

        await env.Handler.HandleAsync(Command(order, "success", token: "card_tok_4"), CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Cancelled, sub.Status);
        var recorded = Assert.Single(sub.DomainEvents.OfType<SubscriptionPaymentUnapplied>());
        Assert.Equal(order.ToOrderId(), recorded.OrderId);
        Assert.Equal(purpose, recorded.Purpose);
    }

    // #12386 — a checkout opened before the operator's suspension and paid after it.
    [Theory]
    [InlineData(BillingChargePurpose.Capture)]
    [InlineData(BillingChargePurpose.Extension)]
    public async Task APaymentAfterAnOperatorSuspension_IsRecordedAsUnapplied_AndLiftsNothing(BillingChargePurpose purpose)
    {
        var sub = ActiveSubscription();
        sub.SuspendByOperator(KnownPeriodEnd.AddDays(-1));
        var env = Env(sub);
        var order = BillingOrderReference.New(purpose, Subject, BillingPeriod.Month);

        await env.Handler.HandleAsync(Command(order, "success", token: "card_tok_5"), CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Suspended, sub.Status);
        Assert.True(sub.SuspendedByOperator);
        Assert.Null(sub.PaymentMethodId);
        Assert.Equal(order.ToOrderId(), Assert.Single(sub.DomainEvents.OfType<SubscriptionPaymentUnapplied>()).OrderId);
    }

    // The word of an older order says nothing about the charge now in flight.
    [Theory]
    [InlineData(BillingChargePurpose.Renewal)]
    [InlineData(BillingChargePurpose.Conversion)]
    public async Task AFailureOfAnotherOrder_LeavesTheChargeInFlightAlone(BillingChargePurpose purpose)
    {
        var sub = purpose == BillingChargePurpose.Renewal ? ActiveSubscription() : TrialingSubscription();
        var status = sub.Status;
        sub.AttachPaymentMethod(BillingPaymentMethodId.New(), KnownPeriodEnd.AddDays(-2));
        var pending = BillingOrderReference.New(purpose, Subject, BillingPeriod.Month).ToOrderId();
        sub.BeginCharge(pending, purpose, KnownPeriodEnd.AddDays(-1));
        var env = Env(sub);

        await env.Handler.HandleAsync(
            Command(BillingOrderReference.New(purpose, Subject, BillingPeriod.Month), "failure"), CancellationToken.None);

        Assert.Equal(status, sub.Status);
        Assert.Equal(pending, sub.PendingChargeOrderId);
        Assert.Equal(0, sub.DunningAttempt);
    }

    // --- renewal (recurring charge) ---

    [Fact]
    public async Task RenewalSuccess_AdvancesThePeriod_AndArmsTheNextCharge()
    {
        var sub = ActiveSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject, BillingPeriod.Month);

        await env.Handler.HandleAsync(Command(order, "success"), CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.True(sub.CurrentPeriodEndsAt > KnownPeriodEnd); // Renew advanced the paid period
        Assert.Equal(0, sub.DunningAttempt);
    }

    // #4531 (DEC-093) — the period-end regression: a Year subscription's renewal must advance
    // CurrentPeriodEndsAt by twelve months, not the platform-wide one-month default.
    // #12368 — an order issued before it carried its period is still reconciled, by the period of the row.
    [Fact]
    public async Task RenewalSuccess_ForAnOrderWithoutAPeriod_UsesThePeriodOfTheSubscription()
    {
        var periodEnd = new DateTimeOffset(2099, 6, 1, 9, 0, 0, TimeSpan.Zero);
        var subscription = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Year, periodEnd.AddYears(-1), TimeSpan.FromDays(14));
        subscription.Activate(periodEnd.AddMonths(-1), periodEnd);
        var env = Env(subscription);
        var order = new BillingOrderReference(BillingChargePurpose.Renewal, Subject, "issued-before", Period: null);

        await env.Handler.HandleAsync(Command(order, "success"), CancellationToken.None);

        Assert.Equal(periodEnd.AddMonths(12), subscription.CurrentPeriodEndsAt);
    }

    [Fact]
    public async Task RenewalSuccess_OnAYearSubscription_AdvancesThePeriodByTwelveMonths()
    {
        var trial = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Year, DateTimeOffset.UtcNow.AddYears(-1), TimeSpan.FromDays(14));
        trial.Activate(KnownPeriodEnd.AddDays(-30), KnownPeriodEnd);
        var env = Env(trial);
        var order = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject, BillingPeriod.Year);

        var before = DateTimeOffset.UtcNow;
        await env.Handler.HandleAsync(Command(order, "success"), CancellationToken.None);

        Assert.True(trial.CurrentPeriodEndsAt >= before.AddMonths(12));
        Assert.True(trial.CurrentPeriodEndsAt < before.AddMonths(13));
    }

    [Fact]
    public async Task RenewalFailure_EntersDunning()
    {
        var sub = ActiveSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject, BillingPeriod.Month);
        Arm(sub, order);

        await env.Handler.HandleAsync(Command(order, "failure"), CancellationToken.None);

        Assert.Equal(SubscriptionStatus.PastDue, sub.Status);
        Assert.Equal(1, sub.DunningAttempt);
    }

    // --- conversion (trial-convert token charge) ---

    [Fact]
    public async Task ConversionSuccess_ConvertsTheTrialToActive_AndArmsTheFirstRenewal()
    {
        var sub = TrialingSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Conversion, Subject, BillingPeriod.Month);

        await env.Handler.HandleAsync(Command(order, "success"), CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.NotNull(sub.NextChargeAt); // Activate now arms the first renewal
    }

    [Fact]
    public async Task ConversionFailure_LapsesTheTrialToSuspended()
    {
        var sub = TrialEndedSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Conversion, Subject, BillingPeriod.Month);
        Arm(sub, order);

        await env.Handler.HandleAsync(Command(order, "failure"), CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Suspended, sub.Status); // owner ruling A: no paid grace
    }

    // --- idempotency ---

    [Fact]
    public async Task ReplayedCallback_IsNoOp()
    {
        var sub = ActiveSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject, BillingPeriod.Month);
        env.Callbacks.Seed(order.ToOrderId(), "success"); // already processed once

        await env.Handler.HandleAsync(Command(order, "success"), CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Equal(KnownPeriodEnd, sub.CurrentPeriodEndsAt); // Renew was skipped — period untouched
        Assert.Equal(0, sub.DunningAttempt);
    }

    [Fact]
    public async Task NonTerminalStatus_IsIgnored_AndNotDeduped()
    {
        var sub = ActiveSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject, BillingPeriod.Month);

        await env.Handler.HandleAsync(Command(order, "processing"), CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Equal(KnownPeriodEnd, sub.CurrentPeriodEndsAt); // no transition
        // Not deduped — the eventual terminal callback (a different status) must still land.
        Assert.False(env.Callbacks.IsRecorded(order.ToOrderId(), "processing"));
    }

    // --- out-of-state callbacks are acknowledged, never looped (a throw here would 500 → infinite retry) ---

    [Fact]
    public async Task CaptureSuccess_OnCancelledSubscription_IsAcknowledged_WithoutTransition()
    {
        var sub = CancelledSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Capture, Subject, BillingPeriod.Month);

        await env.Handler.HandleAsync(Command(order, "success", token: "card_tok_1"), CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Cancelled, sub.Status);   // AttachPaymentMethod would throw — guarded
        Assert.Null(sub.PaymentMethodId);
        Assert.Empty(env.Methods.Saved);
        Assert.True(env.Callbacks.IsRecorded(order.ToOrderId(), "success")); // deduped so retries stop
    }

    [Fact]
    public async Task RenewalSuccess_OnATrialingSubscription_IsAcknowledged_WithoutTransition()
    {
        var sub = TrialingSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject, BillingPeriod.Month);

        await env.Handler.HandleAsync(Command(order, "success"), CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Trialing, sub.Status);   // Renew would throw — guarded
        Assert.Null(sub.NextChargeAt);
        Assert.True(env.Callbacks.IsRecorded(order.ToOrderId(), "success"));
    }

    // --- #3210: an orphaned callback is acknowledged, never 500-looped ---

    [Fact]
    public async Task Callback_ForASubjectWithNoSubscription_IsAcknowledged_NotThrown()
    {
        // A subscription exists, but for a DIFFERENT subject — so FindBySubject(order.Subject) returns null.
        var otherSubject = SubscriptionSubject.Studio(new TenantId(Guid.NewGuid()));
        var otherSub = Subscription.StartTrial(otherSubject, SubscriptionPlan.Pro, BillingPeriod.Month, DateTimeOffset.UtcNow, TimeSpan.FromDays(14));
        var env = Env(otherSub);
        var order = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject, BillingPeriod.Month);

        await env.Handler.HandleAsync(Command(order, "success"), CancellationToken.None); // must NOT throw

        Assert.Equal(SubscriptionStatus.Trialing, otherSub.Status);                 // untouched
        Assert.True(env.Callbacks.IsRecorded(order.ToOrderId(), "success"));        // deduped so retries stop
    }

    // --- #3211: LiqPay "sandbox" activates a real subscription only where explicitly allowed ---

    [Fact]
    public async Task SandboxStatus_InProd_IsInert_NoTransition_NoDedup()
    {
        var sub = ActiveSubscription();
        var env = Env(sub, allowSandbox: false); // prod default
        var order = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject, BillingPeriod.Month);

        await env.Handler.HandleAsync(Command(order, "sandbox"), CancellationToken.None);

        Assert.Equal(KnownPeriodEnd, sub.CurrentPeriodEndsAt);                       // Renew did NOT run
        Assert.False(env.Callbacks.IsRecorded(order.ToOrderId(), "sandbox"));        // treated as non-terminal
    }

    [Fact]
    public async Task SandboxStatus_WhenAllowed_CountsAsSuccess()
    {
        var sub = ActiveSubscription();
        var env = Env(sub, allowSandbox: true); // non-prod
        var order = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject, BillingPeriod.Month);

        await env.Handler.HandleAsync(Command(order, "sandbox"), CancellationToken.None);

        Assert.True(sub.CurrentPeriodEndsAt > KnownPeriodEnd);                        // Renew ran
    }

    // --- helpers ---

    // The scheduler arms the charge before it posts it, so a real result always finds its order pending.
    private static void Arm(Subscription sub, BillingOrderReference order)
    {
        sub.AttachPaymentMethod(BillingPaymentMethodId.New(), sub.StartedAt);
        sub.BeginCharge(order.ToOrderId(), order.Purpose, sub.StartedAt);
    }

    private static Subscription TrialingSubscription()
        => Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, DateTimeOffset.UtcNow, TimeSpan.FromDays(14));

    // A trial whose 14 days have already elapsed — the state a conversion charge's callback finds it in
    // (the scheduler only fires a conversion charge once TrialEndsAt<=now).
    private static Subscription TrialEndedSubscription()
        => Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, DateTimeOffset.UtcNow.AddDays(-15), TimeSpan.FromDays(14));

    // A distinctive, clearly-in-the-past period end so a Renew (which advances CurrentPeriodEndsAt to a
    // now-based future value) is unmistakably distinguishable from a no-op that leaves it untouched. Note:
    // since #3212 Activate also arms NextChargeAt, so NextChargeAt is no longer a "Renew didn't run" proxy —
    // CurrentPeriodEndsAt is.
    private static readonly DateTimeOffset KnownPeriodEnd = new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static Subscription ActiveSubscription()
    {
        var sub = TrialingSubscription();
        sub.Activate(KnownPeriodEnd.AddDays(-30), KnownPeriodEnd);
        return sub;
    }

    private static Subscription CancelledSubscription()
    {
        var sub = TrialingSubscription();
        sub.Cancel(DateTimeOffset.UtcNow);
        return sub;
    }

    // --- #12828: the money taken, and the money returned ---

    [Theory]
    [InlineData(BillingChargePurpose.Capture)]
    [InlineData(BillingChargePurpose.Extension)]
    [InlineData(BillingChargePurpose.Renewal)]
    [InlineData(BillingChargePurpose.Conversion)]
    public async Task EverySuccessfulCharge_KeepsItsAmount_Once(BillingChargePurpose purpose)
    {
        var sub = purpose == BillingChargePurpose.Renewal ? ActiveSubscription() : TrialEndedSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(purpose, Subject, BillingPeriod.Month);
        var command = Money(order, "success", amount: 499.50m, token: "card_tok_1");

        await env.Handler.HandleAsync(command, CancellationToken.None);
        await env.Handler.HandleAsync(command, CancellationToken.None);

        var charge = Assert.Single(sub.Charges);
        Assert.Equal(order.ToOrderId(), charge.OrderId);
        Assert.Equal(purpose, charge.Purpose);
        Assert.Equal(49950, charge.AmountKopecks);
        Assert.Null(charge.RefundedAt);
    }

    [Fact]
    public async Task Reversal_IsARefundOfTheCharge_AndNotAFailedCharge()
    {
        var sub = ActiveSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject, BillingPeriod.Month);
        await env.Handler.HandleAsync(Money(order, "success", amount: 500m), CancellationToken.None);
        var periodEnd = sub.CurrentPeriodEndsAt;

        await env.Handler.HandleAsync(Money(order, "reversed", amount: 500m), CancellationToken.None);
        await env.Handler.HandleAsync(Money(order, "reversed", amount: 500m), CancellationToken.None);

        var charge = Assert.Single(sub.Charges);
        Assert.Equal(50000, charge.RefundedKopecks);
        Assert.NotNull(charge.RefundedAt);
        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Equal(periodEnd, sub.CurrentPeriodEndsAt);
        Assert.Equal(0, sub.DunningAttempt);
    }

    [Fact]
    public async Task PartRefunds_RaiseTheReturnedSum_AndAnOlderReportNeverLowersIt()
    {
        var sub = ActiveSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject, BillingPeriod.Month);
        await env.Handler.HandleAsync(Money(order, "success", amount: 500m), CancellationToken.None);

        await env.Handler.HandleAsync(Money(order, "reversed", amount: 500m, refunded: 100m), CancellationToken.None);
        Assert.Equal(10000, Assert.Single(sub.Charges).RefundedKopecks);
        await env.Handler.HandleAsync(Money(order, "reversed", amount: 500m, refunded: 300m), CancellationToken.None);
        await env.Handler.HandleAsync(Money(order, "success", amount: 500m, refunded: 200m), CancellationToken.None);

        var charge = Assert.Single(sub.Charges);
        Assert.Equal(30000, charge.RefundedKopecks);
        Assert.Equal(50000, charge.AmountKopecks);
    }

    [Fact]
    public async Task ReversalThatArrivesFirst_StillRecordsTheCharge()
    {
        var sub = ActiveSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject, BillingPeriod.Month);

        await env.Handler.HandleAsync(Money(order, "reversed", amount: 500m), CancellationToken.None);

        var charge = Assert.Single(sub.Charges);
        Assert.Equal(50000, charge.AmountKopecks);
        Assert.Equal(50000, charge.RefundedKopecks);
    }

    [Fact]
    public async Task FailedCharge_RecordsNoCharge()
    {
        var sub = ActiveSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject, BillingPeriod.Month);

        await env.Handler.HandleAsync(Money(order, "failure", amount: 500m), CancellationToken.None);

        Assert.Empty(sub.Charges);
    }

    // LiqPay sends hryvnias with a fraction; what is not a positive number is «no sum», never zero.
    [Theory]
    [InlineData("\"refund_amount\":0.015", 2L)]
    [InlineData("\"refund_amount\":199.99", 19999L)]
    [InlineData("\"refund_amount\":0", null)]
    [InlineData("\"refund_amount\":\"10\"", null)]
    public void LiqPayRefundAmount_IsReadInKopecks(string field, long? kopecks)
    {
        var payload = Convert.ToBase64String(Encoding.UTF8.GetBytes($$"""{"order_id":"o-1","status":"reversed",{{field}}}"""));

        var result = new LiqPayBillingCallbackTranslator(new BillingReconcileOptions(false)).Translate(payload);

        Assert.Equal(kopecks, result.RefundedKopecks);
    }

    private static ReconcileBillingWebhookCommand Money(
        BillingOrderReference order, string status, decimal amount, decimal? refunded = null, string? token = null)
    {
        var obj = new Dictionary<string, object?> { ["order_id"] = order.ToOrderId(), ["status"] = status, ["amount"] = amount };
        if (refunded is not null) obj["refund_amount"] = refunded;
        if (token is not null) obj["token"] = token;
        return new(Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(obj))), "sig");
    }

    // #12370 — the loser of a concurrent write applies the paid callback to the row the winner committed.
    [Fact]
    public async Task ACallbackThatLosesTheRow_IsAppliedToTheWinnersState()
    {
        var env = Env(ActiveSubscription());
        var winner = ActiveSubscription();
        var order = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject, BillingPeriod.Month);
        env.Subs.LoseNextSaveTo(winner, env.Callbacks.Recorded.Clear);

        await env.Handler.HandleAsync(Command(order, "success"), CancellationToken.None);

        Assert.True(winner.CurrentPeriodEndsAt > KnownPeriodEnd);
        Assert.Equal(1, env.Subs.SaveCount);
        Assert.True(env.Callbacks.IsRecorded(order.ToOrderId(), "success"));
    }

    [Fact]
    public async Task ASecondLostSave_IsReported_SoTheProviderRetries()
    {
        var env = Env(ActiveSubscription());
        var order = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject, BillingPeriod.Month);
        env.Subs.LoseNextSaveTo(ActiveSubscription(), env.Callbacks.Recorded.Clear);
        env.Subs.LoseNextSaveTo(ActiveSubscription(), env.Callbacks.Recorded.Clear);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            env.Handler.HandleAsync(Command(order, "success"), CancellationToken.None));

        Assert.Equal(SubscriptionConflict.Code, ex.Message);
        Assert.Empty(env.Callbacks.Recorded);
    }

    // #12756 — the only event analytics counts, so it comes once, with the price of the period paid, and the visitor is forgotten.
    [Fact]
    public async Task CaptureSuccess_OfAConsentingBuyer_SaysTheCheckoutWasPaid_AndForgetsTheVisitor()
    {
        var sub = TrialingSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Capture, Subject, BillingPeriod.Month);
        sub.RecordCheckoutVisitor(order.ToOrderId(), new CheckoutVisitor("11.22", "1700000000", AdConsent: false), PlatformActorId.New());

        await env.Handler.HandleAsync(Command(order, "success", token: "card_tok_1"), CancellationToken.None);

        var paid = Assert.Single(sub.DomainEvents.OfType<SubscriptionCheckoutPaid>());
        Assert.Equal(SubscriptionPlanPricing.PriceFor(Subject.Kind, BillingPeriod.Month).Kopecks, paid.AmountKopecks);
        Assert.Equal("11.22", paid.ClientId);
        Assert.Null(sub.CheckoutClientId);
        Assert.Null(sub.CheckoutBuyerId);
    }

    [Fact]
    public void AVisitorThatDoesNotFitItsColumn_IsDropped()
    {
        var sub = TrialingSubscription();

        sub.RecordCheckoutVisitor("order", new CheckoutVisitor(new string('1', 65), null, AdConsent: false), PlatformActorId.New());

        Assert.Null(sub.CheckoutClientId);
    }

    [Fact]
    public async Task ARenewalCharge_SaysNoCheckoutWasPaid()
    {
        var sub = ActiveSubscription();
        var env = Env(sub);
        sub.RecordCheckoutVisitor("an-older-checkout", new CheckoutVisitor("11.22", null, AdConsent: false), PlatformActorId.New());

        await env.Handler.HandleAsync(
            Command(BillingOrderReference.New(BillingChargePurpose.Renewal, Subject, BillingPeriod.Month), "success"), CancellationToken.None);

        Assert.Empty(sub.DomainEvents.OfType<SubscriptionCheckoutPaid>());
    }

    private static ReconcileBillingWebhookCommand Command(
        BillingOrderReference order, string status, string? token = null, string? mask = null, string? brand = null)
        => new(EncodeData(order.ToOrderId(), status, token, mask, brand), "sig");

    private static string EncodeData(string orderId, string status, string? token = null, string? mask = null, string? brand = null)
    {
        var obj = new Dictionary<string, object?> { ["order_id"] = orderId, ["status"] = status };
        if (token is not null) obj["token"] = token;
        if (mask is not null) obj["sender_card_mask2"] = mask;
        if (brand is not null) obj["sender_card_type"] = brand;
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(obj)));
    }

    private static TestEnv Env(Subscription seeded, bool signatureValid = true, bool allowSandbox = false)
    {
        var subs = new FakeSubscriptionRepository(seeded);
        var methods = new FakeBillingPaymentMethodRepository();
        var callbacks = new FakeBillingCallbackLog();
        // The REAL LiqPay translator, not a stub: every payload below is a genuine LiqPay callback shape,
        // and #5041 moved the decode/classify out of the handler without changing what those payloads do.
        // Swapping in a stub here would have made this suite pass while the LiqPay behaviour regressed.
        var handler = new ReconcileBillingWebhookHandler(
            new StubSignatureVerifier(signatureValid),
            new LiqPayBillingCallbackTranslator(new BillingReconcileOptions(allowSandbox)),
            new StubTokenHasher(), subs, methods, callbacks);
        return new TestEnv(handler, subs, methods, callbacks);
    }

    private sealed record TestEnv(
        ReconcileBillingWebhookHandler Handler,
        FakeSubscriptionRepository Subs,
        FakeBillingPaymentMethodRepository Methods,
        FakeBillingCallbackLog Callbacks);

    private sealed class StubSignatureVerifier(bool valid) : IBillingSignatureVerifier
    {
        public Task<bool> VerifyAsync(string data, string signature, CancellationToken cancellationToken)
            => Task.FromResult(valid);
    }

    private sealed class StubTokenHasher : IBillingTokenHasher
    {
        public string Hash(string token) => "hash:" + token;
    }

    // Subscription repo fake is the shared FlowOS.Tests.Unit.Platform.Application.FakeSubscriptionRepository.

    private sealed class FakeBillingPaymentMethodRepository : IBillingPaymentMethodRepository
    {
        public Task<IReadOnlyList<BillingPaymentMethod>> GetOfPersonAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId person, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> IsAccountDeletedAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId person, CancellationToken cancellationToken) => Task.FromResult(false);
        public List<BillingPaymentMethod> Saved { get; } = [];

        public Task AddAsync(BillingPaymentMethod method, CancellationToken cancellationToken)
        {
            Saved.Add(method);
            return Task.CompletedTask;
        }

        public Task<BillingPaymentMethod?> FindByIdAsync(BillingPaymentMethodId id, CancellationToken cancellationToken)
            => Task.FromResult(Saved.FirstOrDefault(m => m.Id == id));
    }

    private sealed class FakeBillingCallbackLog : IBillingCallbackLog
    {
        public HashSet<(string Order, string Status)> Recorded { get; } = [];

        public void Seed(string orderId, string status) => Recorded.Add((orderId, status));

        public bool IsRecorded(string orderId, string status) => Recorded.Contains((orderId, status));

        public Task<bool> IsProcessedAsync(string orderId, string status, CancellationToken cancellationToken)
            => Task.FromResult(Recorded.Contains((orderId, status)));

        public Task RecordAsync(string orderId, string status, DateTimeOffset processedAt, CancellationToken cancellationToken)
        {
            Recorded.Add((orderId, status));
            return Task.CompletedTask;
        }

        public Task<BillingCallbackRecord?> FindLatestByOrderIdAsync(string orderId, CancellationToken cancellationToken)
            => Task.FromResult<BillingCallbackRecord?>(null);
    }
}
