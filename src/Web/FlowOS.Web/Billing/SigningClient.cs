// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Access;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Web.Localization;
using FlowOS.Web.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Billing;

// The subject's own «Документи до підпису» section on SubscriptionSettingsBody (spec §"Documents to
// sign", #5363) — the ONLY caller of StartSigningSessionCommand/SubmitSignedArtifactCommand in the
// product. #5356 built and unit-tested both handlers ahead of this UI, deliberately (their own doc
// comments name #5363 as the wiring task). Same ADR-0014 pattern as SubscriptionBillingClient: every
// operation resolves its repositories/handlers from a fresh IServiceScopeFactory child scope so this
// body never races a sibling settings body's circuit-scoped PlatformDbContext (#2453).
//
// A SUBJECT CHECK IS MANDATORY here (spec: "the commands take only a RequestId, so without it any
// authenticated user could sign or probe another subject's request") — neither command carries a subject
// of its own, so this client is the only place that can refuse a cross-subject request before it reaches
// the aggregate. A mismatch reads as not_found, never forbidden: it must not disclose that a request with
// that id exists for someone else.
public interface ISigningClient
{
    Task<IReadOnlyList<SigningRequestView>> ListForPractitionerAsync(PlatformActorId actor, CancellationToken cancellationToken);

    Task<IReadOnlyList<SigningRequestView>> ListForTenantAsync(TenantId tenant, CancellationToken cancellationToken);

    // FileKey is the only enabled provider (spec: "Дія.Підпис is not wired ... no provider picker").
    Task<SigningActionResult> StartSigningSessionForPractitionerAsync(
        PlatformActorId actor, DocumentSigningRequestId requestId, CancellationToken cancellationToken);

    Task<SigningActionResult> StartSigningSessionForTenantAsync(
        TenantId tenant, DocumentSigningRequestId requestId, CancellationToken cancellationToken);

    Task<SigningActionResult> SubmitSignedArtifactForPractitionerAsync(
        PlatformActorId actor, DocumentSigningRequestId requestId, byte[] artifact, CancellationToken cancellationToken);

    Task<SigningActionResult> SubmitSignedArtifactForTenantAsync(
        TenantId tenant, DocumentSigningRequestId requestId, byte[] artifact, CancellationToken cancellationToken);

    // #6038 — VerificationFailed -> AwaitingSignature, same request, keeping Provider (#6037's
    // RetrySigningHandler, orphaned until this client wires it). Same subject-check requirement as
    // Start/Submit above.
    Task<SigningActionResult> RetrySigningForPractitionerAsync(
        PlatformActorId actor, DocumentSigningRequestId requestId, CancellationToken cancellationToken);

    Task<SigningActionResult> RetrySigningForTenantAsync(
        TenantId tenant, DocumentSigningRequestId requestId, CancellationToken cancellationToken);

    // #6084/DEC-144 point 2 — the named, accepted gap: PeriodActSigningRequestOnSettlementHandler and
    // LicenceContractSigningRequestOnActivationHandler READ Subscription.SignerIdentity and DEFER (open
    // nothing) when it is absent, because their triggering event has already drained and nothing re-fires
    // it. Called right after a successful SetSignerIdentityCommand (SubscriptionSettingsBody's own «Особа,
    // що підписує» section), this re-opens exactly what those handlers would have opened had the identity
    // already been on file — best-effort: a rendering/storage failure here must not read as the identity
    // SAVE having failed, so failures are swallowed (logged), never thrown to the caller.
    Task BackfillMissingSigningRequestsForPractitionerAsync(PlatformActorId actor, CancellationToken cancellationToken);

    Task BackfillMissingSigningRequestsForTenantAsync(TenantId tenant, CancellationToken cancellationToken);
}

public sealed record SigningActionResult(bool Success, string? ErrorCode)
{
    public static SigningActionResult Ok() => new(true, null);

