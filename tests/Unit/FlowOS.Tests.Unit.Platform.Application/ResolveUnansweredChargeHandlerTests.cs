// SPDX-License-Identifier: Apache-2.0
using System.Collections.Concurrent;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Infrastructure.Billing;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #12379 — a charge the acquirer never answered: the operator reads the merchant cabinet and records what happened
// (board PlatformSubsChargeStuck). The marker is cleared through the same transitions the bank's own answer would drive.
public sealed class ResolveUnansweredChargeHandlerTests
{
    private static readonly SubscriptionSubject Subject = SubscriptionSubject.Studio(new TenantId(Guid.NewGuid()));
    private static readonly DateTimeOffset Charged = new(2026, 9, 1, 9, 20, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset DayLater = Charged.AddHours(25);
    private const string Reason = "Checked the monobank cabinet";

    [Fact]
    public async Task WentThrough_RenewsThePeriod_ClearsTheMarker_AndAuditsTheReason()
    {
        var (sub, orderId) = InFlightRenewal();
        var env = Env(sub);
        var before = sub.CurrentPeriodEndsAt;

        await env.ResolveAsync(orderId, wentThrough: true, DayLater);

        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.True(sub.CurrentPeriodEndsAt > before);
        Assert.Null(sub.PendingChargeOrderId);
        Assert.Equal(OperatorAuditActions.SubscriptionsChargeSettle, Assert.Single(env.Audit.Entries).Action);
    }

    [Fact]
    public async Task DidNotGoThrough_StartsDunning_AndClearsTheMarker()
    {
        var (sub, orderId) = InFlightRenewal();
        var env = Env(sub);

        await env.ResolveAsync(orderId, wentThrough: false, DayLater);

        Assert.Equal(SubscriptionStatus.PastDue, sub.Status);
        Assert.Equal(1, sub.DunningAttempt);
        Assert.Null(sub.PendingChargeOrderId);
        Assert.Equal(OperatorAuditActions.SubscriptionsChargeReject, Assert.Single(env.Audit.Entries).Action);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AChargeYoungerThanADay_IsNotResolvable(bool wentThrough)
    {
        var (sub, orderId) = InFlightRenewal();
        var env = Env(sub);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => env.ResolveAsync(orderId, wentThrough, Charged.AddHours(23)));

        Assert.Equal("platform.subscription.charge_still_awaited", ex.Message);
        Assert.Equal(orderId, sub.PendingChargeOrderId);
        Assert.Equal(0, env.Subscriptions.SaveCount);
        Assert.Empty(env.Audit.Entries);
    }

    [Fact]
    public async Task AnOrderThatIsNoLongerTheOneInFlight_IsRefused()
    {
        var (sub, _) = InFlightRenewal();
        var env = Env(sub);
        var other = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject, BillingPeriod.Month).ToOrderId();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => env.ResolveAsync(other, wentThrough: true, DayLater));

