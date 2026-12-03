// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Web.Memberships;

// #12080 (owner, 04.12) — a person's account was deleted: the words on the gifts they bought or activated (the recipient's name, the wish) go once each gift is settled; a gift still Issued keeps them
// until it settles (DeletedBuyerGiftWordsConsumer). The same signal the other module-local erasures read (PrivacyRequestCompleted, AccountDeletion). Idempotent.
public sealed class MembershipsAccountErasureHandler : IOutboxEventHandler
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<MembershipsAccountErasureHandler> _logger;

    public MembershipsAccountErasureHandler(IServiceScopeFactory scopeFactory, ILogger<MembershipsAccountErasureHandler> logger)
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
        var erased = await scope.ServiceProvider.GetRequiredService<EraseAccountGiftWordsHandler>()
            .HandleAsync(new EraseAccountGiftWordsCommand(new PlatformActorId(payload.ActorId.Value)), cancellationToken)
            .ConfigureAwait(false);

        _logger.LogInformation("Account {ActorId} deleted: the words of {Gifts} settled gift(s) erased.", payload.ActorId.Value, erased);
    }

    private sealed record GuidValue(Guid Value);

    private sealed record PrivacyRequestCompletedPayload(GuidValue? ActorId, PrivacyRequestType? RequestType);
}
