// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Modules.Relationships.Application.Commands;

namespace FlowOS.Web.Relationships;

// #6776 — an erased recommender must not stay attached to what they wrote. Reacts to PrivacyRequestCompleted
// filtered to AccountDeletion, the same signal PractitionerIntegrationGdprErasureHandler reads, and anonymises the
// rows rather than deleting them: the recipient's history and an Open row's place in the dedup index are not the
// erased person's to take away. Idempotent — a redelivery finds nothing still carrying the erased id.
public sealed class CollaborationRecommendationErasureHandler : IOutboxEventHandler
{
    private readonly IServiceScopeFactory _scopeFactory;

    public CollaborationRecommendationErasureHandler(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public string EventType => typeof(PrivacyRequestCompleted).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<PrivacyRequestCompletedPayload>(message.Payload);

        // A MISSING RequestType would default to ordinal 0 (DataExport) and silently skip a real deletion — the
        // one outcome erasure cannot tolerate being silent about — so every member is checked.
        if (payload?.ActorId is null || payload.RequestType is null)
            throw new InvalidOperationException("outbox.privacy_request_completed_unreadable");

        if (payload.RequestType.Value != PrivacyRequestType.AccountDeletion)
            return;

        using var scope = _scopeFactory.CreateScope();
        var anonymise = scope.ServiceProvider.GetRequiredService<AnonymiseCollaborationRecommendationsHandler>();
        await anonymise
            .HandleAsync(new AnonymiseCollaborationRecommendationsCommand(new PlatformActorId(payload.ActorId.Value)), cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record GuidValue(Guid Value);

    private sealed record PrivacyRequestCompletedPayload(GuidValue? ActorId, PrivacyRequestType? RequestType);
}
