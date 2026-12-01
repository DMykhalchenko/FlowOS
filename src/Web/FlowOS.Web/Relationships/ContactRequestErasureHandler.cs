// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Modules.Relationships.Application.Commands;

namespace FlowOS.Web.Relationships;

// DEC-422 (#11042) — an erased person who PRESSED «Попросити контакти» on a space's or a teacher's behalf must not stay attached to the rows or to their words. Reacts to PrivacyRequestCompleted filtered to AccountDeletion, the same
// signal CollaborationRecommendationErasureHandler reads, and anonymises the rows rather than deleting them: the person asked keeps their history and an open row's place in the index is not the erased person's to take away.
// Idempotent — a redelivery finds nothing still carrying the erased id. The person ASKED is not handled here: their rows go with them through the owned-data eraser (the column is a mapped PlatformActorId).
public sealed class ContactRequestErasureHandler : IOutboxEventHandler
{
    private readonly IServiceScopeFactory _scopeFactory;

    public ContactRequestErasureHandler(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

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
        var anonymise = scope.ServiceProvider.GetRequiredService<AnonymiseContactRequestsHandler>();
        await anonymise
            .HandleAsync(new AnonymiseContactRequestsCommand(new PlatformActorId(payload.ActorId.Value)), cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record GuidValue(Guid Value);

    private sealed record PrivacyRequestCompletedPayload(GuidValue? ActorId, PrivacyRequestType? RequestType);
}
