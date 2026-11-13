// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Web.Billing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #6084/DEC-144 point 2 — SigningClient.BackfillMissingSigningRequestsFor*Async re-opens what
// PeriodActSigningRequestOnSettlementHandler/LicenceContractSigningRequestOnActivationHandler had to defer
// (log a warning, open nothing) because their triggering event had already drained by the time a signer
// identity was set. It reads idempotency the SAME way those two handlers do — FindByInvoiceIdAsync /
// FindOpenLicenceContractRequestAsync, never a capped ListBySubscriptionIdAsync bulk read (code review
// finding: the capped list could silently exclude an old invoice's existing request and open a duplicate).
// SigningClient resolves its dependencies from a fresh IServiceScopeFactory child scope per operation
// (ADR-0014), so these tests build a real (non-mocked) scope factory over NSubstitute fakes registered as
// singletons — the same shape PeriodActSigningRequestOnSettlementHandlerTests uses for the handler itself,
// extended with the one extra indirection SigningClient's own pattern requires.
public sealed class SigningRequestBackfillTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 23, 12, 0, 0, TimeSpan.Zero);
    private static readonly SigningIdentity Signer = new("Наталя Коваль", SignerRole.AccountHolder, null);

    [Fact]
    public async Task SignerIdentityOnFile_OpensTheMissingPeriodActRequest_ForAConfirmedInvoiceWithNone()
    {
        var subscription = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        subscription.Activate(Now, Now.AddMonths(1));
        var invoiceId = subscription.IssueInvoice("INV-1", 150_00, Now);
        subscription.ConfirmInvoiceSettlement(invoiceId, "operator", Now);
        subscription.SetSignerIdentity(Signer, Now);

        var signingRequests = Substitute.For<IDocumentSigningRequestRepository>();
        signingRequests.FindByInvoiceIdAsync(invoiceId, Arg.Any<CancellationToken>()).Returns((DocumentSigningRequest?)null);
        // FindOpenLicenceContractRequestAsync is left unstubbed (NSubstitute default: null) — the
        // subscription is Active, so the licence-contract branch also runs, finds no published text
        // (textResolver unstubbed too), and no-ops. Received(1) below matches only the PeriodAct call, so
        // that branch running alongside this one does not affect the assertion.
        var renderer = Substitute.For<ISigningDocumentRenderer>();
        var rendered = new RenderedSigningDocument([1, 2, 3], "a".PadLeft(64, '0'));
        renderer.RenderPeriodActAsync(Arg.Any<PeriodActRenderInput>(), Arg.Any<CancellationToken>()).Returns(rendered);

        var client = ClientFor(subscription, signingRequests, renderer, out var artifacts, out _);

        await client.BackfillMissingSigningRequestsForTenantAsync(AsTenant(subscription), CancellationToken.None);

        await signingRequests.Received(1).AddAsync(
            Arg.Is<DocumentSigningRequest>(r => r.Kind == DocumentKind.PeriodAct && r.InvoiceId == invoiceId),
            Arg.Any<CancellationToken>());
        await signingRequests.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await artifacts.Received(1).PutAsync(
            Arg.Any<string>(), rendered.Content, SigningDocumentContentTypes.Pdf, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnInvoiceThatAlreadyHasARequest_IsSkipped()
    {
        var subscription = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        subscription.Activate(Now, Now.AddMonths(1));
        var invoiceId = subscription.IssueInvoice("INV-1", 150_00, Now);
        subscription.ConfirmInvoiceSettlement(invoiceId, "operator", Now);
        subscription.SetSignerIdentity(Signer, Now);

        var existing = DocumentSigningRequest.Request(
            subscription.Id, subscription.Subject, DocumentKind.PeriodAct, 1, Signer, invoiceId, "a".PadLeft(64, '0'), Now);

        var signingRequests = Substitute.For<IDocumentSigningRequestRepository>();
        signingRequests.FindByInvoiceIdAsync(invoiceId, Arg.Any<CancellationToken>()).Returns(existing);
        var renderer = Substitute.For<ISigningDocumentRenderer>();

        var client = ClientFor(subscription, signingRequests, renderer, out _, out _);

        await client.BackfillMissingSigningRequestsForTenantAsync(AsTenant(subscription), CancellationToken.None);

        await renderer.DidNotReceive().RenderPeriodActAsync(Arg.Any<PeriodActRenderInput>(), Arg.Any<CancellationToken>());
        await signingRequests.DidNotReceive().AddAsync(Arg.Any<DocumentSigningRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task NoSignerIdentityOnFile_DoesNothing()
    {
        // Calling the backfill on a subscription that STILL has no identity on file (a caller-bug guard —
        // SubscriptionSettingsBody only ever calls this right after a SUCCESSFUL SetSignerIdentityCommand
        // — but defence in depth: this must never render/store/open anything either way).
        var subscription = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        subscription.Activate(Now, Now.AddMonths(1));
        var invoiceId = subscription.IssueInvoice("INV-1", 150_00, Now);
        subscription.ConfirmInvoiceSettlement(invoiceId, "operator", Now);

        var signingRequests = Substitute.For<IDocumentSigningRequestRepository>();
        var renderer = Substitute.For<ISigningDocumentRenderer>();

        var client = ClientFor(subscription, signingRequests, renderer, out _, out _);

        await client.BackfillMissingSigningRequestsForTenantAsync(AsTenant(subscription), CancellationToken.None);

        await renderer.DidNotReceive().RenderPeriodActAsync(Arg.Any<PeriodActRenderInput>(), Arg.Any<CancellationToken>());
        await signingRequests.DidNotReceive().FindByInvoiceIdAsync(Arg.Any<SubscriptionInvoiceId>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ActiveWithNoOpenLicenceContractRequest_OpensOne_WhenTextIsPublished()
    {
        var subscription = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        subscription.Activate(Now, Now.AddMonths(1));
        subscription.SetSignerIdentity(Signer, Now);

        var signingRequests = Substitute.For<IDocumentSigningRequestRepository>();
        signingRequests.FindOpenLicenceContractRequestAsync(subscription.Id, Arg.Any<CancellationToken>())
            .Returns((DocumentSigningRequest?)null);
        var renderer = Substitute.For<ISigningDocumentRenderer>();
        var rendered = new RenderedSigningDocument([4, 5, 6], "b".PadLeft(64, '0'));
        renderer.RenderLicenceContractAsync(Arg.Any<LicenceContractRenderInput>(), Arg.Any<CancellationToken>()).Returns(rendered);
        var text = new LicenceContractText("Договір", "...", 1, Now);

        var client = ClientFor(subscription, signingRequests, renderer, out var artifacts, out var textResolver, text);

        await client.BackfillMissingSigningRequestsForTenantAsync(AsTenant(subscription), CancellationToken.None);

        await signingRequests.Received(1).AddAsync(
            Arg.Is<DocumentSigningRequest>(r => r.Kind == DocumentKind.LicenceContract && r.InvoiceId == null),
            Arg.Any<CancellationToken>());
        await artifacts.Received(1).PutAsync(
            Arg.Any<string>(), rendered.Content, SigningDocumentContentTypes.Pdf, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ActiveWithAnOpenLicenceContractRequest_DoesNotOpenASecondOne()
    {
        var subscription = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        subscription.Activate(Now, Now.AddMonths(1));
        subscription.SetSignerIdentity(Signer, Now);

        var open = DocumentSigningRequest.Request(
            subscription.Id, subscription.Subject, DocumentKind.LicenceContract, 1, Signer, null, "a".PadLeft(64, '0'), Now);

        var signingRequests = Substitute.For<IDocumentSigningRequestRepository>();
        signingRequests.FindOpenLicenceContractRequestAsync(subscription.Id, Arg.Any<CancellationToken>()).Returns(open);
        var renderer = Substitute.For<ISigningDocumentRenderer>();

        var client = ClientFor(subscription, signingRequests, renderer, out _, out var textResolver);

        await client.BackfillMissingSigningRequestsForTenantAsync(AsTenant(subscription), CancellationToken.None);

        await renderer.DidNotReceive().RenderLicenceContractAsync(Arg.Any<LicenceContractRenderInput>(), Arg.Any<CancellationToken>());
        await textResolver.DidNotReceive().ResolveCurrentAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    // #6084 code review — the corrected idempotency read is "an OPEN request exists", not "one ever
    // existed": a prior LicenceContract request that already reached a TERMINAL state (Signed here) must
    // NOT block opening a new one, matching LicenceContractSigningRequestOnActivationHandler's own rule
    // for a genuine resubscription (DEC-144 point 4). This is the opposite of what this test asserted
    // before the fix, when the backfill's own idempotency read was wider than the live handler's.
    [Fact]
    public async Task ActiveWithOnlyATerminalLicenceContractRequest_StillOpensANewOne()
    {
        var subscription = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        subscription.Activate(Now, Now.AddMonths(1));
        subscription.SetSignerIdentity(Signer, Now);

        var signingRequests = Substitute.For<IDocumentSigningRequestRepository>();
        // A terminal (Signed) request is not OPEN, so the repository's own open-only query correctly
        // reports none — this test only needs to stub what FindOpenLicenceContractRequestAsync returns,
        // not construct the terminal row itself (the repository call is the seam under test).
        signingRequests.FindOpenLicenceContractRequestAsync(subscription.Id, Arg.Any<CancellationToken>())
            .Returns((DocumentSigningRequest?)null);
        var renderer = Substitute.For<ISigningDocumentRenderer>();
        var rendered = new RenderedSigningDocument([7, 8, 9], "d".PadLeft(64, '0'));
        renderer.RenderLicenceContractAsync(Arg.Any<LicenceContractRenderInput>(), Arg.Any<CancellationToken>()).Returns(rendered);
        var text = new LicenceContractText("Договір", "...", 1, Now);

        var client = ClientFor(subscription, signingRequests, renderer, out _, out _, text);

        await client.BackfillMissingSigningRequestsForTenantAsync(AsTenant(subscription), CancellationToken.None);

        await signingRequests.Received(1).AddAsync(
            Arg.Is<DocumentSigningRequest>(r => r.Kind == DocumentKind.LicenceContract),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ARenderingFailure_IsSwallowed_NeverThrownToTheCaller()
    {
        // Best-effort (spec: "a rendering/storage hiccup ... must not read as the identity SAVE having
        // failed"). The identity write already succeeded by the time this runs.
        var subscription = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        subscription.Activate(Now, Now.AddMonths(1));
        var invoiceId = subscription.IssueInvoice("INV-1", 150_00, Now);
        subscription.ConfirmInvoiceSettlement(invoiceId, "operator", Now);
        subscription.SetSignerIdentity(Signer, Now);

        var signingRequests = Substitute.For<IDocumentSigningRequestRepository>();
        signingRequests.FindByInvoiceIdAsync(invoiceId, Arg.Any<CancellationToken>()).Returns((DocumentSigningRequest?)null);
        var renderer = Substitute.For<ISigningDocumentRenderer>();
        renderer.RenderPeriodActAsync(Arg.Any<PeriodActRenderInput>(), Arg.Any<CancellationToken>())
            .Returns<RenderedSigningDocument>(_ => throw new InvalidOperationException("boom"));

        var client = ClientFor(subscription, signingRequests, renderer, out _, out _);

        // Must complete without throwing.
        await client.BackfillMissingSigningRequestsForTenantAsync(AsTenant(subscription), CancellationToken.None);
    }

    private static SubscriptionSubject AStudio() => SubscriptionSubject.Studio(TenantId.New());

    // SubscriptionSubject.Studio(TenantId) stores the tenant's Guid as Subject.Id — reconstructing it here
    // avoids threading a separate TenantId through every test alongside the subscription it seeded.
    private static TenantId AsTenant(Subscription subscription) => new(subscription.Subject.Id);

    private static ISigningClient ClientFor(
        Subscription subscription,
        IDocumentSigningRequestRepository signingRequests,
        ISigningDocumentRenderer renderer,
        out ISignedArtifactStore artifacts,
        out ILicenceContractTextResolver textResolver,
        LicenceContractText? licenceContractText = null)
    {
        var subscriptions = Substitute.For<ISubscriptionRepository>();
        subscriptions.FindBySubjectAsync(subscription.Subject, Arg.Any<CancellationToken>()).Returns(subscription);

        artifacts = Substitute.For<ISignedArtifactStore>();
        textResolver = Substitute.For<ILicenceContractTextResolver>();
        textResolver.ResolveCurrentAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(licenceContractText);
        var displayNames = Substitute.For<ISubscriptionSubjectDisplayNameResolver>();
        displayNames.ResolveAsync(subscription.Subject, Arg.Any<CancellationToken>()).Returns("Студія «Гармонія»");

        var services = new ServiceCollection();
        services.AddSingleton(subscriptions);
        services.AddSingleton(signingRequests);
        services.AddSingleton(renderer);
        services.AddSingleton(artifacts);
        services.AddSingleton(textResolver);
        services.AddSingleton(displayNames);
        services.AddSingleton<ILogger<SigningClient>>(NullLogger<SigningClient>.Instance);
        var provider = services.BuildServiceProvider();

        return new SigningClient(provider.GetRequiredService<IServiceScopeFactory>(), new OwnerOfEverySpace());
    }

    private sealed class OwnerOfEverySpace : FlowOS.Web.Security.ISpaceOwnerGuard
    {
        public Task<bool> IsOwnerOfAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId space, CancellationToken cancellationToken) => Task.FromResult(true);
    }
}
