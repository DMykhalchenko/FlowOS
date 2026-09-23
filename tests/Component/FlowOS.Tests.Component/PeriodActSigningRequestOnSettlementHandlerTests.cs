using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Web.Billing;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #6036 — SubscriptionInvoiceSettlementConfirmed opens the recurring Акт signing request. Payloads are
// produced by serializing the REAL event (never hand-written JSON), mirroring
// MembershipGrantOnSettlementHandlerTests's own reasoning: the question is whether the handler reads what
// the outbox actually stores.
public sealed class PeriodActSigningRequestOnSettlementHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 23, 12, 0, 0, TimeSpan.Zero);
    private static readonly SigningIdentity Signer = new("Наталя Коваль", SignerRole.AccountHolder, null);

    [Fact]
    public async Task AConfirmedSettlement_RendersStoresAndOpensTheRequest()
    {
        var (subscription, invoiceId) = ASettledSubscriptionWithSigner();
        var subscriptions = SubscriptionRepository(subscription);
        var signingRequests = Substitute.For<IDocumentSigningRequestRepository>();
        signingRequests.FindByInvoiceIdAsync(invoiceId, Arg.Any<CancellationToken>()).Returns((DocumentSigningRequest?)null);
        var renderer = Substitute.For<ISigningDocumentRenderer>();
        var rendered = new RenderedSigningDocument([1, 2, 3], "a".PadLeft(64, '0'));
        renderer.RenderPeriodActAsync(Arg.Any<PeriodActRenderInput>(), Arg.Any<CancellationToken>()).Returns(rendered);
        var artifacts = Substitute.For<ISignedArtifactStore>();
        var displayNames = Substitute.For<ISubscriptionSubjectDisplayNameResolver>();
        displayNames.ResolveAsync(subscription.Subject, Arg.Any<CancellationToken>()).Returns("Студія «Гармонія»");

        var handler = Handler(subscriptions, signingRequests, renderer, artifacts, displayNames);

        await handler.HandleAsync(SettlementMessage(subscription, invoiceId), CancellationToken.None);

        await signingRequests.Received(1).AddAsync(
            Arg.Is<DocumentSigningRequest>(r =>
                r.Kind == DocumentKind.PeriodAct && r.InvoiceId == invoiceId && r.DocumentSha256 == rendered.Sha256Hex),
            Arg.Any<CancellationToken>());
        await signingRequests.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await artifacts.Received(1).PutAsync(
            Arg.Any<string>(), rendered.Content, SigningDocumentContentTypes.Pdf, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ARedeliveredSettlement_DoesNotOpenASecondRequest()
    {
        var (subscription, invoiceId) = ASettledSubscriptionWithSigner();
        var subscriptions = SubscriptionRepository(subscription);
        var signingRequests = Substitute.For<IDocumentSigningRequestRepository>();
        var existing = DocumentSigningRequest.Request(
            subscription.Id, subscription.Subject, DocumentKind.PeriodAct, 1, Signer, invoiceId,
            "a".PadLeft(64, '0'), Now);
        signingRequests.FindByInvoiceIdAsync(invoiceId, Arg.Any<CancellationToken>()).Returns(existing);
        var renderer = Substitute.For<ISigningDocumentRenderer>();
        var artifacts = Substitute.For<ISignedArtifactStore>();
        var displayNames = Substitute.For<ISubscriptionSubjectDisplayNameResolver>();

        var handler = Handler(subscriptions, signingRequests, renderer, artifacts, displayNames);

        await handler.HandleAsync(SettlementMessage(subscription, invoiceId), CancellationToken.None);

        await signingRequests.DidNotReceive().AddAsync(Arg.Any<DocumentSigningRequest>(), Arg.Any<CancellationToken>());
        await renderer.DidNotReceive().RenderPeriodActAsync(Arg.Any<PeriodActRenderInput>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task NoSignerIdentityOnFile_OpensNoRequest()
    {
        var subscription = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        subscription.Activate(Now, Now.AddMonths(1));
        var invoiceId = subscription.IssueInvoice("INV-1", 150_00, Now);
        subscription.ConfirmInvoiceSettlement(invoiceId, "operator", Now);
        // Deliberately no SetSignerIdentity call.

        var subscriptions = SubscriptionRepository(subscription);
        var signingRequests = Substitute.For<IDocumentSigningRequestRepository>();
        signingRequests.FindByInvoiceIdAsync(invoiceId, Arg.Any<CancellationToken>()).Returns((DocumentSigningRequest?)null);
        var renderer = Substitute.For<ISigningDocumentRenderer>();
        var artifacts = Substitute.For<ISignedArtifactStore>();
        var displayNames = Substitute.For<ISubscriptionSubjectDisplayNameResolver>();

        var handler = Handler(subscriptions, signingRequests, renderer, artifacts, displayNames);

        await handler.HandleAsync(SettlementMessage(subscription, invoiceId), CancellationToken.None);

        await signingRequests.DidNotReceive().AddAsync(Arg.Any<DocumentSigningRequest>(), Arg.Any<CancellationToken>());
        await renderer.DidNotReceive().RenderPeriodActAsync(Arg.Any<PeriodActRenderInput>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void DeclaresTheEventTypeItIsFor()
    {
        var handler = Handler(
            Substitute.For<ISubscriptionRepository>(), Substitute.For<IDocumentSigningRequestRepository>(),
            Substitute.For<ISigningDocumentRenderer>(), Substitute.For<ISignedArtifactStore>(),
            Substitute.For<ISubscriptionSubjectDisplayNameResolver>());

        Assert.Equal(typeof(SubscriptionInvoiceSettlementConfirmed).FullName, handler.EventType);
    }

    private static (Subscription Subscription, SubscriptionInvoiceId InvoiceId) ASettledSubscriptionWithSigner()
    {
        var subscription = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        subscription.Activate(Now, Now.AddMonths(1));
        var invoiceId = subscription.IssueInvoice("INV-1", 150_00, Now);
        subscription.ConfirmInvoiceSettlement(invoiceId, "operator", Now);
        subscription.SetSignerIdentity(Signer, Now);
        return (subscription, invoiceId);
    }

    private static SubscriptionSubject AStudio() => SubscriptionSubject.Studio(TenantId.New());

    private static ISubscriptionRepository SubscriptionRepository(Subscription subscription)
    {
        var subscriptions = Substitute.For<ISubscriptionRepository>();
        subscriptions.FindBySubjectAsync(subscription.Subject, Arg.Any<CancellationToken>()).Returns(subscription);
        return subscriptions;
    }

    private static PeriodActSigningRequestOnSettlementHandler Handler(
        ISubscriptionRepository subscriptions,
        IDocumentSigningRequestRepository signingRequests,
        ISigningDocumentRenderer renderer,
        ISignedArtifactStore artifacts,
        ISubscriptionSubjectDisplayNameResolver displayNames) =>
        new(subscriptions, signingRequests, renderer, artifacts, displayNames,
            NullLogger<PeriodActSigningRequestOnSettlementHandler>.Instance);

    private static OutboxMessage SettlementMessage(Subscription subscription, SubscriptionInvoiceId invoiceId)
    {
        var domainEvent = new SubscriptionInvoiceSettlementConfirmed(
            subscription.Id, subscription.Subject, invoiceId, "operator", Now);
        return OutboxMessage.For(
            null, typeof(SubscriptionInvoiceSettlementConfirmed).FullName!, JsonSerializer.Serialize(domainEvent), Now);
    }
}
