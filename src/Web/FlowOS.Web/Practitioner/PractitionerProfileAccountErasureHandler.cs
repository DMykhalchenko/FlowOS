// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Modules.Practitioner.Application.Commands;

namespace FlowOS.Web.Practitioner;

// #12080 (owner, 04.12) — a person's account was deleted: their practitioner profile is Deleted at once, with its name, everything they wrote about themselves and the photo files, and its address is
// freed. The public page of a Deleted profile already answers «такої сторінки немає». The same signal the other module-local erasures read (PrivacyRequestCompleted, AccountDeletion). Idempotent.
public sealed class PractitionerProfileAccountErasureHandler : IOutboxEventHandler
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PractitionerProfileAccountErasureHandler> _logger;

    public PractitionerProfileAccountErasureHandler(IServiceScopeFactory scopeFactory, ILogger<PractitionerProfileAccountErasureHandler> logger)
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
        var erased = await scope.ServiceProvider.GetRequiredService<ErasePractitionerProfileHandler>()
            .HandleAsync(new ErasePractitionerProfileCommand(new PlatformActorId(payload.ActorId.Value)), cancellationToken)
            .ConfigureAwait(false);

        if (erased)
            _logger.LogInformation("Account {ActorId} deleted: its practitioner profile erased.", payload.ActorId.Value);
    }

    private sealed record GuidValue(Guid Value);

    private sealed record PrivacyRequestCompletedPayload(GuidValue? ActorId, PrivacyRequestType? RequestType);
}
