// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

/// <summary>#5983 — the invoice detail's read, composed entirely from the Platform module's own aggregates.</summary>
public sealed class GetSubscriptionForOperatorHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 22, 12, 0, 0, TimeSpan.Zero);
    private static readonly OperatorContext Operator = TestOperator.Context;

    [Fact]
    public async Task Handle_UnknownSubject_ReturnsNull_AndWritesNoAuditEntry_BecauseNothingWasOpened()
    {
        var audit = new RecordingOperatorAuditRepository();
        var handler = new GetSubscriptionForOperatorHandler(
            NoSubscription(), Substitute.For<IBillingPaymentMethodRepository>(),
            Substitute.For<IDocumentSigningRequestRepository>(), Substitute.For<IBillingCallbackLog>(), audit.Trail());

        var detail = await handler.HandleAsync(
            new GetSubscriptionForOperatorQuery(Operator, SubscriptionSubjectKind.Studio, Guid.NewGuid()), CancellationToken.None);

        Assert.Null(detail);
        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task Handle_AnExistingSubscriptionWithNoCardAndNoChargeInFlight_ComposesEverythingItHas_AndAuditsOnce()
    {
        var subject = SubscriptionSubject.Studio(new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(Guid.NewGuid()));
        var subscription = Subscription.StartTrial(subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        subscription.IssueInvoice("INV-1", 480000, Now);

        var subscriptions = Substitute.For<ISubscriptionRepository>();
        subscriptions.FindBySubjectAsync(subject, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Subscription?>(subscription));

        var paymentMethods = Substitute.For<IBillingPaymentMethodRepository>();
        var signingRequests = Substitute.For<IDocumentSigningRequestRepository>();
        signingRequests
            .ListBySubscriptionIdAsync(subscription.Id, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<DocumentSigningRequest>>([]));
        var callbacks = Substitute.For<IBillingCallbackLog>();
        var audit = new RecordingOperatorAuditRepository();

        var handler = new GetSubscriptionForOperatorHandler(subscriptions, paymentMethods, signingRequests, callbacks, audit.Trail());

        var detail = await handler.HandleAsync(
            new GetSubscriptionForOperatorQuery(Operator, subject.Kind, subject.Id), CancellationToken.None);

        Assert.NotNull(detail);
        Assert.Same(subscription, detail.Subscription);
        Assert.Single(detail.Invoices);
        Assert.Null(detail.PaymentMethod);
        Assert.Empty(detail.SigningRequests);
        Assert.Null(detail.InFlightCallback);

        // No card on file, so the payment-method port is never even asked.
        await paymentMethods.DidNotReceive().FindByIdAsync(Arg.Any<BillingPaymentMethodId>(), Arg.Any<CancellationToken>());
        // No charge in flight, so the callback log is never even asked — it would be a proxy for nothing.
        await callbacks.DidNotReceive().FindLatestByOrderIdAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());

        var entry = Assert.Single(audit.Entries);
        Assert.Equal(OperatorAuditActions.SubscriptionsOpen, entry.Action);
        Assert.Equal(OperatorAuditSubjectKind.Subscription, entry.SubjectKind);
        Assert.Equal(subject.Id, entry.SubjectId);
        Assert.Equal(subject.Id, entry.SubjectStudioId);
    }

    [Fact]
    public async Task Handle_APractitionerSubject_CarriesNoSubjectStudioIdOnTheAuditEntry()
    {
        var subject = SubscriptionSubject.Practitioner(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New());
        var subscription = Subscription.StartTrial(subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));

        var subscriptions = Substitute.For<ISubscriptionRepository>();
        subscriptions.FindBySubjectAsync(subject, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Subscription?>(subscription));
        var signingRequests = Substitute.For<IDocumentSigningRequestRepository>();
        signingRequests
            .ListBySubscriptionIdAsync(subscription.Id, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<DocumentSigningRequest>>([]));
        var audit = new RecordingOperatorAuditRepository();

        var handler = new GetSubscriptionForOperatorHandler(
            subscriptions, Substitute.For<IBillingPaymentMethodRepository>(), signingRequests,
            Substitute.For<IBillingCallbackLog>(), audit.Trail());

        await handler.HandleAsync(new GetSubscriptionForOperatorQuery(Operator, subject.Kind, subject.Id), CancellationToken.None);

        var entry = Assert.Single(audit.Entries);
        Assert.Null(entry.SubjectStudioId);
    }

    [Fact]
    public async Task Handle_AChargeInFlight_ReadsTheLatestCallbackForThatOrderId_NeverAHistory()
    {
        var subject = SubscriptionSubject.Studio(new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(Guid.NewGuid()));
        var subscription = Subscription.StartTrial(subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        subscription.AttachPaymentMethod(BillingPaymentMethodId.New(), Now);
        subscription.BeginCharge("order-1", BillingChargePurpose.Renewal, Now);

        var subscriptions = Substitute.For<ISubscriptionRepository>();
        subscriptions.FindBySubjectAsync(subject, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Subscription?>(subscription));
        var signingRequests = Substitute.For<IDocumentSigningRequestRepository>();
        signingRequests
            .ListBySubscriptionIdAsync(subscription.Id, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<DocumentSigningRequest>>([]));
        var callbacks = Substitute.For<IBillingCallbackLog>();
        var record = new BillingCallbackRecord("success", Now);
        callbacks.FindLatestByOrderIdAsync("order-1", Arg.Any<CancellationToken>()).Returns(Task.FromResult<BillingCallbackRecord?>(record));

        var handler = new GetSubscriptionForOperatorHandler(
            subscriptions, Substitute.For<IBillingPaymentMethodRepository>(), signingRequests, callbacks, new RecordingOperatorAuditRepository().Trail());

        var detail = await handler.HandleAsync(new GetSubscriptionForOperatorQuery(Operator, subject.Kind, subject.Id), CancellationToken.None);

        Assert.Same(record, detail!.InFlightCallback);
    }

    [Fact]
    public async Task Handle_MoreSigningRequestsThanTheCap_TruncatesAndSaysSo()
    {
        var subject = SubscriptionSubject.Studio(new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(Guid.NewGuid()));
        var subscription = Subscription.StartTrial(subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));

        var subscriptions = Substitute.For<ISubscriptionRepository>();
        subscriptions.FindBySubjectAsync(subject, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Subscription?>(subscription));

        var over = GetSubscriptionForOperatorHandler.SigningRequestCap + 1;
        IReadOnlyList<DocumentSigningRequest> many = [.. Enumerable.Range(0, over).Select(_ =>
            DocumentSigningRequest.Request(
                subscription.Id, subject, DocumentKind.LicenceContract, 1,
                new SigningIdentity("Test Signer", SignerRole.AccountHolder, null), null,
                "53a3e43502b80d90a05ebdbd77ca82e78f8b300bdfb741595bd82fc537dacd81", Now))];

        var signingRequests = Substitute.For<IDocumentSigningRequestRepository>();
        signingRequests
            .ListBySubscriptionIdAsync(subscription.Id, GetSubscriptionForOperatorHandler.SigningRequestCap + 1, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(many));

        var handler = new GetSubscriptionForOperatorHandler(
            subscriptions, Substitute.For<IBillingPaymentMethodRepository>(), signingRequests,
            Substitute.For<IBillingCallbackLog>(), new RecordingOperatorAuditRepository().Trail());

        var detail = await handler.HandleAsync(new GetSubscriptionForOperatorQuery(Operator, subject.Kind, subject.Id), CancellationToken.None);

        Assert.True(detail!.SigningRequestsTruncated);
        Assert.Equal(GetSubscriptionForOperatorHandler.SigningRequestCap, detail.SigningRequests.Count);
    }

    [Fact]
    public async Task Handle_WhenTheAuditWriteFails_ThrowsAnAuditFailure_SoNoDataIsReturned()
    {
        var subject = SubscriptionSubject.Studio(new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(Guid.NewGuid()));
        var subscription = Subscription.StartTrial(subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));

        var subscriptions = Substitute.For<ISubscriptionRepository>();
        subscriptions.FindBySubjectAsync(subject, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Subscription?>(subscription));
        var signingRequests = Substitute.For<IDocumentSigningRequestRepository>();
        signingRequests
            .ListBySubscriptionIdAsync(subscription.Id, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<DocumentSigningRequest>>([]));
        var trail = new OperatorAuditTrail(new FailingAuditRepository());

        var handler = new GetSubscriptionForOperatorHandler(
            subscriptions, Substitute.For<IBillingPaymentMethodRepository>(), signingRequests,
            Substitute.For<IBillingCallbackLog>(), trail);

        await Assert.ThrowsAsync<OperatorAuditFailedException>(() =>
            handler.HandleAsync(new GetSubscriptionForOperatorQuery(Operator, subject.Kind, subject.Id), CancellationToken.None));
    }

    // A local double, not the shared RecordingOperatorAuditRepository: this is the ONE test that needs the
    // audit write itself to fail, and the shared fake has no failure mode (it exists for staged-change
    // tests where SaveChangesAsync is the caller's own transaction, never the audit's).
    private sealed class FailingAuditRepository : IOperatorAuditRepository
    {
        public void Add(OperatorAuditEntry entry) { }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => throw new InvalidOperationException("db unavailable");

        public Task<bool> ExistsForSourceEventAsync(Guid sourceEventId, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<IReadOnlyList<OperatorAuditEntry>> ListAsync(
            OperatorAuditFilter filter, int skip, int take, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<OperatorAuditEntry>>([]);

        public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) => Task.FromResult(0);
    }

    private static ISubscriptionRepository NoSubscription()
    {
        var repository = Substitute.For<ISubscriptionRepository>();
        repository.FindBySubjectAsync(Arg.Any<SubscriptionSubject>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<Subscription?>(null));
        return repository;
    }
}
