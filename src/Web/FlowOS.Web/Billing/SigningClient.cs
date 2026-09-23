// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Microsoft.Extensions.DependencyInjection;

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

    public SigningClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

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

    private async Task<SigningActionResult> SubmitSignedArtifactAsync(
        SubscriptionSubject subject, DocumentSigningRequestId requestId, byte[] artifact, CancellationToken cancellationToken)
    {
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