    public static SigningActionResult Fail(string errorCode) => new(false, errorCode);
}

// Flat read projection for one row — newest first (spec: "One line-row per request, newest first").
// PeriodAnchor is the linked invoice's issue date for a PeriodAct (there is no calendar period recorded
// anywhere else on the request); null for a LicenceContract, which has no per-invoice anchor.
// AttemptCount defaults to 0 so every pre-#6038 call site (fakes, existing tests) that predates this
// field keeps compiling unchanged; only the retry/exhaustion paths need to pass a real value.
public sealed record SigningRequestView(
    DocumentSigningRequestId Id,
    DocumentKind Kind,
    DateTimeOffset? PeriodAnchor,
    SigningStatus Status,
    string? CertificateSubject,
    DateTimeOffset? SignedAt,
    string? FailureReason,
    int AttemptCount = 0);

public sealed class SigningClient : ISigningClient
{
    // #5983's own read bound (DEC-093) — a subject with more signing requests than this has never
    // existed; this is a display cap, not a domain limit.
    private const int ListLimit = 50;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ISpaceOwnerGuard _owner;

    public SigningClient(IServiceScopeFactory scopeFactory, ISpaceOwnerGuard owner)
    {
        _scopeFactory = scopeFactory;
        _owner = owner;
    }

    // DEC-257 / #7435 — the signing documents are the tariff's and the invoices' paperwork, so a STUDIO's are the OWNER's: an administrator sees none
    // and signs none. A practitioner's own documents have no owner/administrator split.
    private async Task<bool> IsRefusedAsync(SubscriptionSubject subject, CancellationToken cancellationToken)
        => subject.Kind == SubscriptionSubjectKind.Studio
           && !await _owner.IsOwnerOfAsync(new TenantId(subject.Id), cancellationToken).ConfigureAwait(false);

    public Task<IReadOnlyList<SigningRequestView>> ListForPractitionerAsync(PlatformActorId actor, CancellationToken cancellationToken)
        => ListAsync(SubscriptionSubject.Practitioner(actor), cancellationToken);

    public Task<IReadOnlyList<SigningRequestView>> ListForTenantAsync(TenantId tenant, CancellationToken cancellationToken)
        => ListAsync(SubscriptionSubject.Studio(tenant), cancellationToken);

    public Task<SigningActionResult> StartSigningSessionForPractitionerAsync(
        PlatformActorId actor, DocumentSigningRequestId requestId, CancellationToken cancellationToken)
        => StartSigningSessionAsync(SubscriptionSubject.Practitioner(actor), requestId, cancellationToken);

    public Task<SigningActionResult> StartSigningSessionForTenantAsync(
        TenantId tenant, DocumentSigningRequestId requestId, CancellationToken cancellationToken)
        => StartSigningSessionAsync(SubscriptionSubject.Studio(tenant), requestId, cancellationToken);

    public Task<SigningActionResult> SubmitSignedArtifactForPractitionerAsync(
        PlatformActorId actor, DocumentSigningRequestId requestId, byte[] artifact, CancellationToken cancellationToken)
        => SubmitSignedArtifactAsync(SubscriptionSubject.Practitioner(actor), requestId, artifact, cancellationToken);

    public Task<SigningActionResult> SubmitSignedArtifactForTenantAsync(
        TenantId tenant, DocumentSigningRequestId requestId, byte[] artifact, CancellationToken cancellationToken)
        => SubmitSignedArtifactAsync(SubscriptionSubject.Studio(tenant), requestId, artifact, cancellationToken);

    public Task<SigningActionResult> RetrySigningForPractitionerAsync(
        PlatformActorId actor, DocumentSigningRequestId requestId, CancellationToken cancellationToken)
        => RetrySigningAsync(SubscriptionSubject.Practitioner(actor), requestId, cancellationToken);

