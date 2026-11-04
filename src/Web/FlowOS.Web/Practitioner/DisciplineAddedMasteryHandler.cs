// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Practitioner.Application.Commands;

namespace FlowOS.Web.Practitioner;

// AC1 of #4008 — a newly declared discipline carries its base aura weight IMMEDIATELY, before any event
// is completed. This is what closes #4005 architecturally: ProfileHeroClient no longer has to choose
// between a live occurrence distribution and the declared set, because the declaration itself now writes
// a persisted weight the read path can see.
//
// The grant is idempotent in the aggregate, so a redelivered DisciplineAdded cannot reset a discipline
// that has since accumulated events back down to the base value.
public sealed class DisciplineAddedMasteryHandler : IOutboxEventHandler
{
    private readonly IServiceScopeFactory _scopeFactory;

    public DisciplineAddedMasteryHandler(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public string EventType => typeof(FlowOS.Modules.Practitioner.Domain.Events.DisciplineAdded).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<DisciplineAddedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.discipline_added_unreadable");

        // An own discipline is not in the catalogue and has no element: nothing to grant a base mastery in (D49-D7).
        if (string.IsNullOrWhiteSpace(payload.Discipline.Name) || payload.Discipline.IsOwn)
            return;

        using var scope = _scopeFactory.CreateScope();

        await scope.ServiceProvider.GetRequiredService<GrantDisciplineBaseMasteryHandler>()
            .HandleAsync(
                new GrantDisciplineBaseMasteryCommand(
                    new PlatformActorId(payload.ActorId.Value),
                    [payload.Discipline.Name]),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record DisciplineAddedPayload(PlatformActorId ActorId, DisciplinePayload Discipline);

    private sealed record DisciplinePayload(string Name, bool IsOwn = false);
}
