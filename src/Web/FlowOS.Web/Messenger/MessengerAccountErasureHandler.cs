// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Web.Messenger;

// #13761 — a person's account was deleted: what Meta gave about them goes (Messenger bindings, link codes, the confirmed Instagram account).
// The same signal the other module-local erasures read (PrivacyRequestCompleted, AccountDeletion).
// Idempotent: a redelivery finds nothing left to delete.
public sealed class MessengerAccountErasureHandler : IOutboxEventHandler
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<MessengerAccountErasureHandler> _logger;

    public MessengerAccountErasureHandler(IServiceScopeFactory scopeFactory, ILogger<MessengerAccountErasureHandler> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public string EventType => typeof(PrivacyRequestCompleted).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<PrivacyRequestCompletedPayload>(message.Payload);

        // A MISSING RequestType would default to ordinal 0 (DataExport) and silently skip a real deletion: an unreadable erasure must be loud.
        if (payload?.ActorId is null || payload.RequestType is null)
            throw new InvalidOperationException("outbox.privacy_request_completed_unreadable");

        if (payload.RequestType.Value != PrivacyRequestType.AccountDeletion)
            return;

        using var scope = _scopeFactory.CreateScope();
        var erased = await scope.ServiceProvider.GetRequiredService<ErasePersonMessengerDataHandler>()
            .HandleAsync(new ErasePersonMessengerDataCommand(new PlatformActorId(payload.ActorId.Value)), cancellationToken)
            .ConfigureAwait(false);

        _logger.LogInformation(
            "Account {ActorId} deleted: {Rows} Messenger and Instagram row(s) erased.",
            payload.ActorId.Value, erased);
    }

    private sealed record GuidValue(Guid Value);

    private sealed record PrivacyRequestCompletedPayload(GuidValue? ActorId, PrivacyRequestType? RequestType);
}
