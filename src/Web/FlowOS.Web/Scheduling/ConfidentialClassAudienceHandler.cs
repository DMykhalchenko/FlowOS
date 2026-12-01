// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Practitioner.Domain.Events;

namespace FlowOS.Web.Scheduling;

// D52-X10b (#7673, layer 9) — a leader declared one of the audiences that make a class confidential: their classes are stamped now, not at the next hourly sweep (a class opened for booking in between would be booked as an ordinary
// one). Only the stamping direction exists: removing an audience later leaves the stamp, as a discipline edit does, because people may have booked on the promise. Dark with the release flag, like the rule.
internal sealed class ConfidentialClassAudienceHandler(ConfidentialClassStamper stamper, IReleaseFlagGate flags) : IOutboxEventHandler
{
    public string EventType => typeof(PractitionerAudiencesSet).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<AudiencesSetPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.practitioner_audiences_set_unreadable");

        if (!flags.IsEnabled(ReleaseFlags.SchedulingConfidentialClass) || payload.ActorId is null || !ConfidentialClassDefaults.HasConfidentialAudience(payload.AudienceKeys))
            return;

        await stamper.StampLeaderAsync(payload.ActorId.Value, cancellationToken).ConfigureAwait(false);
    }

    private sealed record GuidValue(Guid Value);

    private sealed record AudiencesSetPayload(GuidValue? ActorId, IReadOnlyList<string>? AudienceKeys);
}