    public Task<SigningActionResult> RetrySigningForTenantAsync(
        TenantId tenant, DocumentSigningRequestId requestId, CancellationToken cancellationToken)
        => RetrySigningAsync(SubscriptionSubject.Studio(tenant), requestId, cancellationToken);

    private async Task<IReadOnlyList<SigningRequestView>> ListAsync(SubscriptionSubject subject, CancellationToken cancellationToken)
    {
        if (await IsRefusedAsync(subject, cancellationToken).ConfigureAwait(false))
            return [];

        await using var scope = _scopeFactory.CreateAsyncScope();
        var subscriptions = scope.ServiceProvider.GetRequiredService<ISubscriptionRepository>();

        var subscription = await subscriptions.FindBySubjectAsync(subject, cancellationToken).ConfigureAwait(false);
        if (subscription is null)
            return [];

        var requests = scope.ServiceProvider.GetRequiredService<IDocumentSigningRequestRepository>();
        var signing = await requests
            .ListBySubscriptionIdAsync(subscription.Id, ListLimit, cancellationToken)
            .ConfigureAwait(false);

        return [.. signing.Select(r => new SigningRequestView(
            r.Id,
            r.Kind,
            r.InvoiceId is { } invoiceId ? subscription.Invoices.FirstOrDefault(i => i.Id == invoiceId)?.IssuedAt : null,
            r.Status,
            r.Proof?.CertificateSubject,
            r.Proof?.SignedAt,
            r.FailureReason,
            r.AttemptCount))];
    }

    private async Task<SigningActionResult> StartSigningSessionAsync(
        SubscriptionSubject subject, DocumentSigningRequestId requestId, CancellationToken cancellationToken)
    {
        if (await IsRefusedAsync(subject, cancellationToken).ConfigureAwait(false))
            return SigningActionResult.Fail(SpaceAccessErrors.OwnerOnly);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var requests = scope.ServiceProvider.GetRequiredService<IDocumentSigningRequestRepository>();

        var request = await requests.FindByIdAsync(requestId, cancellationToken).ConfigureAwait(false);
        if (request is null || request.Subject != subject)
            return SigningActionResult.Fail("platform.signing.request_not_found");

        var handler = scope.ServiceProvider.GetRequiredService<StartSigningSessionHandler>();
        try
        {
            await handler
                .HandleAsync(new StartSigningSessionCommand(requestId, SignatureProvider.FileKey), DateTimeOffset.UtcNow, cancellationToken)
                .ConfigureAwait(false);
            return SigningActionResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            return SigningActionResult.Fail(ex.Message);
        }
    }

    private async Task<SigningActionResult> RetrySigningAsync(
        SubscriptionSubject subject, DocumentSigningRequestId requestId, CancellationToken cancellationToken)
    {
        if (await IsRefusedAsync(subject, cancellationToken).ConfigureAwait(false))
            return SigningActionResult.Fail(SpaceAccessErrors.OwnerOnly);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var requests = scope.ServiceProvider.GetRequiredService<IDocumentSigningRequestRepository>();

        var request = await requests.FindByIdAsync(requestId, cancellationToken).ConfigureAwait(false);
        if (request is null || request.Subject != subject)
            return SigningActionResult.Fail("platform.signing.request_not_found");

        var handler = scope.ServiceProvider.GetRequiredService<RetrySigningHandler>();
        try
        {
            await handler
                .HandleAsync(new RetrySigningCommand(requestId), DateTimeOffset.UtcNow, cancellationToken)
                .ConfigureAwait(false);
            return SigningActionResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            return SigningActionResult.Fail(ex.Message);
        }
    }

    public Task BackfillMissingSigningRequestsForPractitionerAsync(PlatformActorId actor, CancellationToken cancellationToken)
        => BackfillMissingSigningRequestsAsync(SubscriptionSubject.Practitioner(actor), cancellationToken);

    public Task BackfillMissingSigningRequestsForTenantAsync(TenantId tenant, CancellationToken cancellationToken)
        => BackfillMissingSigningRequestsAsync(SubscriptionSubject.Studio(tenant), cancellationToken);

