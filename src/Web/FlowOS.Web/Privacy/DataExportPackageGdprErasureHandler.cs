// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Web.Privacy;

// #4666 — the GDPR-erasure-triggered half of archive collection, mirroring
// PractitionerIntegrationGdprErasureHandler's own shape (#4417): consumes PrivacyRequestCompleted, filtered
// to RequestType == AccountDeletion, the platform's existing "an erasure obligation was discharged" signal
// (#3860/#3883). An actor with a data-export package on file takes it with them right away, rather than
// waiting out its delivery link the way the ordinary sweep does (DataExportArchiveCollectionWorker) — the
// task's own DoD is explicit this must not wait for expiry.
public sealed class DataExportPackageGdprErasureHandler : IOutboxEventHandler
{
    private readonly CollectDataExportArchivesForErasureHandler _collect;

    public DataExportPackageGdprErasureHandler(CollectDataExportArchivesForErasureHandler collect) => _collect = collect;

    public string EventType => typeof(FlowOS.Modules.Platform.Domain.Privacy.PrivacyRequestCompleted).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<PrivacyRequestCompletedPayload>(message.Payload);

        // Same discipline as PractitionerIntegrationGdprErasureHandler: every member checked, not just the
        // null literal — a MISSING RequestType deserializes to a default that reads as DataExport, and this
        // handler would silently do nothing for a real deletion.
        if (payload?.ActorId is null || payload.RequestType is null)
            throw new InvalidOperationException("outbox.privacy_request_completed_unreadable");

        if (payload.RequestType.Value != PrivacyRequestType.AccountDeletion)
            return;

        var actorId = new PlatformActorId(payload.ActorId.Value);

        await _collect
            .HandleAsync(new CollectDataExportArchivesForErasureCommand(actorId, DateTimeOffset.UtcNow), cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record GuidValue(Guid Value);

    private sealed record PrivacyRequestCompletedPayload(GuidValue? ActorId, PrivacyRequestType? RequestType);
}
