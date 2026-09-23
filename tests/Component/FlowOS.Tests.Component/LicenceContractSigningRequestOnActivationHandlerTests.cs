using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Web.Billing;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #6036 — SubscriptionActivated opens the licence-contract signing request. Payloads are produced by
// serializing the REAL event, same reasoning as PeriodActSigningRequestOnSettlementHandlerTests.
public sealed class LicenceContractSigningRequestOnActivationHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 23, 12, 0, 0, TimeSpan.Zero);
    private static readonly SigningIdentity Signer = new("Наталя Коваль", SignerRole.AccountHolder, null);
    private static readonly LicenceContractText Text = new("Договір приєднання", "# Розділ 1\n\nТекст.", 3, Now.AddDays(-30));

    [Fact]
    public async Task AnActivation_RendersStoresAndOpensTheRequest()
    {
        var subscription = AnActivatedSubscriptionWithSigner();
        var subscriptions = SubscriptionRepository(subscription);
        var signingRequests = Substitute.For<IDocumentSigningRequestRepository>();
        signingRequests.FindOpenLicenceContractRequestAsync(subscription.Id, Arg.Any<CancellationToken>())
            .Returns((DocumentSigningRequest?)null);
        var renderer = Substitute.For<ISigningDocumentRenderer>();
        var rendered = new RenderedSigningDocument([1, 2, 3], "b".PadLeft(64, '0'));
        renderer.RenderLicenceContractAsync(Arg.Any<LicenceContractRenderInput>(), Arg.Any<CancellationToken>()).Returns(rendered);
        var artifacts = Substitute.For<ISignedArtifactStore>();
        var text = Substitute.For<ILicenceContractTextResolver>();
        text.ResolveCurrentAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Text);
        var displayNames = Substitute.For<ISubscriptionSubjectDisplayNameResolver>();
        displayNames.ResolveAsync(subscription.Subject, Arg.Any<CancellationToken>()).Returns("Студія «Гармонія»");

        var handler = Handler(subscriptions, signingRequests, renderer, artifacts, text, displayNames);

        await handler.HandleAsync(ActivatedMessage(subscription), CancellationToken.None);

        await signingRequests.Received(1).AddAsync(
            Arg.Is<DocumentSigningRequest>(r =>
                r.Kind == DocumentKind.LicenceContract && r.InvoiceId == null && r.DocumentSha256 == rendered.Sha256Hex
                && r.DocumentVersion == Text.Version),
            Arg.Any<CancellationToken>());
        await signingRequests.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await artifacts.Received(1).PutAsync(
            Arg.Any<string>(), rendered.Content, SigningDocumentContentTypes.Pdf, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnOpenRequestAlreadyExists_OpensNoSecondOne()
    {
        var subscription = AnActivatedSubscriptionWithSigner();
        var subscriptions = SubscriptionRepository(subscription);
        var signingRequests = Substitute.For<IDocumentSigningRequestRepository>();
        var existing = DocumentSigningRequest.Request(
            subscription.Id, subscription.Subject, DocumentKind.LicenceContract, 1, Signer, null,
            "b".PadLeft(64, '0'), Now);
        signingRequests.FindOpenLicenceContractRequestAsync(subscription.Id, Arg.Any<CancellationToken>()).Returns(existing);
        var renderer = Substitute.For<ISigningDocumentRenderer>();
        var artifacts = Substitute.For<ISignedArtifactStore>();
        var text = Substitute.For<ILicenceContractTextResolver>();
        var displayNames = Substitute.For<ISubscriptionSubjectDisplayNameResolver>();

        var handler = Handler(subscriptions, signingRequests, renderer, artifacts, text, displayNames);

        await handler.HandleAsync(ActivatedMessage(subscription), CancellationToken.None);

        await signingRequests.DidNotReceive().AddAsync(Arg.Any<DocumentSigningRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task NoSignerIdentityOnFile_OpensNoRequest()
    {
        var subscription = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        subscription.Activate(Now, Now.AddMonths(1));
        // Deliberately no SetSignerIdentity call.

        var subscriptions = SubscriptionRepository(subscription);
        var signingRequests = Substitute.For<IDocumentSigningRequestRepository>();
        signingRequests.FindOpenLicenceContractRequestAsync(subscription.Id, Arg.Any<CancellationToken>())
            .Returns((DocumentSigningRequest?)null);
        var renderer = Substitute.For<ISigningDocumentRenderer>();
        var artifacts = Substitute.For<ISignedArtifactStore>();
        var text = Substitute.For<ILicenceContractTextResolver>();
        var displayNames = Substitute.For<ISubscriptionSubjectDisplayNameResolver>();

        var handler = Handler(subscriptions, signingRequests, renderer, artifacts, text, displayNames);

        await handler.HandleAsync(ActivatedMessage(subscription), CancellationToken.None);

        await signingRequests.DidNotReceive().AddAsync(Arg.Any<DocumentSigningRequest>(), Arg.Any<CancellationToken>());
        await renderer.DidNotReceive().RenderLicenceContractAsync(Arg.Any<LicenceContractRenderInput>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task NoLicenceContractPublished_OpensNoRequest()
    {
        var subscription = AnActivatedSubscriptionWithSigner();
        var subscriptions = SubscriptionRepository(subscription);
        var signingRequests = Substitute.For<IDocumentSigningRequestRepository>();
        signingRequests.FindOpenLicenceContractRequestAsync(subscription.Id, Arg.Any<CancellationToken>())
            .Returns((DocumentSigningRequest?)null);
        var renderer = Substitute.For<ISigningDocumentRenderer>();
        var artifacts = Substitute.For<ISignedArtifactStore>();
        var text = Substitute.For<ILicenceContractTextResolver>();
        text.ResolveCurrentAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((LicenceContractText?)null);
        var displayNames = Substitute.For<ISubscriptionSubjectDisplayNameResolver>();

        var handler = Handler(subscriptions, signingRequests, renderer, artifacts, text, displayNames);

        await handler.HandleAsync(ActivatedMessage(subscription), CancellationToken.None);

        await signingRequests.DidNotReceive().AddAsync(Arg.Any<DocumentSigningRequest>(), Arg.Any<CancellationToken>());
        await renderer.DidNotReceive().RenderLicenceContractAsync(Arg.Any<LicenceContractRenderInput>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void DeclaresTheEventTypeItIsFor()
    {
        var handler = Handler(
            Substitute.For<ISubscriptionRepository>(), Substitute.For<IDocumentSigningRequestRepository>(),
            Substitute.For<ISigningDocumentRenderer>(), Substitute.For<ISignedArtifactStore>(),
            Substitute.For<ILicenceContractTextResolver>(), Substitute.For<ISubscriptionSubjectDisplayNameResolver>());

        Assert.Equal(typeof(SubscriptionActivated).FullName, handler.EventType);
    }

    private static Subscription AnActivatedSubscriptionWithSigner()
    {
        var subscription = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        subscription.Activate(Now, Now.AddMonths(1));
        subscription.SetSignerIdentity(Signer, Now);
        return subscription;
    }

    private static SubscriptionSubject AStudio() => SubscriptionSubject.Studio(TenantId.New());

    private static ISubscriptionRepository SubscriptionRepository(Subscription subscription)
    {
        var subscriptions = Substitute.For<ISubscriptionRepository>();
        subscriptions.FindBySubjectAsync(subscription.Subject, Arg.Any<CancellationToken>()).Returns(subscription);
        return subscriptions;
    }

    private static LicenceContractSigningRequestOnActivationHandler Handler(
        ISubscriptionRepository subscriptions,
        IDocumentSigningRequestRepository signingRequests,
        ISigningDocumentRenderer renderer,
        ISignedArtifactStore artifacts,
        ILicenceContractTextResolver text,
        ISubscriptionSubjectDisplayNameResolver displayNames) =>
        new(subscriptions, signingRequests, renderer, artifacts, text, displayNames,
            NullLogger<LicenceContractSigningRequestOnActivationHandler>.Instance);

    private static OutboxMessage ActivatedMessage(Subscription subscription)
    {
        var domainEvent = new SubscriptionActivated(subscription.Id, subscription.Subject, subscription.Plan, Now);
        return OutboxMessage.For(null, typeof(SubscriptionActivated).FullName!, JsonSerializer.Serialize(domainEvent), Now);
    }
}