    // Read-then-write against the same two idempotency checks the outbox handlers themselves guard with —
    // no stronger than that. A settlement/activation event queued just before this call drains through
    // OutboxDrainWorker in the same narrow window can race this method exactly as two redeliveries of the
    // SAME handler could already race each other (no DB unique constraint backs either check); this is not
    // a new risk shape, just a second caller exercising an already-accepted one (code review finding,
    // #6084). Worth a real fix (a unique index on InvoiceId, or routing both through one path) if it is
    // ever observed, not speculatively here.
    private async Task BackfillMissingSigningRequestsAsync(SubscriptionSubject subject, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<SigningClient>>();

        try
        {
            var subscriptions = scope.ServiceProvider.GetRequiredService<ISubscriptionRepository>();
            var subscription = await subscriptions.FindBySubjectAsync(subject, cancellationToken).ConfigureAwait(false);
            if (subscription is null || subscription.SignerIdentity is not { } signer)
                return;

            var requests = scope.ServiceProvider.GetRequiredService<IDocumentSigningRequestRepository>();
            var now = DateTimeOffset.UtcNow;

            // Targeted per-invoice lookup — the SAME idempotency read PeriodActSigningRequestOnSettlementHandler
            // itself uses (FindByInvoiceIdAsync), not a capped ListBySubscriptionIdAsync bulk read. A subject
            // with more than the list's display cap (50, DEC-093) of accumulated requests would otherwise have
            // its oldest invoices silently excluded from "existing", making this backfill open a DUPLICATE
            // request for an invoice that already has one (code review finding, #6084).
            var confirmedInvoices = subscription.Invoices.Where(i => i.Status == SubscriptionInvoiceStatus.Confirmed);
            foreach (var invoice in confirmedInvoices)
            {
                if (await requests.FindByInvoiceIdAsync(invoice.Id, cancellationToken).ConfigureAwait(false) is not null)
                    continue;

                await OpenPeriodActAsync(scope, subscription, invoice, signer, now, cancellationToken).ConfigureAwait(false);
            }

            // Same targeted idempotency read LicenceContractSigningRequestOnActivationHandler itself uses
            // (FindOpenLicenceContractRequestAsync — an OPEN request already covers this activation). Not
            // "has any LicenceContract request ever existed": that reading (this method's own earlier shape)
            // would refuse to open one for a genuine resubscription whose FIRST contract already reached a
            // terminal state, which is exactly the case the live handler's own idempotency deliberately
            // allows through (a lapsed subject who resubscribes concludes a NEW contract, DEC-144 point 4).
            if (subscription.Status == SubscriptionStatus.Active
                && await requests.FindOpenLicenceContractRequestAsync(subscription.Id, cancellationToken).ConfigureAwait(false) is null)
            {
                await OpenLicenceContractAsync(scope, subscription, signer, now, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            // Best-effort: the identity write already succeeded and was already reported to the caller as
            // a success. A backfill hiccup (rendering, storage, an unpublished licence document) must not
            // retroactively make that read as a failure — it stays a documented, logged gap, same as the
            // two outbox handlers' own deferral.
            logger.LogWarning(ex, "Signing-request backfill failed for subject {SubjectKind}/{SubjectId}.", subject.Kind, subject.Id);
        }
    }

    private static async Task OpenPeriodActAsync(
        AsyncServiceScope scope, Subscription subscription, SubscriptionInvoice invoice, SigningIdentity signer,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        var renderer = scope.ServiceProvider.GetRequiredService<ISigningDocumentRenderer>();
        var artifacts = scope.ServiceProvider.GetRequiredService<ISignedArtifactStore>();
        var displayNames = scope.ServiceProvider.GetRequiredService<ISubscriptionSubjectDisplayNameResolver>();
        var requests = scope.ServiceProvider.GetRequiredService<IDocumentSigningRequestRepository>();

        var displayName = await displayNames.ResolveAsync(subscription.Subject, cancellationToken).ConfigureAwait(false) ?? signer.FullName;
        var rendered = await renderer.RenderPeriodActAsync(
            new PeriodActRenderInput(invoice.Reference, invoice.AmountKopecks, invoice.Period, invoice.IssuedAt, displayName, signer),
            cancellationToken).ConfigureAwait(false);

        var request = DocumentSigningRequest.Request(
            subscription.Id, subscription.Subject, DocumentKind.PeriodAct, documentVersion: 1, signer, invoice.Id,
            rendered.Sha256Hex, now);

        await artifacts.PutAsync(
            RenderedSigningDocumentReference.For(request.Id), rendered.Content, SigningDocumentContentTypes.Pdf, cancellationToken)
            .ConfigureAwait(false);

        await requests.AddAsync(request, cancellationToken).ConfigureAwait(false);
        await requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task OpenLicenceContractAsync(
        AsyncServiceScope scope, Subscription subscription, SigningIdentity signer, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var text = scope.ServiceProvider.GetRequiredService<ILicenceContractTextResolver>();
        var resolved = await text.ResolveCurrentAsync(SupportedCultures.Default, cancellationToken).ConfigureAwait(false);
        if (resolved is null)
            return;

        var renderer = scope.ServiceProvider.GetRequiredService<ISigningDocumentRenderer>();
        var artifacts = scope.ServiceProvider.GetRequiredService<ISignedArtifactStore>();
        var displayNames = scope.ServiceProvider.GetRequiredService<ISubscriptionSubjectDisplayNameResolver>();
        var requests = scope.ServiceProvider.GetRequiredService<IDocumentSigningRequestRepository>();

        var displayName = await displayNames.ResolveAsync(subscription.Subject, cancellationToken).ConfigureAwait(false) ?? signer.FullName;
        var rendered = await renderer.RenderLicenceContractAsync(
            new LicenceContractRenderInput(resolved, displayName, signer), cancellationToken).ConfigureAwait(false);

        var request = DocumentSigningRequest.Request(
            subscription.Id, subscription.Subject, DocumentKind.LicenceContract, resolved.Version, signer, invoiceId: null,
            rendered.Sha256Hex, now);

        await artifacts.PutAsync(
            RenderedSigningDocumentReference.For(request.Id), rendered.Content, SigningDocumentContentTypes.Pdf, cancellationToken)
            .ConfigureAwait(false);

        await requests.AddAsync(request, cancellationToken).ConfigureAwait(false);
        await requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<SigningActionResult> SubmitSignedArtifactAsync(
        SubscriptionSubject subject, DocumentSigningRequestId requestId, byte[] artifact, CancellationToken cancellationToken)
    {
        if (await IsRefusedAsync(subject, cancellationToken).ConfigureAwait(false))
            return SigningActionResult.Fail(SpaceAccessErrors.OwnerOnly);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var requests = scope.ServiceProvider.GetRequiredService<IDocumentSigningRequestRepository>();

        var request = await requests.FindByIdAsync(requestId, cancellationToken).ConfigureAwait(false);
        if (request is null || request.Subject != subject)
            return SigningActionResult.Fail("platform.signing.request_not_found");

        var handler = scope.ServiceProvider.GetRequiredService<SubmitSignedArtifactHandler>();
        try
        {
            // A VerificationFailed outcome is recorded, not thrown — the row re-reads to show it. Only an
            // invalid transition (status already moved on) or the not-found case above refuses the call.
            await handler
                .HandleAsync(new SubmitSignedArtifactCommand(requestId, artifact), DateTimeOffset.UtcNow, cancellationToken)
                .ConfigureAwait(false);
            return SigningActionResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            return SigningActionResult.Fail(ex.Message);
        }
    }
}
