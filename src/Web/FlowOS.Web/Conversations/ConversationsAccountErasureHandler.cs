// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Web.Conversations;

// #7845 (D24-Q7, D38-D1) — a person's account was deleted: what Conversations holds of them goes. The texts of the messages written on
// their own behalf are removed, the counterpart's messages stay with the counterpart, and every thread the person was in becomes
// read-only (ErasePersonHandler). The same signal the other module-local erasures read (PrivacyRequestCompleted, AccountDeletion).
//
// Idempotent: the outbox delivers at least once, and a redelivery finds the texts already gone and the threads already marked.
public sealed class ConversationsAccountErasureHandler : IOutboxEventHandler
{
    private readonly IServiceScopeFactory _scopeFactory;

    public ConversationsAccountErasureHandler(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public string EventType => typeof(PrivacyRequestCompleted).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<PrivacyRequestCompletedPayload>(message.Payload);

        // A MISSING RequestType would default to ordinal 0 (DataExport) and silently skip a real deletion — and an unreadable
        // erasure must be loud: skipping it would leave a real person's messages behind.
        if (payload?.ActorId is null || payload.RequestType is null)
            throw new InvalidOperationException("outbox.privacy_request_completed_unreadable");

        if (payload.RequestType.Value != PrivacyRequestType.AccountDeletion)
            return;

        using var scope = _scopeFactory.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ErasePersonHandler>()
            .HandleAsync(new ErasePersonCommand(new PlatformActorId(payload.ActorId.Value)), cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record GuidValue(Guid Value);

    private sealed record PrivacyRequestCompletedPayload(GuidValue? ActorId, PrivacyRequestType? RequestType);
}
