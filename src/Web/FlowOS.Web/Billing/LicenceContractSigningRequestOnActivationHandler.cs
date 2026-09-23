// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Billing;

/// <summary>
/// #6036 — payment landing (first activation, or a lapsed subject resubscribing) opens the licence-contract
/// signing request. <see cref="SubscriptionActivated"/>, not a purchase-intent event, per the owner ruling
/// on #4507: the signature follows payment and never gates it.
/// </summary>
/// <remarks>
/// <b>Idempotency covers redelivery AND resubscription differently, on purpose.</b> A redelivered event
/// finds the request <see cref="IDocumentSigningRequestRepository.FindOpenLicenceContractRequestAsync"/>
/// already opened and no-ops. A genuine resubscription after the FIRST contract reached a terminal state
/// (Signed/Expired/Cancelled) opens a NEW one — the same reasoning
/// <see cref="Subscription.RecordTermsAcceptance"/> already applies to accepted-terms evidence on #5364.
/// </remarks>
public sealed class LicenceContractSigningRequestOnActivationHandler : IOutboxEventHandler
{
    private readonly ISubscriptionRepository _subscriptions;
    private readonly IDocumentSigningRequestRepository _signingRequests;
    private readonly ISigningDocumentRenderer _renderer;
    private readonly ISignedArtifactStore _artifacts;
    private readonly ILicenceContractTextResolver _text;
    private readonly ISubscriptionSubjectDisplayNameResolver _displayNames;
    private readonly ILogger<LicenceContractSigningRequestOnActivationHandler> _logger;

    public LicenceContractSigningRequestOnActivationHandler(
        ISubscriptionRepository subscriptions,
        IDocumentSigningRequestRepository signingRequests,
        ISigningDocumentRenderer renderer,
        ISignedArtifactStore artifacts,
        ILicenceContractTextResolver text,
        ISubscriptionSubjectDisplayNameResolver displayNames,
        ILogger<LicenceContractSigningRequestOnActivationHandler> logger)
    {
        _subscriptions = subscriptions;
        _signingRequests = signingRequests;
        _renderer = renderer;
        _artifacts = artifacts;
        _text = text;
        _displayNames = displayNames;
        _logger = logger;
    }

    public string EventType => typeof(SubscriptionActivated).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<ActivatedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.subscription_activated_unreadable");
        var subject = new SubscriptionSubject(payload.Subject.Kind, payload.Subject.Id);
        var subscriptionId = new SubscriptionId(payload.SubscriptionId.Value);

        if (await _signingRequests.FindOpenLicenceContractRequestAsync(subscriptionId, cancellationToken)
            .ConfigureAwait(false) is not null)
        {
            _logger.LogInformation(
                "Ignoring {EventType} for subscription {SubscriptionId}: an open licence-contract request already exists.",
                EventType, subscriptionId.Value);
            return;
        }

        var subscription = await _subscriptions.FindBySubjectAsync(subject, cancellationToken).ConfigureAwait(false);
        if (subscription is null)
        {
            _logger.LogWarning(
                "SubscriptionActivated for {SubscriptionId} but no matching subscription exists. Not retried.",
                subscriptionId.Value);
            return;
        }

        if (subscription.SignerIdentity is not { } signer)
        {
            _logger.LogWarning(
                "Subscription {SubscriptionId} activated but no signer identity is on file — no " +
                "licence-contract signing request opened. Set one via SetSignerIdentityCommand and re-drive manually.",
                subscriptionId.Value);
            return;
        }

        var text = await _text.ResolveCurrentAsync(SupportedCultures.Default, cancellationToken).ConfigureAwait(false);
        if (text is null)
        {
            _logger.LogWarning(
                "Subscription {SubscriptionId} activated but no licence-contract document is published — " +
                "no signing request opened. Publish one via /platform/legal and re-drive manually.",
                subscriptionId.Value);
            return;
        }

        var displayName = await _displayNames.ResolveAsync(subject, cancellationToken).ConfigureAwait(false) ?? signer.FullName;

        var rendered = await _renderer.RenderLicenceContractAsync(
            new LicenceContractRenderInput(text, displayName, signer), cancellationToken).ConfigureAwait(false);

        var request = DocumentSigningRequest.Request(
            subscriptionId, subject, DocumentKind.LicenceContract, text.Version, signer, invoiceId: null,
            rendered.Sha256Hex, payload.ActivatedAt);

        await _artifacts.PutAsync(
            RenderedSigningDocumentReference.For(request.Id), rendered.Content, SigningDocumentContentTypes.Pdf, cancellationToken)
            .ConfigureAwait(false);

        await _signingRequests.AddAsync(request, cancellationToken).ConfigureAwait(false);
        await _signingRequests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "Licence-contract signing request {RequestId} opened for subscription {SubscriptionId}.",
            request.Id.Value, subscriptionId.Value);
    }

    private sealed record ActivatedPayload(
        GuidValue SubscriptionId, SubjectPayload Subject, SubscriptionPlan Plan, DateTimeOffset ActivatedAt);

    private sealed record SubjectPayload(SubscriptionSubjectKind Kind, Guid Id);

    private sealed record GuidValue(Guid Value);
}
