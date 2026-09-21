// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Privacy;

/// <summary>
/// #4619 — the dossier reached the person, so the privacy request is discharged: the last hop of the
/// automated path.
/// </summary>
/// <remarks>
/// <para><b>The two aggregates meet HERE and nowhere else.</b> <c>DataExportPackage</c> deliberately
/// cannot reach <c>PrivacyRequest</c> — that is what keeps the manual admin path (#4533) working as the
/// fallback whenever the automated one fails, since a failed package leaves the request untouched and in
/// the operator queue. They are joined by an event through the outbox, and this is the join.</para>
///
/// <para><b>Idempotent through the existing invariant, not around it.</b>
/// <c>PrivacyRequest.Complete</c> refuses a second resolution with
/// <c>privacy.request_already_resolved</c>, so a redelivery — or an operator who finished the same
/// request by hand while the message was in flight — is caught by the aggregate and swallowed here. The
/// operator's record WINS: their <c>ResolvedBy</c> is who actually discharged the obligation, and
/// overwriting it with <c>system:data-export</c> would destroy the one fact that state exists to
/// keep.</para>
/// </remarks>
public sealed class CompletePrivacyRequestOnPackageDeliveryHandler : IOutboxEventHandler
{
    // Not a person, and shaped so it cannot be mistaken for one: the audit trail must say the machine did
    // this, because the whole point of #4539 is that nobody had to.
    internal const string ResolvedBy = "system:data-export";

    private readonly ResolvePrivacyRequestHandler _resolve;
    private readonly ILogger<CompletePrivacyRequestOnPackageDeliveryHandler> _logger;

    public CompletePrivacyRequestOnPackageDeliveryHandler(
        ResolvePrivacyRequestHandler resolve,
        ILogger<CompletePrivacyRequestOnPackageDeliveryHandler> logger)
    {
        _resolve = resolve;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Platform.Domain.Privacy.DataExportPackageDelivered).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<DataExportPackageDeliveredPayload>(message.Payload);

        if (payload?.RequestId is null || payload.PackageId is null)
            throw new InvalidOperationException("outbox.data_export_delivered_unreadable");

        try
        {
            await _resolve.HandleAsync(
                new ResolvePrivacyRequestCommand(
                    new PrivacyRequestId(payload.RequestId.Value),
                    Completed: true,
                    ResolvedBy,
                    Note: null,
                    // The link WITHOUT its token. `ArtifactReference` is rendered in the platform privacy
                    // queue, so the tokenised form would hand every operator who opens it a working key to
                    // this person's complete dossier — the opposite of a credential addressed to one
                    // recipient. What is recorded is where the export was handed over, which is what the
                    // #4533 invariant asks for.
                    DataExportDownloadEndpoints.ArtifactReferenceFor(new DataExportPackageId(payload.PackageId.Value)),
                    // The system resolver: no operator to attribute this to, and inventing one would be a false entry.
                    Operator: null),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message is "privacy.request_already_resolved")
        {
            _logger.LogInformation(
                "Privacy request {RequestId} was already resolved when its export package was delivered — left as it stands.",
                payload.RequestId.Value);
        }
        catch (InvalidOperationException ex) when (ex.Message is "privacy.request_not_found")
        {
            // Nothing a retry fixes, and a throw would redeliver this row forever.
            _logger.LogWarning(
                "The delivered export package names privacy request {RequestId}, which does not exist.",
                payload.RequestId.Value);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // Every other domain refusal, including invariants PrivacyRequest grows later. Not rethrown
            // for the reason the two arms above are not: this runs from the outbox, and a refusal that is
            // redelivered is still a refusal. The request stays open and in the operator queue, which is
            // the fallback the whole automated path is built around.
            _logger.LogWarning(
                "The domain refused completing privacy request {RequestId} on package delivery: {Code}.",
                payload.RequestId.Value, ex.Message);
        }
    }

    private sealed record DataExportPackageDeliveredPayload(
        GuidValue? ActorId,
        GuidValue? PackageId,
        GuidValue? RequestId,
        string? ArtifactReference,
        DateTimeOffset DeliveredAtUtc);

    private sealed record GuidValue(Guid Value);
}
