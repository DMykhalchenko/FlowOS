// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Modules.Telegram.Application.Commands;

namespace FlowOS.Web.Telegram;

// #12080 (owner, 04.12) — a person's account was deleted: every Telegram binding they hold goes, the platform's and each space's, with the
// Telegram ids and the display name. The same signal the other module-local erasures read (PrivacyRequestCompleted, AccountDeletion).
// Idempotent: a redelivery finds nothing left to delete.
public sealed class TelegramAccountErasureHandler : IOutboxEventHandler
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<TelegramAccountErasureHandler> _logger;

    public TelegramAccountErasureHandler(IServiceScopeFactory scopeFactory, ILogger<TelegramAccountErasureHandler> logger)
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
        var erased = await scope.ServiceProvider.GetRequiredService<ErasePersonTelegramBindingsHandler>()
            .HandleAsync(new ErasePersonTelegramBindingsCommand(new PlatformActorId(payload.ActorId.Value)), cancellationToken)
            .ConfigureAwait(false);

        _logger.LogInformation(
            "Account {ActorId} deleted: {Platform} platform Telegram binding(s) and {Space} space binding(s) erased.",
            payload.ActorId.Value, erased.PlatformBindings, erased.SpaceBindings);
    }

    private sealed record GuidValue(Guid Value);

    private sealed record PrivacyRequestCompletedPayload(GuidValue? ActorId, PrivacyRequestType? RequestType);
}
