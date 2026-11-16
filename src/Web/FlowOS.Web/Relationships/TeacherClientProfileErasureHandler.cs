// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.CRM.Domain.Events;
using FlowOS.Modules.Relationships.Application.Commands;

namespace FlowOS.Web.Relationships;

// #7481, DEC-278 item 4 — a studio erased a client (CRM ClientDataErased): the one-time copy of the client's first name that every teacher's list kept (TeacherClientProfile, INV-REL-004) goes
// with them. Lives in the composition root because Relationships must not reference CRM. Idempotent: a redelivery finds nothing left to clear.
public sealed class TeacherClientProfileErasureHandler : IOutboxEventHandler
{
    private readonly IServiceScopeFactory _scopeFactory;

    public TeacherClientProfileErasureHandler(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public string EventType => typeof(ClientDataErased).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<ClientDataErasedPayload>(message.Payload);

        // An unreadable erasure must be loud: skipping it would leave a real person's name behind.
        if (payload?.ClientId is null)
            throw new InvalidOperationException("outbox.client_data_erased_unreadable");

        PlatformActorId? actor = payload.LinkedActorId is { } linked ? new PlatformActorId(linked.Value) : null;

        using var scope = _scopeFactory.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ScrubTeacherClientProfilesHandler>()
            .HandleAsync(new ScrubTeacherClientProfilesCommand(actor), cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record GuidValue(Guid Value);

    private sealed record ClientDataErasedPayload(GuidValue? ClientId, GuidValue? LinkedActorId);
}