        Assert.Equal("platform.subscription.charge_changed", ex.Message);
        Assert.Equal(0, env.Subscriptions.SaveCount);
        Assert.Empty(env.Audit.Entries);
    }

    [Fact]
    public async Task AnOrderWhoseSubjectHasNoSubscription_IsRefused_NotAcknowledged()
    {
        var (sub, _) = InFlightRenewal();
        var env = Env(sub);
        var stranger = BillingOrderReference.New(
            BillingChargePurpose.Renewal, SubscriptionSubject.Studio(new TenantId(Guid.NewGuid())), BillingPeriod.Month).ToOrderId();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => env.ResolveAsync(stranger, wentThrough: true, DayLater));

        Assert.Equal("platform.subscription.charge_changed", ex.Message);
        Assert.Equal(0, env.Subscriptions.SaveCount);
    }

    [Fact]
    public async Task AReasonTooShort_IsRefused_BeforeAnythingChanges()
    {
        var (sub, orderId) = InFlightRenewal();
        var env = Env(sub);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => env.Handler.HandleAsync(
            new ResolveUnansweredChargeCommand(TestOperator.Context, Subject, orderId, true, "short"), DayLater, CancellationToken.None));

        Assert.Equal("platform.subscription.reason_required", ex.Message);
        Assert.Equal(orderId, sub.PendingChargeOrderId);
        Assert.Empty(env.Audit.Entries);
    }

    [Fact]
    public async Task TheBanksLateSuccess_AfterWentThrough_GrantsNoSecondPeriod()
    {
        var (sub, orderId) = InFlightRenewal();
        var env = Env(sub);
        await env.ResolveAsync(orderId, wentThrough: true, DayLater);
        var granted = sub.CurrentPeriodEndsAt;

        await env.BankAnswersAsync(orderId, BillingChargeOutcome.Success);

        Assert.Equal(granted, sub.CurrentPeriodEndsAt);
    }

    [Fact]
    public async Task TheBanksLateFailure_AfterWentThrough_ChangesNothing()
    {
        var (sub, orderId) = InFlightRenewal();
        var env = Env(sub);
        await env.ResolveAsync(orderId, wentThrough: true, DayLater);

        await env.BankAnswersAsync(orderId, BillingChargeOutcome.Failure);

        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Equal(0, sub.DunningAttempt);
    }

    // The money was taken after all: the period is granted, whatever the operator had recorded.
    [Fact]
    public async Task TheBanksLateSuccess_AfterDidNotGoThrough_IsStillApplied()
    {
        var (sub, orderId) = InFlightRenewal();
        var env = Env(sub);
        await env.ResolveAsync(orderId, wentThrough: false, DayLater);

        await env.BankAnswersAsync(orderId, BillingChargeOutcome.Success);

        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Equal(0, sub.DunningAttempt);
    }

    [Fact]
    public async Task WentThrough_ForAConversion_ActivatesTheTrial()
    {
        var (sub, orderId) = InFlightConversion();
        var env = Env(sub);

        await env.ResolveAsync(orderId, wentThrough: true, DayLater);

        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Null(sub.PendingChargeOrderId);
    }

    // A never-paid card earns no grace: the trial lapses, and a success that arrives afterwards is recorded as unapplied.
    [Fact]
    public async Task DidNotGoThrough_ForAConversion_LapsesTheTrial_AndALateSuccessGrantsNothing()
    {
        var (sub, orderId) = InFlightConversion();
        var env = Env(sub);
        await env.ResolveAsync(orderId, wentThrough: false, DayLater);
        sub.ClearDomainEvents();

        await env.BankAnswersAsync(orderId, BillingChargeOutcome.Success);

        Assert.Equal(SubscriptionStatus.Suspended, sub.Status);
        Assert.Contains(sub.DomainEvents, e => e is SubscriptionPaymentUnapplied);
    }

    private static (Subscription, string) InFlightRenewal()
    {
        var sub = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Charged.AddDays(-45), TimeSpan.FromDays(14));
        sub.AttachPaymentMethod(BillingPaymentMethodId.New(), Charged.AddDays(-45));
        sub.Activate(Charged.AddDays(-30), Charged);
        var orderId = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject, BillingPeriod.Month).ToOrderId();
        sub.BeginCharge(orderId, BillingChargePurpose.Renewal, Charged);
        return (sub, orderId);
    }

    private static (Subscription, string) InFlightConversion()
    {
        var sub = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Charged.AddDays(-14), TimeSpan.FromDays(14));
        sub.AttachPaymentMethod(BillingPaymentMethodId.New(), Charged.AddDays(-14));
        var orderId = BillingOrderReference.New(BillingChargePurpose.Conversion, Subject, BillingPeriod.Month).ToOrderId();
        sub.BeginCharge(orderId, BillingChargePurpose.Conversion, Charged);
        return (sub, orderId);
    }

    private static TestEnv Env(Subscription sub)
    {
        var subscriptions = new FakeSubscriptionRepository(sub);
        var audit = new RecordingOperatorAuditRepository();
        var reconcile = new ReconcileBillingWebhookHandler(
            new NoVerifier(), new LiqPayBillingCallbackTranslator(new BillingReconcileOptions(AllowSandboxSuccess: false)),
            new NoHasher(), subscriptions, new NoMethodRepository(), new CallbackLog());
        return new TestEnv(new ResolveUnansweredChargeHandler(reconcile, new OperatorAuditTrail(audit)), reconcile, subscriptions, audit);
    }

    private sealed record TestEnv(
        ResolveUnansweredChargeHandler Handler, ReconcileBillingWebhookHandler Reconcile,
        FakeSubscriptionRepository Subscriptions, RecordingOperatorAuditRepository Audit)
    {
        public Task ResolveAsync(string orderId, bool wentThrough, DateTimeOffset now)
            => Handler.HandleAsync(
                new ResolveUnansweredChargeCommand(TestOperator.Context, Subject, orderId, wentThrough, Reason), now, CancellationToken.None);

        public Task BankAnswersAsync(string orderId, BillingChargeOutcome outcome)
            => Reconcile.ReconcileResultAsync(
                new BillingCallbackResult(orderId, outcome == BillingChargeOutcome.Success ? "success" : "failure", outcome),
                CancellationToken.None);
    }

    private sealed class NoVerifier : IBillingSignatureVerifier
    {
        public Task<bool> VerifyAsync(string data, string signature, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class NoHasher : IBillingTokenHasher
    {
        public string Hash(string token) => throw new NotSupportedException();
    }

    private sealed class NoMethodRepository : IBillingPaymentMethodRepository
    {
        public Task<IReadOnlyList<BillingPaymentMethod>> GetOfPersonAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId person, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> IsAccountDeletedAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId person, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task AddAsync(BillingPaymentMethod method, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<BillingPaymentMethod?> FindByIdAsync(BillingPaymentMethodId id, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class CallbackLog : IBillingCallbackLog
    {
        private readonly ConcurrentDictionary<(string, string), byte> _seen = new();
        public Task<bool> IsProcessedAsync(string orderId, string status, CancellationToken cancellationToken)
            => Task.FromResult(_seen.ContainsKey((orderId, status)));
        public Task RecordAsync(string orderId, string status, DateTimeOffset processedAt, CancellationToken cancellationToken)
        {
            _seen.TryAdd((orderId, status), 0);
            return Task.CompletedTask;
        }
        public Task<BillingCallbackRecord?> FindLatestByOrderIdAsync(string orderId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
