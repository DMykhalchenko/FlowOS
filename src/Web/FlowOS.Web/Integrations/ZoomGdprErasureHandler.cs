// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Integrations.Application.Zoom;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Web.Integrations;

// Zoom Z1 (#10373) — the erasure half: reads PrivacyRequestCompleted filtered to AccountDeletion, the same signal
// PractitionerIntegrationGdprErasureHandler reads, and deletes the person's Zoom connection and meeting requests.
public sealed class ZoomGdprErasureHandler : IOutboxEventHandler
{
    private readonly EraseZoomDataHandler _erase;

    public ZoomGdprErasureHandler(EraseZoomDataHandler erase) => _erase = erase;

    public string EventType => typeof(PrivacyRequestCompleted).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<PrivacyRequestCompletedPayload>(message.Payload);

        // Every member checked: a MISSING RequestType would deserialize to ordinal 0 (DataExport) and this handler
        // would silently do nothing for a real deletion — the one outcome erasure cannot be silent about.
        if (payload?.ActorId is null || payload.RequestType is null)
            throw new InvalidOperationException("outbox.privacy_request_completed_unreadable");

        if (payload.RequestType.Value != PrivacyRequestType.AccountDeletion)
            return;

        await _erase.HandleAsync(new EraseZoomDataCommand(new PlatformActorId(payload.ActorId.Value)), cancellationToken).ConfigureAwait(false);
    }

    private sealed record GuidValue(Guid Value);

    private sealed record PrivacyRequestCompletedPayload(GuidValue? ActorId, PrivacyRequestType? RequestType);
}
