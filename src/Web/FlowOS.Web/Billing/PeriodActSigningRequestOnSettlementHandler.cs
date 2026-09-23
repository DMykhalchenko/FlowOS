// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Billing;

/// <summary>
/// #6036 — a confirmed invoice settlement opens the recurring Акт приймання-передачі signing request:
/// render it (#6035), store the bytes, and open a <see cref="DocumentSigningRequest"/> pinned to the
/// rendered SHA-256. Web layer because it composes <c>ISigningDocumentRenderer</c>/<c>ISignedArtifactStore</c>
/// with the Subscription repository — the same reason every outbox consumer here is.
/// </summary>
/// <remarks>
/// <b>Requires a signer identity already on file.</b> #4507's own acceptance criterion — "who signs is not
/// always the person paying" — means this handler cannot invent one, and the outbox delivery has no live
/// user to ask. A subscription with <see cref="Subscription.SignerIdentity"/> still null when its invoice
/// settles is logged and left without a PeriodAct request; nothing re-drives it once the identity is later
/// set (a documented gap, not a silent one — see DEC-143's successor).
/// </remarks>
public sealed class PeriodActSigningRequestOnSettlementHandler : IOutboxEventHandler
{
    private readonly ISubscriptionRepository _subscriptions;
    private readonly IDocumentSigningRequestRepository _signingRequests;
    private readonly ISigningDocumentRenderer _renderer;
    private readonly ISignedArtifactStore _artifacts;
    private readonly ISubscriptionSubjectDisplayNameResolver _displayNames;
    private readonly ILogger<PeriodActSigningRequestOnSettlementHandler> _logger;

    public PeriodActSigningRequestOnSettlementHandler(
        ISubscriptionRepository subscriptions,
        IDocumentSigningRequestRepository signingRequests,
        ISigningDocumentRenderer renderer,
        ISignedArtifactStore artifacts,
        ISubscriptionSubjectDisplayNameResolver displayNames,
        ILogger<PeriodActSigningRequestOnSettlementHandler> logger)
    {
        _subscriptions = subscriptions;
        _signingRequests = signingRequests;
        _renderer = renderer;
        _artifacts = artifacts;
        _displayNames = displayNames;
        _logger = logger;
    }

    public string EventType => typeof(SubscriptionInvoiceSettlementConfirmed).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<SettlementPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.subscription_invoice_settlement_confirmed_unreadable");
        var invoiceId = new SubscriptionInvoiceId(payload.InvoiceId.Value);

        // At-least-once delivery (ADR-0015): a redelivery of the same confirmation must not open a second
        // request for the same invoice. Checked before touching Subscription at all.
        if (await _signingRequests.FindByInvoiceIdAsync(invoiceId, cancellationToken).ConfigureAwait(false) is not null)
        {
            _logger.LogInformation(
                "Ignoring {EventType} for invoice {InvoiceId}: a signing request already exists.",
                EventType, invoiceId.Value);
            return;
        }

        var subject = new SubscriptionSubject(payload.Subject.Kind, payload.Subject.Id);
        var subscription = await _subscriptions.FindBySubjectAsync(subject, cancellationToken).ConfigureAwait(false);
        var invoice = subscription?.Invoices.FirstOrDefault(i => i.Id == invoiceId);
        if (subscription is null || invoice is null)
        {
            _logger.LogWarning(
                "SubscriptionInvoiceSettlementConfirmed for invoice {InvoiceId} but no matching invoice exists. Not retried.",
                payload.InvoiceId.Value);
            return;
        }

        if (subscription.SignerIdentity is not { } signer)
        {
            _logger.LogWarning(
                "Invoice {InvoiceId} settled for subscription {SubscriptionId} but no signer identity is on " +
                "file — no PeriodAct signing request opened. Set one via SetSignerIdentityCommand and re-drive manually.",
                payload.InvoiceId.Value, subscription.Id.Value);
            return;
        }

        var displayName = await _displayNames.ResolveAsync(subject, cancellationToken).ConfigureAwait(false) ?? signer.FullName;

        var rendered = await _renderer.RenderPeriodActAsync(
            new PeriodActRenderInput(invoice.Reference, invoice.AmountKopecks, invoice.Period, invoice.IssuedAt, displayName, signer),
            cancellationToken).ConfigureAwait(false);

        var request = DocumentSigningRequest.Request(
            subscription.Id, subject, DocumentKind.PeriodAct, documentVersion: 1, signer, invoice.Id,
            rendered.Sha256Hex, payload.ConfirmedAt);

        await _artifacts.PutAsync(
            RenderedSigningDocumentReference.For(request.Id), rendered.Content, SigningDocumentContentTypes.Pdf, cancellationToken)
            .ConfigureAwait(false);

        await _signingRequests.AddAsync(request, cancellationToken).ConfigureAwait(false);
        await _signingRequests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "PeriodAct signing request {RequestId} opened for invoice {InvoiceId} on subscription {SubscriptionId}.",
            request.Id.Value, invoice.Id.Value, subscription.Id.Value);
    }

    private sealed record SettlementPayload(
        GuidValue SubscriptionId, SubjectPayload Subject, InvoiceIdValue InvoiceId, string ConfirmedBy, DateTimeOffset ConfirmedAt);

    private sealed record SubjectPayload(SubscriptionSubjectKind Kind, Guid Id);

    private sealed record GuidValue(Guid Value);

    private sealed record InvoiceIdValue(Guid Value);
}
